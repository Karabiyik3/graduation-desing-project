using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Erp.Api.Domain;

namespace Erp.Api.Knowledge;

public enum EmbeddingPurpose { Document, Query }

/// <summary>One earlier message of the same assistant session ("user" or "assistant").</summary>
public sealed record ChatTurn(string Role, string Text);

/// <summary>A fixed, typed tool the model may request. Parameters is a JSON schema object.</summary>
public sealed record ToolSpec(string Name, string Description, JsonObject Parameters);

public sealed record ToolCall(string Name, JsonElement Arguments);

/// <summary>
/// IModelGateway (SDD ADR05): the only place that talks to a model provider. Everything above it
/// (permissions, retrieval, citation checks) is provider-independent.
/// </summary>
public interface IModelGateway
{
    string GenerationModelId { get; }
    string EmbeddingModelId { get; }

    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, EmbeddingPurpose purpose, string? title, CancellationToken ct);

    /// <summary>
    /// Runs one assistant turn. The model may request tools up to maxToolRounds times; each call is
    /// executed by <paramref name="executeTool"/> (which re-checks permissions) and the final text is returned.
    /// </summary>
    Task<string> RunAsync(string systemInstruction, IReadOnlyList<ChatTurn> history, string userMessage,
        IReadOnlyList<ToolSpec> tools, Func<ToolCall, CancellationToken, Task<JsonNode>> executeTool,
        int maxToolRounds, CancellationToken ct);
}

internal static partial class ModelHttp
{
    public static DomainException Unavailable(string reason, bool transient = false)
    {
        var error = new DomainException(503, "ai_model_unavailable", "The AI assistant is temporarily unavailable (" + reason + "). Normal ERP functions are not affected.");
        if (transient) error.Data[TransientKey] = true;
        return error;
    }

    /// <summary>Overload, rate limit, timeout or a provider 5xx: worth one retry on a fallback model.</summary>
    public const string TransientKey = "ai_transient";
    public static bool IsTransient(Exception error) => error.Data.Contains(TransientKey);

    public static async Task<JsonNode> PostAsync(HttpClient http, Uri uri, JsonNode body, string provider,
        Action<HttpRequestMessage>? authorize, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        authorize?.Invoke(request);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw Unavailable(provider + " timeout", transient: true);
        }
        catch (HttpRequestException)
        {
            throw Unavailable(provider + " not reachable", transient: true);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                var reason = status switch
                {
                    429 => "rate limited",
                    401 or 403 => "API key rejected",
                    404 => "model not found; check the model name or pull it",
                    503 => "model overloaded",
                    _ => "HTTP " + status,
                };
                throw Unavailable(provider + " " + reason, transient: status is 429 or >= 500);
            }
            var text = await response.Content.ReadAsStringAsync(ct);
            return JsonNode.Parse(text) ?? throw Unavailable(provider + " empty response");
        }
    }

    public static JsonElement ToElement(JsonNode? node) =>
        node is null ? JsonSerializer.SerializeToElement(new JsonObject()) : JsonSerializer.SerializeToElement(node);

    public static void Normalize(float[] vector)
    {
        double sum = 0;
        foreach (var x in vector) sum += (double)x * x;
        var norm = Math.Sqrt(sum);
        if (norm <= 0) return;
        for (var i = 0; i < vector.Length; i++) vector[i] = (float)(vector[i] / norm);
    }

    public static float[] ReadVector(JsonNode? values)
    {
        if (values is not JsonArray array || array.Count != KnowledgeSchemaDimension.Value)
            throw Unavailable("embedding size is not " + KnowledgeSchemaDimension.Value);
        var vector = new float[array.Count];
        for (var i = 0; i < array.Count; i++) vector[i] = array[i]!.GetValue<float>();
        Normalize(vector);
        return vector;
    }

    [GeneratedRegex("<think>.*?</think>", RegexOptions.Singleline)]
    public static partial Regex ThinkBlock();
}

internal static class KnowledgeSchemaDimension
{
    public const int Value = Persistence.Migrations.KnowledgeSchemaSql.EmbeddingDimension;
}

/// <summary>Gemini Developer API (generateContent / batchEmbedContents, REST v1beta).</summary>
public sealed class GeminiGateway(IHttpClientFactory clients, IOptions<KnowledgeOptions> options) : IModelGateway
{
    private static readonly Uri BaseUri = new("https://generativelanguage.googleapis.com/v1beta/");
    private readonly GeminiOptions _opt = options.Value.Gemini;

    private string? _usedModel;
    private bool _toolsRan;

    /// <summary>The model that produced the last answer (the fallback when the primary was overloaded).</summary>
    public string GenerationModelId => _usedModel ?? _opt.GenerationModel;
    public string EmbeddingModelId => _opt.EmbeddingModel;

    private string ApiKey => !string.IsNullOrWhiteSpace(_opt.ApiKey) ? _opt.ApiKey
        : Environment.GetEnvironmentVariable("GEMINI_API_KEY") ?? "";

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, EmbeddingPurpose purpose, string? title, CancellationToken ct)
    {
        var result = new List<float[]>(texts.Count);
        foreach (var batch in texts.Chunk(50))
        {
            var requests = new JsonArray();
            foreach (var text in batch)
            {
                var item = new JsonObject
                {
                    ["model"] = "models/" + _opt.EmbeddingModel,
                    ["content"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = text }) },
                    ["taskType"] = purpose == EmbeddingPurpose.Document ? "RETRIEVAL_DOCUMENT" : "RETRIEVAL_QUERY",
                    ["outputDimensionality"] = KnowledgeSchemaDimension.Value,
                };
                if (purpose == EmbeddingPurpose.Document && !string.IsNullOrWhiteSpace(title)) item["title"] = title;
                requests.Add(item);
            }

            var response = await PostAsync($"models/{_opt.EmbeddingModel}:batchEmbedContents", new JsonObject { ["requests"] = requests }, ct);
            if (response["embeddings"] is not JsonArray embeddings) throw ModelHttp.Unavailable("Gemini returned no embeddings");
            foreach (var embedding in embeddings) result.Add(ModelHttp.ReadVector(embedding?["values"]));
        }
        if (result.Count != texts.Count) throw ModelHttp.Unavailable("Gemini embedding count mismatch");
        return result;
    }

    public async Task<string> RunAsync(string systemInstruction, IReadOnlyList<ChatTurn> history, string userMessage,
        IReadOnlyList<ToolSpec> tools, Func<ToolCall, CancellationToken, Task<JsonNode>> executeTool, int maxToolRounds, CancellationToken ct)
    {
        var primary = _opt.GenerationModel;
        var fallback = _opt.FallbackGenerationModel;
        if (string.IsNullOrWhiteSpace(fallback) || string.Equals(fallback, primary, StringComparison.OrdinalIgnoreCase))
            return await RunWithAsync(primary, null, systemInstruction, history, userMessage, tools, executeTool, maxToolRounds, ct);
        try
        {
            return await RunWithAsync(primary, TimeSpan.FromSeconds(Math.Max(5, _opt.PrimaryAttemptSeconds)), systemInstruction, history, userMessage, tools, executeTool, maxToolRounds, ct);
        }
        // Retry only before any tool ran, so a proposal or other side effect can never be produced twice.
        catch (Exception error) when (!_toolsRan && !ct.IsCancellationRequested && (ModelHttp.IsTransient(error) || error is OperationCanceledException))
        {
            return await RunWithAsync(fallback, null, systemInstruction, history, userMessage, tools, executeTool, maxToolRounds, ct);
        }
    }

    private async Task<string> RunWithAsync(string modelName, TimeSpan? firstCallLimit, string systemInstruction, IReadOnlyList<ChatTurn> history, string userMessage,
        IReadOnlyList<ToolSpec> tools, Func<ToolCall, CancellationToken, Task<JsonNode>> executeTool, int maxToolRounds, CancellationToken ct)
    {
        _usedModel = modelName;
        var contents = new JsonArray();
        foreach (var turn in history) contents.Add(Turn(turn.Role == "assistant" ? "model" : "user", turn.Text));
        contents.Add(Turn("user", userMessage));

        var declarations = new JsonArray();
        foreach (var tool in tools)
            declarations.Add(new JsonObject { ["name"] = tool.Name, ["description"] = tool.Description, ["parameters"] = tool.Parameters.DeepClone() });

        for (var round = 0; ; round++)
        {
            var allowTools = tools.Count > 0 && round < maxToolRounds;
            var body = new JsonObject
            {
                ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = systemInstruction }) },
                ["contents"] = contents.DeepClone(),
            };
            if (tools.Count > 0)
            {
                body["tools"] = new JsonArray(new JsonObject { ["functionDeclarations"] = declarations.DeepClone() });
                body["toolConfig"] = new JsonObject { ["functionCallingConfig"] = new JsonObject { ["mode"] = allowTools ? "AUTO" : "NONE" } };
            }

            JsonNode response;
            if (round == 0 && firstCallLimit is { } limit)
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attempt.CancelAfter(limit);
                response = await PostAsync($"models/{modelName}:generateContent", body, attempt.Token);
            }
            else response = await PostAsync($"models/{modelName}:generateContent", body, ct);
            if (response["candidates"]?[0]?["content"] is not JsonObject content)
                throw ModelHttp.Unavailable("Gemini returned no answer");
            var parts = content["parts"] as JsonArray ?? [];

            var calls = parts.OfType<JsonObject>().Select(p => p["functionCall"]).OfType<JsonObject>().ToList();
            if (calls.Count == 0 || !allowTools) return Text(parts);

            // The model turn goes back unchanged: Gemini 3 attaches thought signatures to these parts.
            contents.Add(content.DeepClone());
            var responses = new JsonArray();
            foreach (var call in calls)
            {
                var name = call["name"]?.GetValue<string>() ?? "";
                _toolsRan = true;
                var result = await executeTool(new ToolCall(name, ModelHttp.ToElement(call["args"])), ct);
                responses.Add(new JsonObject
                {
                    ["functionResponse"] = new JsonObject { ["name"] = name, ["response"] = new JsonObject { ["result"] = result } },
                });
            }
            contents.Add(new JsonObject { ["role"] = "user", ["parts"] = responses });
        }
    }

    private static JsonObject Turn(string role, string text) =>
        new() { ["role"] = role, ["parts"] = new JsonArray(new JsonObject { ["text"] = text }) };

    private static string Text(JsonArray parts)
    {
        var sb = new StringBuilder();
        foreach (var part in parts.OfType<JsonObject>())
        {
            var thought = part["thought"]?.GetValueKind() == JsonValueKind.True;
            if (!thought && part["text"] is JsonValue text) sb.Append(text.GetValue<string>());
        }
        var answer = sb.ToString().Trim();
        return answer.Length > 0 ? answer : throw ModelHttp.Unavailable("Gemini returned an empty answer");
    }

    private Task<JsonNode> PostAsync(string path, JsonNode body, CancellationToken ct)
    {
        var key = ApiKey;
        if (string.IsNullOrWhiteSpace(key)) throw ModelHttp.Unavailable("Gemini API key is not configured");
        return ModelHttp.PostAsync(clients.CreateClient(KnowledgeModule.GeminiClient), new Uri(BaseUri, path), body, "Gemini",
            request => request.Headers.Add("x-goog-api-key", key), ct);
    }
}

/// <summary>Local open-source models through Ollama (/api/embed, /api/chat with tools).</summary>
public sealed class OllamaGateway(IHttpClientFactory clients, IOptions<KnowledgeOptions> options) : IModelGateway
{
    private readonly OllamaOptions _opt = options.Value.Ollama;

    public string GenerationModelId => "ollama/" + _opt.GenerationModel;
    public string EmbeddingModelId => "ollama/" + _opt.EmbeddingModel;

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, EmbeddingPurpose purpose, string? title, CancellationToken ct)
    {
        var prefix = purpose == EmbeddingPurpose.Document ? _opt.DocumentPrefix : _opt.QueryPrefix;
        var result = new List<float[]>(texts.Count);
        foreach (var batch in texts.Chunk(32))
        {
            var input = new JsonArray();
            foreach (var text in batch)
                input.Add(purpose == EmbeddingPurpose.Document && !string.IsNullOrWhiteSpace(title) ? $"{prefix}{title}\n{text}" : prefix + text);

            var response = await PostAsync("api/embed", new JsonObject
            {
                ["model"] = _opt.EmbeddingModel, ["input"] = input, ["truncate"] = true, ["keep_alive"] = _opt.KeepAlive,
            }, ct);
            if (response["embeddings"] is not JsonArray embeddings) throw ModelHttp.Unavailable("Ollama returned no embeddings");
            foreach (var embedding in embeddings) result.Add(ModelHttp.ReadVector(embedding));
        }
        if (result.Count != texts.Count) throw ModelHttp.Unavailable("Ollama embedding count mismatch");
        return result;
    }

    public async Task<string> RunAsync(string systemInstruction, IReadOnlyList<ChatTurn> history, string userMessage,
        IReadOnlyList<ToolSpec> tools, Func<ToolCall, CancellationToken, Task<JsonNode>> executeTool, int maxToolRounds, CancellationToken ct)
    {
        var messages = new JsonArray { Message("system", systemInstruction) };
        foreach (var turn in history) messages.Add(Message(turn.Role == "assistant" ? "assistant" : "user", turn.Text));
        messages.Add(Message("user", userMessage));

        var toolArray = new JsonArray();
        foreach (var tool in tools)
            toolArray.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject { ["name"] = tool.Name, ["description"] = tool.Description, ["parameters"] = tool.Parameters.DeepClone() },
            });

        for (var round = 0; ; round++)
        {
            var allowTools = tools.Count > 0 && round < maxToolRounds;
            var body = new JsonObject
            {
                ["model"] = _opt.GenerationModel,
                ["stream"] = false,
                ["keep_alive"] = _opt.KeepAlive,
                ["options"] = new JsonObject { ["temperature"] = 0.2 },
                ["messages"] = messages.DeepClone(),
            };
            if (allowTools) body["tools"] = toolArray.DeepClone();
            if (_opt.Think is { } think) body["think"] = think;

            var response = await PostAsync("api/chat", body, ct);
            if (response["message"] is not JsonObject message) throw ModelHttp.Unavailable("Ollama returned no message");

            var calls = (message["tool_calls"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
            if (calls.Count == 0 || !allowTools)
            {
                var content = message["content"]?.GetValue<string>() ?? "";
                content = ModelHttp.ThinkBlock().Replace(content, "").Trim();
                return content.Length > 0 ? content : throw ModelHttp.Unavailable("the local model returned an empty answer");
            }

            messages.Add(message.DeepClone());
            foreach (var call in calls)
            {
                var name = call["function"]?["name"]?.GetValue<string>() ?? "";
                var arguments = call["function"]?["arguments"];
                if (arguments is JsonValue raw && raw.GetValueKind() == JsonValueKind.String)
                    arguments = JsonNode.Parse(raw.GetValue<string>());
                var result = await executeTool(new ToolCall(name, ModelHttp.ToElement(arguments)), ct);
                messages.Add(new JsonObject { ["role"] = "tool", ["tool_name"] = name, ["content"] = result.ToJsonString() });
            }
        }
    }

    /// <summary>Installed model names; used by the status endpoint.</summary>
    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct)
    {
        using var response = await clients.CreateClient(KnowledgeModule.OllamaClient).GetAsync(new Uri(BaseUri, "api/tags"), ct);
        response.EnsureSuccessStatusCode();
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
        return (json?["models"] as JsonArray)?.OfType<JsonObject>().Select(m => m["name"]?.GetValue<string>() ?? "").ToList() ?? [];
    }

    private Uri BaseUri => new(_opt.BaseUrl.TrimEnd('/') + "/");

    private static JsonObject Message(string role, string content) => new() { ["role"] = role, ["content"] = content };

    private Task<JsonNode> PostAsync(string path, JsonNode body, CancellationToken ct) =>
        ModelHttp.PostAsync(clients.CreateClient(KnowledgeModule.OllamaClient), new Uri(BaseUri, path), body, "Ollama", null, ct);
}
