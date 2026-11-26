using Microsoft.Extensions.Options;
using YusufErp.Api.Domain;

namespace YusufErp.Api.Knowledge;

/// <summary>
/// Bounded hosted indexing worker (SDD 3.6). Jobs persist in PostgreSQL; one short statement claims a
/// due job with a lease, embedding runs outside any transaction, and an expired lease makes
/// interrupted work recoverable. It stays idle while the ERP database is not configured.
/// </summary>
public sealed partial class IngestionWorker(
    KnowledgeDatabase database,
    IServiceScopeFactory scopes,
    IOptions<KnowledgeOptions> options,
    ILogger<IngestionWorker> logger) : BackgroundService
{
    private readonly WorkerOptions _opt = options.Value.Worker;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var idle = TimeSpan.FromSeconds(Math.Max(1, _opt.PollSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            if (!database.IsConfigured)
            {
                await DelayAsync(TimeSpan.FromMinutes(1), stoppingToken);
                continue;
            }
            try
            {
                using var scope = scopes.CreateScope();
                var store = scope.ServiceProvider.GetRequiredService<KnowledgeStore>();
                var job = await store.ClaimJobAsync(_opt.LeaseSeconds, stoppingToken);
                if (job is null)
                {
                    await DelayAsync(idle, stoppingToken);
                    continue;
                }
                try
                {
                    await ProcessAsync(scope.ServiceProvider, store, job, stoppingToken);
                }
                catch (Exception ex) when (ex is Npgsql.NpgsqlException or InvalidOperationException)
                {
                    // Unexpected storage error: count the attempt so a job can never loop forever.
                    JobFailed(logger, job.VersionId, ex.GetType().Name);
                    await store.FailJobAsync(job, "indexing_error", permanent: false, _opt.MaxAttempts, CancellationToken.None);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is Npgsql.NpgsqlException or DomainException or InvalidOperationException)
            {
                // Typically: knowledge migration not applied yet, or the database is down.
                WorkerLoopFailed(logger, ex.GetType().Name);
                await DelayAsync(TimeSpan.FromSeconds(30), stoppingToken);
            }
        }
    }

    private async Task ProcessAsync(IServiceProvider services, KnowledgeStore store, ClaimedJob job, CancellationToken ct)
    {
        var source = await store.StartIndexingAsync(job.VersionId, ct);
        if (source is null)
        {
            await store.FailJobAsync(job, "version_state", permanent: true, _opt.MaxAttempts, ct);
            return;
        }

        var text = TextChunker.Decode(source.Content);
        IReadOnlyList<Chunk> chunks = text is null ? [] : TextChunker.Split(text);
        if (chunks.Count == 0)
        {
            await store.FailJobAsync(job, "no_text", permanent: true, _opt.MaxAttempts, ct);
            return;
        }

        var model = services.GetRequiredService<IModelGateway>();
        IReadOnlyList<float[]> embeddings;
        try
        {
            embeddings = await model.EmbedAsync(chunks.Select(c => c.Content).ToList(), EmbeddingPurpose.Document, source.Title, ct);
        }
        catch (DomainException ex) when (ex.Status == 503)
        {
            EmbeddingFailed(logger, job.VersionId, ex.Message);
            await store.FailJobAsync(job, "embedding_unavailable", permanent: false, _opt.MaxAttempts, ct);
            return;
        }

        if (await store.CompleteIndexingAsync(job, chunks, embeddings, model.EmbeddingModelId, ct))
            Indexed(logger, job.VersionId, chunks.Count, model.EmbeddingModelId);
    }

    private static async Task DelayAsync(TimeSpan delay, CancellationToken ct)
    {
        try { await Task.Delay(delay, ct); }
        catch (OperationCanceledException) { /* shutting down */ }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Knowledge indexing loop paused. ExceptionType={ExceptionType}")]
    private static partial void WorkerLoopFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Indexing job for version {VersionId} failed. ExceptionType={ExceptionType}")]
    private static partial void JobFailed(ILogger logger, Guid versionId, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Embedding failed for version {VersionId}: {Reason}")]
    private static partial void EmbeddingFailed(ILogger logger, Guid versionId, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Indexed version {VersionId}: {Count} passages with {Model}")]
    private static partial void Indexed(ILogger logger, Guid versionId, int count, string model);
}
