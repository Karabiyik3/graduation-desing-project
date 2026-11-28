using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Xunit;
using Erp.Api.Domain;
using Erp.Api.Knowledge;

namespace Erp.Api.Tests;

/// <summary>Fallback model: used for overload before any tool ran; never after a tool side effect or for a rejected key.</summary>
public sealed class GeminiFallbackTests
{
    private const string Answer = """{ "candidates": [ { "content": { "role": "model", "parts": [ { "text": "ok" } ] } } ] }""";
    private const string ToolCallAnswer = """{ "candidates": [ { "content": { "role": "model", "parts": [ { "functionCall": { "name": "propose_own_leave", "args": {} } } ] } } ] }""";

    [Fact]
    public async Task Overloaded_primary_switches_the_whole_turn_to_the_fallback_model()
    {
        var http = new ScriptedHandler((HttpStatusCode.ServiceUnavailable, "{}"), (HttpStatusCode.OK, Answer));
        var gateway = Gateway(http);
        var text = await gateway.RunAsync("system", [], "question", [], (_, _) => throw new InvalidOperationException(), 0, default);
        Assert.Equal(("ok", "fallback-model"), (text, gateway.GenerationModelId));
        Assert.Equal(["primary-model", "fallback-model"], http.Models);
    }

    [Fact]
    public async Task No_fallback_after_a_tool_ran_or_when_the_key_is_rejected()
    {
        var afterTool = new ScriptedHandler((HttpStatusCode.OK, ToolCallAnswer), (HttpStatusCode.ServiceUnavailable, "{}"));
        var executed = 0;
        var tools = new[] { new ToolSpec("propose_own_leave", "test", new JsonObject { ["type"] = "object" }) };
        var error = await Assert.ThrowsAsync<DomainException>(() => Gateway(afterTool).RunAsync("system", [], "question", tools,
            (_, _) => { executed++; return Task.FromResult<JsonNode>(new JsonObject()); }, 2, default));
        Assert.Equal((503, 1), (error.Status, executed));
        Assert.Equal(["primary-model", "primary-model"], afterTool.Models);

        var rejected = new ScriptedHandler((HttpStatusCode.Unauthorized, "{}"));
        await Assert.ThrowsAsync<DomainException>(() => Gateway(rejected).RunAsync("system", [], "question", [], (_, _) => throw new InvalidOperationException(), 0, default));
        Assert.Equal(["primary-model"], rejected.Models);
    }

    private static GeminiGateway Gateway(ScriptedHandler handler) => new(new Factory(handler), Options.Create(new KnowledgeOptions
    {
        Gemini = new GeminiOptions { ApiKey = "synthetic-test-key", GenerationModel = "primary-model", FallbackGenerationModel = "fallback-model" },
    }));

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class ScriptedHandler(params (HttpStatusCode Status, string Body)[] responses) : HttpMessageHandler
    {
        private int _next;
        public List<string> Models { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Models.Add(path[(path.IndexOf("/models/", StringComparison.Ordinal) + 8)..path.IndexOf(':', StringComparison.Ordinal)]);
            var (status, body) = responses[_next++];
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
