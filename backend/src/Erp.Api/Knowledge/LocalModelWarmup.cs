using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Erp.Api.Knowledge;

/// <summary>
/// Keeps the local Ollama generation model in memory while the API runs (LocalFallback or Provider "Ollama"), so the
/// first local answer does not wait for the model to load (several seconds on a laptop). It only sends Ollama's
/// load request with keep_alive and repeats it before keep_alive expires; no text is generated and failures are
/// logged, never thrown.
/// </summary>
public sealed class LocalModelWarmup(IHttpClientFactory clients, IOptions<KnowledgeOptions> options, ILogger<LocalModelWarmup> log) : BackgroundService
{
    private static readonly TimeSpan Refresh = TimeSpan.FromMinutes(20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opt = options.Value;
        if (!opt.LocalFallback && !opt.UsesOllama) return;
        var uri = new Uri(opt.Ollama.BaseUrl.TrimEnd('/') + "/api/generate");
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // A generate request without a prompt only loads the model and resets its keep-alive timer.
                var body = new JsonObject { ["model"] = opt.Ollama.GenerationModel, ["keep_alive"] = opt.Ollama.KeepAlive };
                using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
                using var response = await clients.CreateClient(KnowledgeModule.OllamaClient).PostAsync(uri, content, stoppingToken);
                if (response.IsSuccessStatusCode) log.LogInformation("Local model {Model} is loaded for fallback answers.", opt.Ollama.GenerationModel);
                else log.LogWarning("Local model {Model} could not be loaded (HTTP {Status}); run: ollama pull {Model}.", opt.Ollama.GenerationModel, (int)response.StatusCode, opt.Ollama.GenerationModel);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !stoppingToken.IsCancellationRequested)
            {
                log.LogWarning("Ollama is not reachable at {Url}; local fallback answers will fail until it runs.", opt.Ollama.BaseUrl);
            }
            try { await Task.Delay(Refresh, stoppingToken); }
            catch (TaskCanceledException) { return; }
        }
    }
}
