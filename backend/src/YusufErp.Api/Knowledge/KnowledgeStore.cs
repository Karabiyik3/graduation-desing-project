using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using Npgsql;
using YusufErp.Api.Configuration;
using YusufErp.Api.Domain;

namespace YusufErp.Api.Knowledge;

public sealed record ClaimedJob(Guid JobId, Guid VersionId, int Attempt);
public sealed record IndexingSource(Guid VersionId, string Title, byte[] Content, string Status);
public sealed record PassageHit(Guid PassageId, Guid VersionId, string Title, string Version, string Location, string Content, double Distance);
public sealed record StoredSource(Guid OwnerId, bool Allowed, string Title, string Version, string VersionStatus, bool IsCurrent, string Location, string Content);
public sealed record SavedReference(string Label, Guid? PassageId, Guid? VersionId, string? RecordType, string? RecordReference);
public sealed record NewVersion(Guid? DocumentId, string Title, string Version, string FileName, string ContentType, string Sha256, byte[] Content, IReadOnlyList<Guid> RoleIds);

/// <summary>
/// Owns the connection pool for the knowledge schema. It uses the same restricted erp_runtime
/// connection as the ERP; the knowledge schema has its own grants (migration KnowledgeSchema).
/// </summary>
public sealed class KnowledgeDatabase(IOptions<ErpOptions> options) : IAsyncDisposable
{
    private readonly Lock _gate = new();
    private NpgsqlDataSource? _source;

    public bool IsConfigured => options.Value.Enabled && !string.IsNullOrWhiteSpace(options.Value.RuntimeConnection);

    public NpgsqlDataSource Source
    {
        get
        {
            if (!IsConfigured)
                throw new DomainException(503, "erp_not_initialized", "Configure and migrate the local ERP database first.");
            lock (_gate)
            {
                return _source ??= NpgsqlDataSource.Create(options.Value.RuntimeConnection);
            }
        }
    }

    public ValueTask DisposeAsync() => _source?.DisposeAsync() ?? ValueTask.CompletedTask;
}

/// <summary>
/// Explicit SQL for the knowledge schema (SDD 3.4 allows explicit SQL for vector search and leases).
/// Multi-row changes run in one short transaction; no transaction is held during a model call.
/// </summary>
public sealed class KnowledgeStore(KnowledgeDatabase database)
{
    private NpgsqlDataSource Db => database.Source;

    // ------------------------------------------------------------------ roles

    public async Task<Dictionary<string, Guid>> RoleIdsAsync(IReadOnlyCollection<string> names, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var cmd = Command(conn, null, "SELECT name, id FROM erp.roles WHERE name = ANY(@names)", ("names", names.ToArray()));
        var result = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) result[r.GetString(0)] = r.GetGuid(1);
        return result;
    }

    // ------------------------------------------------------------------ AI01 / AI02 and SD25 lifecycle

    public async Task<(Guid DocumentId, Guid VersionId)> InsertVersionAsync(NewVersion input, Guid actorId, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var documentId = input.DocumentId ?? Guid.NewGuid();
        if (input.DocumentId is null)
        {
            await ExecAsync(conn, tx, ct, "INSERT INTO knowledge.knowledge_documents (id, title, created_by) VALUES (@id, @title, @by)",
                ("id", documentId), ("title", input.Title), ("by", actorId));
        }
        else
        {
            var found = await ScalarAsync(conn, tx, ct, "SELECT id FROM knowledge.knowledge_documents WHERE id = @id FOR UPDATE", ("id", documentId));
            Rules.Require(found is not null, "document_not_found", "The document does not exist.", 404);
        }

        var versionId = Guid.NewGuid();
        try
        {
            await ExecAsync(conn, tx, ct, """
                INSERT INTO knowledge.document_versions
                    (id, document_id, version, object_key, file_name, content_type, sha256, content, status, created_by)
                VALUES (@id, @doc, @ver, @key, @file, @type, @sha, @content, 'Queued', @by)
                """,
                ("id", versionId), ("doc", documentId), ("ver", input.Version), ("key", "db:" + input.Sha256),
                ("file", input.FileName), ("type", input.ContentType), ("sha", input.Sha256), ("content", input.Content), ("by", actorId));
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new DomainException(409, "duplicate_version", "This version label already exists for the document.");
        }

        foreach (var roleId in input.RoleIds.Distinct())
            await ExecAsync(conn, tx, ct, "INSERT INTO knowledge.document_roles (document_version_id, role_id) VALUES (@v, @r)", ("v", versionId), ("r", roleId));

        await ExecAsync(conn, tx, ct, "INSERT INTO knowledge.ingestion_jobs (id, document_version_id, status) VALUES (@id, @v, 'Queued')",
            ("id", Guid.NewGuid()), ("v", versionId));

        await tx.CommitAsync(ct);
        return (documentId, versionId);
    }

    public async Task<string> ActivateAsync(Guid versionId, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        string status;
        Guid documentId;
        Guid? previous;
        await using (var cmd = Command(conn, tx, """
            SELECT v.status, v.document_id, d.active_version_id
            FROM knowledge.document_versions v
            JOIN knowledge.knowledge_documents d ON d.id = v.document_id
            WHERE v.id = @id
            FOR UPDATE OF v, d
            """, ("id", versionId)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            Rules.Require(await r.ReadAsync(ct), "version_not_found", "The document version does not exist.", 404);
            status = r.GetString(0);
            documentId = r.GetGuid(1);
            previous = r.IsDBNull(2) ? null : r.GetGuid(2);
        }

        Rules.Require(status == "Ready", "version_not_ready", $"Only a Ready version can be activated (current: {status}).", 409);
        if (previous is { } old && old != versionId)
            await ExecAsync(conn, tx, ct, "UPDATE knowledge.document_versions SET status = 'Superseded', version_counter = version_counter + 1 WHERE id = @id AND status = 'Active'", ("id", old));
        await ExecAsync(conn, tx, ct, "UPDATE knowledge.document_versions SET status = 'Active', version_counter = version_counter + 1 WHERE id = @id", ("id", versionId));
        await ExecAsync(conn, tx, ct, "UPDATE knowledge.knowledge_documents SET active_version_id = @v WHERE id = @d", ("v", versionId), ("d", documentId));
        await tx.CommitAsync(ct);
        return "Active";
    }

    public async Task<string> DeactivateAsync(Guid versionId, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var status = await LockStatusAsync(conn, tx, versionId, ct);
        Rules.Require(status == "Active", "version_not_active", $"Only the Active version can be deactivated (current: {status}).", 409);
        await ExecAsync(conn, tx, ct, "UPDATE knowledge.document_versions SET status = 'Deactivated', version_counter = version_counter + 1 WHERE id = @id", ("id", versionId));
        await ExecAsync(conn, tx, ct, "UPDATE knowledge.knowledge_documents SET active_version_id = NULL WHERE active_version_id = @id", ("id", versionId));
        await tx.CommitAsync(ct);
        return "Deactivated";
    }

    /// <summary>
    /// Failed -> Queued (SD25 authorized retry). For a Ready/Active version (e.g. after a model change) a new
    /// staged version with the same content and roles is created instead, so passages already cited by
    /// earlier answers stay intact; the administrator activates the new version when it is Ready.
    /// </summary>
    public async Task<(Guid VersionId, string Status)> QueueAgainAsync(Guid versionId, Guid actorId, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var status = await LockStatusAsync(conn, tx, versionId, ct);
        Rules.Require(status is "Failed" or "Ready" or "Active", "version_not_retryable", $"This version cannot be indexed again (current: {status}).", 409);

        var target = versionId;
        if (status == "Failed")
        {
            await ExecAsync(conn, tx, ct, "UPDATE knowledge.document_versions SET status = 'Queued', failure_code = NULL, version_counter = version_counter + 1 WHERE id = @id", ("id", versionId));
        }
        else
        {
            var staged = await ScalarAsync(conn, tx, ct, """
                SELECT count(*) FROM knowledge.document_versions
                WHERE document_id = (SELECT document_id FROM knowledge.document_versions WHERE id = @id) AND status IN ('Queued','Indexing')
                """, ("id", versionId));
            Rules.Require(Convert.ToInt64(staged, CultureInfo.InvariantCulture) == 0, "indexing_in_progress", "A version of this document is already being indexed.", 409);
            target = Guid.NewGuid();
            try
            {
                await ExecAsync(conn, tx, ct, """
                    INSERT INTO knowledge.document_versions
                        (id, document_id, version, object_key, file_name, content_type, sha256, content, status, created_by)
                    SELECT @new, v.document_id,
                           left(v.version, 30) || '-r' || (SELECT count(*) + 1 FROM knowledge.document_versions x WHERE x.document_id = v.document_id),
                           v.object_key, v.file_name, v.content_type, v.sha256, v.content, 'Queued', @by
                    FROM knowledge.document_versions v WHERE v.id = @id
                    """, ("new", target), ("by", actorId), ("id", versionId));
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw new DomainException(409, "duplicate_version", "A re-index version with this label already exists.");
            }
            await ExecAsync(conn, tx, ct, """
                INSERT INTO knowledge.document_roles (document_version_id, role_id)
                SELECT @new, role_id FROM knowledge.document_roles WHERE document_version_id = @id
                """, ("new", target), ("id", versionId));
        }
        await ExecAsync(conn, tx, ct, "INSERT INTO knowledge.ingestion_jobs (id, document_version_id, status) VALUES (@id, @v, 'Queued')", ("id", Guid.NewGuid()), ("v", target));
        await tx.CommitAsync(ct);
        return (target, "Queued");
    }

    public async Task<IReadOnlyList<DocumentDto>> ListDocumentsAsync(string currentEmbeddingModel, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var cmd = Command(conn, null, """
            SELECT d.id, d.title, d.active_version_id,
                   v.id, v.version, v.status, v.file_name, v.failure_code, v.created_at, v.embedding_model,
                   (SELECT count(*) FROM knowledge.passages p WHERE p.document_version_id = v.id),
                   COALESCE((SELECT array_agg(r.name ORDER BY r.name) FROM knowledge.document_roles dr
                             JOIN erp.roles r ON r.id = dr.role_id WHERE dr.document_version_id = v.id), '{}'::text[]),
                   EXISTS (SELECT 1 FROM knowledge.ingestion_jobs j WHERE j.document_version_id = v.id AND j.status IN ('Queued','Running'))
            FROM knowledge.knowledge_documents d
            JOIN knowledge.document_versions v ON v.document_id = d.id
            ORDER BY d.title, v.created_at
            """);

        var docs = new List<DocumentDto>();
        var versions = new Dictionary<Guid, List<DocumentVersionDto>>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var documentId = r.GetGuid(0);
            if (!versions.TryGetValue(documentId, out var list))
            {
                list = [];
                versions[documentId] = list;
                docs.Add(new DocumentDto(documentId, r.GetString(1), r.IsDBNull(2) ? null : r.GetGuid(2), list));
            }
            var model = r.IsDBNull(9) ? null : r.GetString(9);
            list.Add(new DocumentVersionDto(r.GetGuid(3), r.GetString(4), r.GetString(5), r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7), r.GetFieldValue<DateTimeOffset>(8), model,
                model is not null && model != currentEmbeddingModel, (int)r.GetInt64(10), r.GetFieldValue<string[]>(11), r.GetBoolean(12)));
        }
        return docs;
    }

    // ------------------------------------------------------------------ ingestion worker

    public async Task<ClaimedJob?> ClaimJobAsync(int leaseSeconds, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var cmd = Command(conn, null, """
            UPDATE knowledge.ingestion_jobs j
            SET status = 'Running', attempt_count = j.attempt_count + 1, lease_until = now() + make_interval(secs => @lease)
            WHERE j.id = (
                SELECT id FROM knowledge.ingestion_jobs
                WHERE (status = 'Queued' AND next_attempt_at <= now()) OR (status = 'Running' AND lease_until < now())
                ORDER BY next_attempt_at
                LIMIT 1
                FOR UPDATE SKIP LOCKED)
            RETURNING j.id, j.document_version_id, j.attempt_count
            """, ("lease", leaseSeconds));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new ClaimedJob(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2)) : null;
    }

    /// <summary>Queued -> Indexing. Only versions that were never searchable are (re)built.</summary>
    public async Task<IndexingSource?> StartIndexingAsync(Guid versionId, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var cmd = Command(conn, null, """
            UPDATE knowledge.document_versions v
            SET status = 'Indexing'
            FROM knowledge.knowledge_documents d
            WHERE v.id = @id AND d.id = v.document_id AND v.status IN ('Queued','Indexing')
            RETURNING v.id, d.title, v.content, v.status
            """, ("id", versionId));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new IndexingSource(r.GetGuid(0), r.GetString(1), r.GetFieldValue<byte[]>(2), r.GetString(3)) : null;
    }

    public async Task<bool> CompleteIndexingAsync(ClaimedJob job, IReadOnlyList<Chunk> chunks, IReadOnlyList<float[]> embeddings,
        string embeddingModel, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        // Lease check: a job reclaimed by another worker is never completed twice.
        await using (var check = Command(conn, tx, "SELECT status, attempt_count FROM knowledge.ingestion_jobs WHERE id = @id FOR UPDATE", ("id", job.JobId)))
        await using (var r = await check.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct) || r.GetString(0) != "Running" || r.GetInt32(1) != job.Attempt) return false;
        }

        await ExecAsync(conn, tx, ct, "DELETE FROM knowledge.passages WHERE document_version_id = @v", ("v", job.VersionId));
        for (var i = 0; i < chunks.Count; i++)
        {
            await ExecAsync(conn, tx, ct, """
                INSERT INTO knowledge.passages (id, document_version_id, ordinal, location, content, embedding)
                VALUES (@id, @v, @ord, @loc, @content, CAST(@emb AS extensions.vector))
                """,
                ("id", Guid.NewGuid()), ("v", job.VersionId), ("ord", chunks[i].Ordinal), ("loc", chunks[i].Location),
                ("content", chunks[i].Content), ("emb", VectorLiteral(embeddings[i])));
        }

        await ExecAsync(conn, tx, ct, """
            UPDATE knowledge.document_versions
            SET status = CASE WHEN status IN ('Queued','Indexing') THEN 'Ready' ELSE status END,
                embedding_model = @model, dimension = @dim, failure_code = NULL, version_counter = version_counter + 1
            WHERE id = @v
            """, ("model", embeddingModel), ("dim", KnowledgeSchemaDimension.Value), ("v", job.VersionId));
        await ExecAsync(conn, tx, ct, "UPDATE knowledge.ingestion_jobs SET status = 'Succeeded', lease_until = NULL WHERE id = @id", ("id", job.JobId));
        await tx.CommitAsync(ct);
        return true;
    }

    public async Task FailJobAsync(ClaimedJob job, string errorCode, bool permanent, int maxAttempts, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (permanent || job.Attempt >= maxAttempts)
        {
            await ExecAsync(conn, tx, ct, "UPDATE knowledge.ingestion_jobs SET status = 'Failed', lease_until = NULL, last_error_code = @e WHERE id = @id",
                ("e", errorCode), ("id", job.JobId));
            await ExecAsync(conn, tx, ct, """
                UPDATE knowledge.document_versions SET status = 'Failed', failure_code = @e, version_counter = version_counter + 1
                WHERE id = @v AND status IN ('Queued','Indexing')
                """, ("e", errorCode), ("v", job.VersionId));
        }
        else
        {
            await ExecAsync(conn, tx, ct, """
                UPDATE knowledge.ingestion_jobs
                SET status = 'Queued', lease_until = NULL, last_error_code = @e, next_attempt_at = now() + make_interval(secs => @b)
                WHERE id = @id
                """, ("e", errorCode), ("b", 10 * (1 << Math.Min(job.Attempt, 6))), ("id", job.JobId));
            await ExecAsync(conn, tx, ct, "UPDATE knowledge.document_versions SET status = 'Queued' WHERE id = @v AND status = 'Indexing'", ("v", job.VersionId));
        }
        await tx.CommitAsync(ct);
    }

    // ------------------------------------------------------------------ AI03 retrieval

    /// <summary>
    /// Deny before retrieval: only Active versions whose roles intersect the actor's CURRENT ERP
    /// roles (erp.user_roles) and that were embedded by the current model are searched (SEC01, SC10).
    /// </summary>
    public async Task<IReadOnlyList<PassageHit>> SearchAsync(float[] query, string embeddingModel, Guid actorId, int topK, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var cmd = Command(conn, null, """
            SELECT p.id, v.id, d.title, v.version, p.location, p.content,
                   (p.embedding OPERATOR(extensions.<=>) CAST(@q AS extensions.vector)) AS distance
            FROM knowledge.passages p
            JOIN knowledge.document_versions v ON v.id = p.document_version_id
            JOIN knowledge.knowledge_documents d ON d.active_version_id = v.id
            WHERE v.status = 'Active'
              AND v.embedding_model = @model
              AND EXISTS (SELECT 1 FROM knowledge.document_roles dr
                          JOIN erp.user_roles ur ON ur.role_id = dr.role_id
                          WHERE dr.document_version_id = v.id AND ur.user_id = @actor)
            ORDER BY distance
            LIMIT @k
            """, ("q", VectorLiteral(query)), ("model", embeddingModel), ("actor", actorId), ("k", topK));

        var hits = new List<PassageHit>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            hits.Add(new PassageHit(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetDouble(6)));
        return hits;
    }

    // ------------------------------------------------------------------ sessions and citations

    public async Task<Guid> EnsureSessionAsync(Guid? sessionId, Guid ownerId, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        if (sessionId is { } id)
        {
            var owner = await ScalarAsync(conn, null, ct, "SELECT owner_id FROM knowledge.assistant_sessions WHERE id = @id", ("id", id));
            Rules.Require(owner is Guid o && o == ownerId, "session_not_accessible", "This assistant session is not accessible.", 403);
            return id;
        }
        var newId = Guid.NewGuid();
        await ExecAsync(conn, null, ct, "INSERT INTO knowledge.assistant_sessions (id, owner_id) VALUES (@id, @o)", ("id", newId), ("o", ownerId));
        return newId;
    }

    public async Task<IReadOnlyList<ChatTurn>> RecentTurnsAsync(Guid sessionId, int limit, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var cmd = Command(conn, null, """
            SELECT role, redacted_text FROM (
                SELECT role, redacted_text, created_at FROM knowledge.assistant_messages
                WHERE session_id = @s ORDER BY created_at DESC LIMIT @n) recent
            ORDER BY created_at
            """, ("s", sessionId), ("n", limit));
        var turns = new List<ChatTurn>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) turns.Add(new ChatTurn(r.GetString(0), r.GetString(1)));
        return turns;
    }

    /// <summary>Stores the question, the answer and one source_reference per cited evidence item. Returns ids by label.</summary>
    public async Task<(Guid MessageId, Dictionary<string, Guid> References)> SaveExchangeAsync(Guid sessionId, string question, string answer,
        bool grounded, string modelId, IReadOnlyList<SavedReference> references, DateTimeOffset retrievedAt, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await ExecAsync(conn, tx, ct, "INSERT INTO knowledge.assistant_messages (id, session_id, role, redacted_text) VALUES (@id, @s, 'user', @t)",
            ("id", Guid.NewGuid()), ("s", sessionId), ("t", question));
        var answerId = Guid.NewGuid();
        await ExecAsync(conn, tx, ct, """
            INSERT INTO knowledge.assistant_messages (id, session_id, role, redacted_text, grounded, model_id, created_at)
            VALUES (@id, @s, 'assistant', @t, @g, @m, now() + interval '1 millisecond')
            """, ("id", answerId), ("s", sessionId), ("t", answer), ("g", grounded), ("m", modelId));

        var ids = new Dictionary<string, Guid>();
        foreach (var reference in references)
        {
            var id = Guid.NewGuid();
            await ExecAsync(conn, tx, ct, """
                INSERT INTO knowledge.source_references (id, message_id, label, document_version_id, passage_id, record_type, record_reference, retrieved_at)
                VALUES (@id, @m, @label, @v, @p, @type, @ref, @at)
                """, ("id", id), ("m", answerId), ("label", reference.Label), ("v", reference.VersionId), ("p", reference.PassageId),
                ("type", reference.RecordType), ("ref", reference.RecordReference), ("at", retrievedAt));
            ids[reference.Label] = id;
        }
        await tx.CommitAsync(ct);
        return (answerId, ids);
    }

    public async Task<StoredSource?> GetSourceAsync(Guid sourceReferenceId, Guid actorId, CancellationToken ct)
    {
        await using var conn = await Db.OpenConnectionAsync(ct);
        await using var cmd = Command(conn, null, """
            SELECT s.owner_id,
                   EXISTS (SELECT 1 FROM knowledge.document_roles dr JOIN erp.user_roles ur ON ur.role_id = dr.role_id
                           WHERE dr.document_version_id = v.id AND ur.user_id = @actor),
                   d.title, v.version, v.status, d.active_version_id IS NOT DISTINCT FROM v.id, p.location, p.content
            FROM knowledge.source_references sr
            JOIN knowledge.assistant_messages m ON m.id = sr.message_id
            JOIN knowledge.assistant_sessions s ON s.id = m.session_id
            JOIN knowledge.passages p ON p.id = sr.passage_id
            JOIN knowledge.document_versions v ON v.id = p.document_version_id
            JOIN knowledge.knowledge_documents d ON d.id = v.document_id
            WHERE sr.id = @id
            """, ("id", sourceReferenceId), ("actor", actorId));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new StoredSource(r.GetGuid(0), r.GetBoolean(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetBoolean(5), r.GetString(6), r.GetString(7));
    }

    // ------------------------------------------------------------------ helpers

    private static async Task<string> LockStatusAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid versionId, CancellationToken ct)
    {
        var status = await ScalarAsync(conn, tx, ct, "SELECT status FROM knowledge.document_versions WHERE id = @id FOR UPDATE", ("id", versionId)) as string;
        return status ?? throw new DomainException(404, "version_not_found", "The document version does not exist.");
    }

    internal static string VectorLiteral(float[] vector)
    {
        var sb = new StringBuilder(vector.Length * 11).Append('[');
        for (var i = 0; i < vector.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(vector[i].ToString("G9", CultureInfo.InvariantCulture));
        }
        return sb.Append(']').ToString();
    }

    private static NpgsqlCommand Command(NpgsqlConnection conn, NpgsqlTransaction? tx, string sql, params (string Name, object? Value)[] parameters)
    {
        var cmd = new NpgsqlCommand(sql, conn, tx);
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private static async Task ExecAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, CancellationToken ct, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = Command(conn, tx, sql, parameters);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<object?> ScalarAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, CancellationToken ct, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = Command(conn, tx, sql, parameters);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is DBNull ? null : result;
    }
}
