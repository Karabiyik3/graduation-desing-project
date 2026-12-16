using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Identity;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Platform;

public sealed class CommandExecutor(ErpDbContext db, ActorAccess access, TimeProvider time, IHttpContextAccessor context)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<TOut> RunAsync<TIn, TOut>(string operation, Command<TIn> command, string[] permissions,
        Func<ActorDto, Task<TOut>> action, CancellationToken ct, string? resourceKey = null, Action<ActorDto>? authorize = null)
    {
        Rules.Require(command.RequestId != Guid.Empty && command.Data is not null, "invalid_command", "A requestId and data are required.");
        if (context.HttpContext is not null) context.HttpContext.Items["ErpRequestId"] = command.RequestId;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var actor = await access.RequireAsync(ct, permissions);
            db.ActorId = actor.Id;
            db.Changes.Clear();
            authorize?.Invoke(actor);
            var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { resourceKey, data = command.Data,
                ownEmployee = operation == "RequestOwnLeave" ? actor.EmployeeId : null }, Json)));
            // A transaction-scoped key also covers first insertion, before a command row exists.
            var lockKey = $"command:{actor.Id:D}:{operation}:{command.RequestId:D}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
            var previous = await db.Set<CommandRequest>().AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Operation == operation && x.RequestId == command.RequestId, ct);
            if (previous is not null)
            {
                Rules.Require(previous.PayloadHash == hash, "request_id_reused", "This requestId was already used with different input.", 409);
                var replay = JsonSerializer.Deserialize<TOut>(previous.ResultReference, Json)!;
                await transaction.CommitAsync(ct);
                return replay;
            }
            var result = await action(actor);
            foreach (var entry in db.ChangeTracker.Entries<Entity>().Where(x => x.State == EntityState.Added))
                entry.Entity.CreatedBy = actor.Id;
            db.Add(new CommandRequest { ActorId = actor.Id, Operation = operation, RequestId = command.RequestId, PayloadHash = hash,
                ResultReference = JsonSerializer.Serialize(result, Json), CreatedAt = time.GetUtcNow() });
            var first = db.Changes.FirstOrDefault();
            db.Add(new AuditEvent { ActorId = actor.Id, Operation = operation, TargetType = first?.Entity ?? "Command", TargetId = first?.Id, RequestId = command.RequestId,
                Outcome = "Succeeded", OccurredAt = time.GetUtcNow(), CreatedBy = actor.Id,
                RedactedMetadata = db.Changes.Count == 0 ? "{}" : JsonSerializer.Serialize(new { changes = db.Changes }, Json) });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch
        {
            try { await transaction.RollbackAsync(CancellationToken.None); } catch { /* A disconnected connection cannot roll back; preserve the original error. */ }
            db.ChangeTracker.Clear();
            db.Changes.Clear();
            throw;
        }
    }
}
