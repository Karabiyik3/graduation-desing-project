using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using Erp.Api.Domain;
using Erp.Api.Knowledge;

namespace Erp.Api.Tests;

/// <summary>Knowledge:LocalFallback: the local model answers when Gemini is unavailable, never after a tool ran.</summary>
public sealed class LocalFallbackTests
{
    private static readonly ToolSpec[] Tools = [new("propose_own_leave", "test", new JsonObject { ["type"] = "object" })];

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]   // quota / tokens exhausted
    [InlineData(HttpStatusCode.ServiceUnavailable)] // overloaded
    [InlineData(HttpStatusCode.Unauthorized)]       // key rejected
    public async Task Gemini_errors_before_any_tool_move_the_turn_to_the_local_model(HttpStatusCode status)
    {
        var local = new FakeModel("local answer");
        var gateway = new LocalFallbackGateway(Gemini(new Handler(status)), local, NullLogger<LocalFallbackGateway>.Instance);
        var answer = await gateway.RunAsync("system", [], "question", Tools, (_, _) => throw new InvalidOperationException(), 2, default);
        Assert.Equal(("local answer", "ollama/test", true, 1), (answer, gateway.GenerationModelId, gateway.UsedLocal, local.Calls));
    }

    [Fact]
    public async Task No_connection_to_Gemini_moves_the_turn_to_the_local_model()
    {
        var local = new FakeModel("offline answer");
        var gateway = new LocalFallbackGateway(Gemini(new Handler(null)), local, NullLogger<LocalFallbackGateway>.Instance);
        Assert.Equal("offline answer", await gateway.RunAsync("system", [], "question", [], (_, _) => throw new InvalidOperationException(), 0, default));
        Assert.True(gateway.UsedLocal);
    }

    [Fact]
    public async Task No_local_retry_after_a_tool_ran_or_for_non_model_errors()
    {
        var local = new FakeModel("must not run");
        var afterTool = new LocalFallbackGateway(new ToolThenFail(), local, NullLogger<LocalFallbackGateway>.Instance);
        var executed = 0;
        var error = await Assert.ThrowsAsync<DomainException>(() => afterTool.RunAsync("system", [], "question", Tools,
            (_, _) => { executed++; return Task.FromResult<JsonNode>(new JsonObject()); }, 2, default));
        Assert.Equal((503, 1, 0), (error.Status, executed, local.Calls));

        var validation = new LocalFallbackGateway(new FakeModel(new DomainException(422, "invalid", "bad input")), local, NullLogger<LocalFallbackGateway>.Instance);
        Assert.Equal(422, (await Assert.ThrowsAsync<DomainException>(() => validation.RunAsync("s", [], "q", [], (_, _) => throw new InvalidOperationException(), 0, default))).Status);
        Assert.Equal(0, local.Calls);

        var healthy = new LocalFallbackGateway(new FakeModel("gemini answer"), local, NullLogger<LocalFallbackGateway>.Instance);
        Assert.Equal("gemini answer", await healthy.RunAsync("s", [], "q", [], (_, _) => throw new InvalidOperationException(), 0, default));
        Assert.Equal((false, 0), (healthy.UsedLocal, local.Calls));
    }

    [Fact]
    public async Task Picking_the_local_model_never_calls_Gemini()
    {
        var gemini = new FakeModel("gemini answer");
        var local = new FakeModel("local answer");
        var gateway = new LocalFallbackGateway(gemini, local, NullLogger<LocalFallbackGateway>.Instance) { PreferLocal = true };
        Assert.Equal("local answer", await gateway.RunAsync("s", [], "q", [], (_, _) => throw new InvalidOperationException(), 0, default));
        Assert.Equal((0, 1, "ollama/test"), (gemini.Calls, local.Calls, gateway.GenerationModelId));
    }

    private static GeminiGateway Gemini(HttpMessageHandler handler) => new(new Factory(handler), Options.Create(new KnowledgeOptions
    {
        Gemini = new GeminiOptions { ApiKey = "synthetic-test-key", GenerationModel = "primary-model", FallbackGenerationModel = "" },
    }));

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    /// <summary>Returns the given status for every call; null simulates a refused connection.</summary>
    private sealed class Handler(HttpStatusCode? status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            status is { } code
                ? Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent("{}", Encoding.UTF8, "application/json") })
                : throw new HttpRequestException("connection refused");
    }

    private sealed class FakeModel : IModelGateway
    {
        private readonly string? _answer;
        private readonly Exception? _error;
        public FakeModel(string answer) => _answer = answer;
        public FakeModel(Exception error) => _error = error;
        public int Calls { get; private set; }
        public string GenerationModelId => "ollama/test";
        public string EmbeddingModelId => "ollama/embed";
        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, EmbeddingPurpose purpose, string? title, CancellationToken ct) => throw new InvalidOperationException();
        public Task<string> RunAsync(string systemInstruction, IReadOnlyList<ChatTurn> history, string userMessage, IReadOnlyList<ToolSpec> tools,
            Func<ToolCall, CancellationToken, Task<JsonNode>> executeTool, int maxToolRounds, CancellationToken ct)
        {
            Calls++;
            return _error is null ? Task.FromResult(_answer!) : Task.FromException<string>(_error);
        }
    }

    /// <summary>Runs one tool, then fails like an overloaded provider.</summary>
    private sealed class ToolThenFail : IModelGateway
    {
        public string GenerationModelId => "gemini/test";
        public string EmbeddingModelId => "gemini/embed";
        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, EmbeddingPurpose purpose, string? title, CancellationToken ct) => throw new InvalidOperationException();
        public async Task<string> RunAsync(string systemInstruction, IReadOnlyList<ChatTurn> history, string userMessage, IReadOnlyList<ToolSpec> tools,
            Func<ToolCall, CancellationToken, Task<JsonNode>> executeTool, int maxToolRounds, CancellationToken ct)
        {
            await executeTool(new ToolCall("propose_own_leave", System.Text.Json.JsonSerializer.SerializeToElement(new { })), ct);
            throw new DomainException(503, "ai_model_unavailable", "overloaded");
        }
    }
}
