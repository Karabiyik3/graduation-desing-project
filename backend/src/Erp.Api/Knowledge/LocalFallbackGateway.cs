using System.Text.Json.Nodes;
using Erp.Api.Domain;

namespace Erp.Api.Knowledge;

/// <summary>
/// Knowledge:LocalFallback. Gemini answers first; when Gemini is unavailable for a turn (no connection, quota or rate
/// limit, overload, timeout, rejected or missing key) and no tool has run yet, the same turn is answered by the local
/// Ollama model. A turn is never repeated after a tool ran, so a proposal or other side effect cannot happen twice.
/// Embeddings never fall back: indexed passages belong to one embedding model, so document search needs Gemini.
/// </summary>
public sealed class LocalFallbackGateway(IModelGateway primary, IModelGateway local, ILogger<LocalFallbackGateway> log) : IModelGateway
{
    private string? _used;

    public IModelGateway Primary => primary;
    public IModelGateway Local => local;
    /// <summary>True when the last turn was answered by the local model.</summary>
    public bool UsedLocal { get; private set; }
    /// <summary>The user picked the local model for this request (the gateway is scoped per request).</summary>
    public bool PreferLocal { get; set; }

    public string GenerationModelId => _used ?? primary.GenerationModelId;
    public string EmbeddingModelId => primary.EmbeddingModelId;

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, EmbeddingPurpose purpose, string? title, CancellationToken ct) =>
        primary.EmbedAsync(texts, purpose, title, ct);

    public async Task<string> RunAsync(string systemInstruction, IReadOnlyList<ChatTurn> history, string userMessage,
        IReadOnlyList<ToolSpec> tools, Func<ToolCall, CancellationToken, Task<JsonNode>> executeTool, int maxToolRounds, CancellationToken ct)
    {
        if (PreferLocal)
        {
            var chosen = await local.RunAsync(systemInstruction, history, userMessage, tools, executeTool, maxToolRounds, ct);
            (_used, UsedLocal) = (local.GenerationModelId, true);
            return chosen;
        }

        var toolsRan = false;
        Task<JsonNode> Tracked(ToolCall call, CancellationToken token)
        {
            toolsRan = true;
            return executeTool(call, token);
        }

        try
        {
            var answer = await primary.RunAsync(systemInstruction, history, userMessage, tools, Tracked, maxToolRounds, ct);
            (_used, UsedLocal) = (primary.GenerationModelId, false);
            return answer;
        }
        catch (DomainException error) when (error.Code == "ai_model_unavailable" && !toolsRan && !ct.IsCancellationRequested)
        {
            log.LogWarning("Primary model unavailable ({Reason}); answering this turn with the local model {Model}.", error.Message, local.GenerationModelId);
            var answer = await local.RunAsync(systemInstruction, history, userMessage, tools, executeTool, maxToolRounds, ct);
            (_used, UsedLocal) = (local.GenerationModelId, true);
            return answer;
        }
    }
}
