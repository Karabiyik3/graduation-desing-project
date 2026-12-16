namespace Erp.Api.Knowledge;

/// <summary>
/// S09 Knowledge and AI configuration (section "Knowledge"). The ERP starts without it; AI routes
/// then answer 503 ai_model_unavailable. Keys belong in appsettings.Local.json or environment
/// variables, never in Git.
/// </summary>
public sealed class KnowledgeOptions
{
    public const string SectionName = "Knowledge";

    /// <summary>"Gemini" (hosted, default) or "Ollama" (local open-source models).</summary>
    public string Provider { get; set; } = "Gemini";
    public GeminiOptions Gemini { get; set; } = new();
    public OllamaOptions Ollama { get; set; } = new();
    public RetrievalOptions Retrieval { get; set; } = new();
    public WorkerOptions Worker { get; set; } = new();
    public RecruitmentAiOptions Recruitment { get; set; } = new();
    public long MaxUploadBytes { get; set; } = 2 * 1024 * 1024;

    public bool UsesOllama => string.Equals(Provider, "Ollama", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// With Provider "Gemini": answer a turn with the local Ollama generation model (section "Ollama") when Gemini is
    /// unavailable before any tool ran. Off by default because it needs Ollama and the model on the machine.
    /// </summary>
    public bool LocalFallback { get; set; }
}

public sealed class GeminiOptions
{
    /// <summary>Falls back to the GEMINI_API_KEY environment variable.</summary>
    public string ApiKey { get; set; } = "";
    public string GenerationModel { get; set; } = "gemini-3.5-flash";
    /// <summary>Used for a whole turn when the primary model is overloaded or times out before any tool ran; empty disables it.</summary>
    public string FallbackGenerationModel { get; set; } = "gemini-3.5-flash-lite";
    /// <summary>How long the first primary call may take before the fallback model is tried.</summary>
    public int PrimaryAttemptSeconds { get; set; } = 20;
    public string EmbeddingModel { get; set; } = "gemini-embedding-001";
    public int TimeoutSeconds { get; set; } = 40;
}

public sealed class OllamaOptions
{
    public string BaseUrl { get; set; } = "http://127.0.0.1:11434";
    public string GenerationModel { get; set; } = "qwen3:8b";
    /// <summary>768-dimensional, matching the vector(768) column.</summary>
    public string EmbeddingModel { get; set; } = "nomic-embed-text";
    public string DocumentPrefix { get; set; } = "search_document: ";
    public string QueryPrefix { get; set; } = "search_query: ";
    public int TimeoutSeconds { get; set; } = 180;
    /// <summary>false disables reasoning mode on thinking models (much faster); null keeps the model default.</summary>
    public bool? Think { get; set; } = false;
    public string KeepAlive { get; set; } = "30m";
}

public sealed class RetrievalOptions
{
    public int TopK { get; set; } = 5;
    /// <summary>Cosine distance cut-off; passages farther than this never reach the model.</summary>
    public double MaxDistance { get; set; } = 0.65;
    public int MaxToolRounds { get; set; } = 4;
    public int HistoryMessages { get; set; } = 6;
}

/// <summary>
/// CV text is personal data. With a hosted provider the CV AI features stay off unless this is set explicitly
/// (synthetic demo data only); the local Ollama provider keeps CV text on the machine.
/// </summary>
public sealed class RecruitmentAiOptions
{
    public bool AllowHostedModel { get; set; }
}

public sealed class WorkerOptions
{
    public int PollSeconds { get; set; } = 3;
    public int LeaseSeconds { get; set; } = 180;
    public int MaxAttempts { get; set; } = 3;
}
