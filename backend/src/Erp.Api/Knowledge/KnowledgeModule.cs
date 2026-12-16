using Microsoft.Extensions.Options;
using Erp.Contracts.Erp;

namespace Erp.Api.Knowledge;

/// <summary>A model the user may pick in the chat: "gemini" or "local".</summary>
public sealed record ModelOption(string Id, string Label, bool Ready);

public sealed record AssistantStatus(string Provider, string GenerationModel, string EmbeddingModel, bool Ready, string Detail, IReadOnlyList<ModelOption>? Models = null);

/// <summary>S09 composition: services, hosted indexing worker and the AI01/AI02/AI03/AI04/AI07 routes.</summary>
public static class KnowledgeModule
{
    public const string GeminiClient = "S09.Gemini";
    public const string OllamaClient = "S09.Ollama";

    public static IServiceCollection AddKnowledgeModule(this IServiceCollection services)
    {
        services.AddOptions<KnowledgeOptions>().BindConfiguration(KnowledgeOptions.SectionName);
        services.AddHttpClient(GeminiClient, (sp, client) =>
            client.Timeout = TimeSpan.FromSeconds(Math.Max(5, sp.GetRequiredService<IOptions<KnowledgeOptions>>().Value.Gemini.TimeoutSeconds)));
        services.AddHttpClient(OllamaClient, (sp, client) =>
            client.Timeout = TimeSpan.FromSeconds(Math.Max(5, sp.GetRequiredService<IOptions<KnowledgeOptions>>().Value.Ollama.TimeoutSeconds)));

        services.AddSingleton<KnowledgeDatabase>();
        services.AddScoped<KnowledgeStore>();
        services.AddScoped<ErpLookup>();
        services.AddScoped<IModelGateway>(sp =>
        {
            var opt = sp.GetRequiredService<IOptions<KnowledgeOptions>>().Value;
            if (opt.UsesOllama) return ActivatorUtilities.CreateInstance<OllamaGateway>(sp);
            var gemini = ActivatorUtilities.CreateInstance<GeminiGateway>(sp);
            return opt.LocalFallback
                ? new LocalFallbackGateway(gemini, ActivatorUtilities.CreateInstance<OllamaGateway>(sp), sp.GetRequiredService<ILogger<LocalFallbackGateway>>())
                : gemini;
        });
        services.AddScoped<DocumentService>();
        services.AddScoped<Erp.Api.Platform.AssistantPageReader>();
        services.AddScoped<AssistantService>();
        services.AddScoped<InsightNarrator>();
        services.AddScoped<DocumentProposalService>();
        services.AddScoped<RecruitmentAiService>();
        services.AddHostedService<IngestionWorker>();
        services.AddHostedService<LocalModelWarmup>();
        return services;
    }

    public static void MapKnowledgeEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var api = app.MapGroup("/api/v1").RequireAuthorization().WithTags("Knowledge and AI (S09)");

        api.MapPost("/knowledge/documents", (HttpContext http, DocumentService documents, CancellationToken ct) => documents.RegisterAsync(http, ct))
            .WithName("RegisterDocument").WithSummary("AI01 - upload a UTF-8 .txt/.md document (multipart: file, title, version, roles).")
            .ProducesProblem(403).ProducesProblem(409).ProducesProblem(413).ProducesProblem(415).ProducesProblem(422);
        api.MapGet("/knowledge/documents", (DocumentService documents, CancellationToken ct) => documents.ListAsync(ct))
            .WithName("ListKnowledgeDocuments");
        api.MapPost("/knowledge/versions/{id:guid}/activate", (Guid id, DocumentService documents, CancellationToken ct) => documents.ActivateAsync(id, ct))
            .WithName("ActivateVersion").WithSummary("AI02 - make a Ready version the active, searchable version.").ProducesProblem(409);
        api.MapPost("/knowledge/versions/{id:guid}/deactivate", (Guid id, DocumentService documents, CancellationToken ct) => documents.DeactivateAsync(id, ct))
            .WithName("DeactivateVersion").ProducesProblem(409);
        api.MapPost("/knowledge/versions/{id:guid}/index", (Guid id, DocumentService documents, CancellationToken ct) => documents.IndexAgainAsync(id, ct))
            .WithName("IndexVersionAgain").WithSummary("Retry a Failed version or re-index after a model change.").ProducesProblem(409);
        if (app.Environment.IsDevelopment())
            api.MapPost("/knowledge/demo-corpus", (DocumentService documents, CancellationToken ct) => documents.LoadDemoCorpusAsync(ct))
                .WithName("LoadDemoCorpus").WithSummary("Development only: register the synthetic policy documents.");

        api.MapPost("/assistant/questions", (AskInput input, AssistantService assistant, CancellationToken ct) => assistant.AskAsync(input, ct))
            .WithName("AskAssistant").WithSummary("AI03 + AI04 - answer from permitted documents and typed ERP tools, with citations.")
            .ProducesProblem(403).ProducesProblem(422).ProducesProblem(503);
        api.MapGet("/assistant/sources/{id:guid}", (Guid id, AssistantService assistant, CancellationToken ct) => assistant.ReadSourceAsync(id, ct))
            .WithName("ReadSource").WithSummary("AI07 - open a cited document passage (re-authorized on every read).").ProducesProblem(404);
        api.MapGet("/assistant/status", StatusAsync).WithName("AssistantStatus");

        // B20c recruitment AI (HR Officer). Never changes the rule score, never decides.
        api.MapPost("/job-postings/{id:guid}/ai-match", (Guid id, RecruitmentAiService ai, CancellationToken ct) => ai.MatchAsync(id, ct))
            .WithName("AiMatchApplications").WithSummary("Compute CV-posting semantic similarity as a separate AI column.").ProducesProblem(403).ProducesProblem(503);
        api.MapGet("/job-postings/{id:guid}/ai-match", (Guid id, RecruitmentAiService ai, CancellationToken ct) => ai.LatestAsync(id, ct))
            .WithName("AiMatchResults");
        api.MapPost("/job-postings/{id:guid}/keyword-suggestions", (Guid id, RecruitmentAiService ai, CancellationToken ct) => ai.SuggestKeywordsAsync(id, ct))
            .WithName("SuggestKeywords").WithSummary("Suggest screening keywords from the posting text; nothing is saved until HR edits the posting.").ProducesProblem(502).ProducesProblem(503);
        api.MapPost("/applications/{id:guid}/ai-summary", (Guid id, CandidateSummaryInput input, RecruitmentAiService ai, CancellationToken ct) => ai.SummarizeAsync(id, input, ct))
            .WithName("SummarizeCandidate").WithSummary("Candidate vs posting summary citing numbered CV sentences.").ProducesProblem(403).ProducesProblem(409).ProducesProblem(503);
    }

    private static async Task<AssistantStatus> StatusAsync(IModelGateway model, IOptions<KnowledgeOptions> options, CancellationToken ct)
    {
        var opt = options.Value;
        if (model is OllamaGateway ollama)
        {
            try
            {
                var installed = await ollama.ListModelsAsync(ct);
                bool Has(string name) => installed.Any(i => i == name || i == name + ":latest");
                var missing = new[] { opt.Ollama.GenerationModel, opt.Ollama.EmbeddingModel }.Where(m => !Has(m)).ToArray();
                return new("Ollama", model.GenerationModelId, model.EmbeddingModelId, missing.Length == 0,
                    missing.Length == 0 ? "Local models are installed." : "Run: ollama pull " + string.Join(" && ollama pull ", missing),
                    [new("local", "Local · " + opt.Ollama.GenerationModel, missing.Length == 0)]);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                return new("Ollama", model.GenerationModelId, model.EmbeddingModelId, false, "Ollama is not reachable at " + opt.Ollama.BaseUrl + ".");
            }
        }

        var keyConfigured = !string.IsNullOrWhiteSpace(opt.Gemini.ApiKey) || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GEMINI_API_KEY"));
        if (model is LocalFallbackGateway fallback && fallback.Local is OllamaGateway local)
        {
            string localState;
            var localReady = false;
            try
            {
                var installed = await local.ListModelsAsync(ct);
                localReady = installed.Any(i => i == opt.Ollama.GenerationModel || i == opt.Ollama.GenerationModel + ":latest");
                localState = localReady ? $"local fallback {local.GenerationModelId} ready" : "local fallback model missing; run: ollama pull " + opt.Ollama.GenerationModel;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                localState = "local fallback not reachable at " + opt.Ollama.BaseUrl;
            }
            return new("Gemini + local fallback", fallback.Primary.GenerationModelId, model.EmbeddingModelId, keyConfigured || localReady,
                (keyConfigured ? "Gemini API key is configured" : "Gemini API key missing") + "; " + localState + ". Document search needs Gemini.",
                [new("gemini", "Gemini · " + fallback.Primary.GenerationModelId, keyConfigured), new("local", "Local · " + opt.Ollama.GenerationModel, localReady)]);
        }
        return new("Gemini", model.GenerationModelId, model.EmbeddingModelId, keyConfigured,
            keyConfigured ? "Gemini API key is configured." : "Set Knowledge:Gemini:ApiKey in appsettings.Local.json or GEMINI_API_KEY.",
            [new("gemini", "Gemini · " + model.GenerationModelId, keyConfigured)]);
    }
}
