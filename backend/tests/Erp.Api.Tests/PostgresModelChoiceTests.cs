using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using Erp.Api.Knowledge;

namespace Erp.Api.Tests;

/// <summary>Chat model picker: "gemini" by default, "local" only where a local model is configured.</summary>
public sealed class PostgresModelChoiceTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [PostgresFact]
    public async Task Chat_uses_the_picked_model_and_rejects_unknown_or_unavailable_choices()
    {
        var gemini = new Named("gemini-test");
        var local = new Named("ollama/local-test");
        await using (var withLocal = await PostgresFixture.CreateAsync(services: s =>
            s.AddScoped<IModelGateway>(_ => new LocalFallbackGateway(gemini, local, NullLogger<LocalFallbackGateway>.Instance))))
        {
            using var employee = withLocal.Client("Employee");
            async Task<string> ModelOf(string? choice) =>
                (await (await employee.PostAsJsonAsync("/api/v1/assistant/questions", new AskInput("Hello", null, null, choice))).Content.ReadFromJsonAsync<AnswerDto>(Web))!.ModelId;
            Assert.Equal("gemini-test", await ModelOf(null));
            Assert.Equal("ollama/local-test", await ModelOf("local"));
            Assert.Equal("gemini-test", await ModelOf("Gemini"));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await employee.PostAsJsonAsync("/api/v1/assistant/questions", new AskInput("Hello", null, null, "gpt"))).StatusCode);
        }

        await using var geminiOnly = await PostgresFixture.CreateAsync(services: s => s.AddScoped<IModelGateway>(_ => gemini));
        var refused = await geminiOnly.Client("Employee").PostAsJsonAsync("/api/v1/assistant/questions", new AskInput("Hello", null, null, "local"));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("local_model_unavailable", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private sealed class Named(string id) : IModelGateway
    {
        public string GenerationModelId => id;
        public string EmbeddingModelId => id + "-embedding";
        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, EmbeddingPurpose purpose, string? title, CancellationToken ct) => throw new InvalidOperationException();
        public Task<string> RunAsync(string systemInstruction, IReadOnlyList<ChatTurn> history, string userMessage, IReadOnlyList<ToolSpec> tools,
            Func<ToolCall, CancellationToken, Task<JsonNode>> executeTool, int maxToolRounds, CancellationToken ct) => Task.FromResult("Answer from " + id + ".");
    }
}
