using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;

namespace Erp.Api.Persistence;

public sealed class ErpDbContext(DbContextOptions<ErpDbContext> options) : DbContext(options)
{
    public Guid? ActorId { get; set; }

    /// <summary>Field changes saved during the current command, for the audit record. Personal and secret fields are left out.</summary>
    public List<AuditChange> Changes { get; } = [];
    private static readonly string[] Hidden = ["Salary", "Contact", "Email", "Hash", "Token", "Secret", "Password", "Text", "Deduction", "Metadata", "Snapshot", "Details", "Version", "CreatedBy", "CreatedAt"];
    protected override void OnModelCreating(ModelBuilder modelBuilder) => ErpModel.Configure(modelBuilder);

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries().ToArray())
        {
            if (entry.State == EntityState.Added && entry.Entity is Entity added && ActorId is not null)
                added.CreatedBy = ActorId;
            if (entry.State is EntityState.Modified or EntityState.Deleted && ErpModel.Immutable.Contains(entry.Entity.GetType()))
                throw new DomainException(409, "immutable_record", "Posted records cannot be edited or deleted. Use a linked correction.");
            if (entry.State == EntityState.Deleted && entry.Entity is Entity and not OrderLine)
                throw new DomainException(409, "deletion_not_allowed", "Business records must be deactivated or corrected.");
            if (entry.State == EntityState.Modified && entry.Entity is Entity changed && Changes.Count < 50)
            {
                var fields = entry.Properties
                    .Where(p => p.IsModified && !Hidden.Any(h => p.Metadata.Name.Contains(h, StringComparison.Ordinal)) && !Equals(p.OriginalValue, p.CurrentValue))
                    .ToDictionary(p => p.Metadata.Name, p => new[] { Show(p.OriginalValue), Show(p.CurrentValue) });
                if (fields.Count > 0) Changes.Add(new(entry.Metadata.ClrType.Name, changed.Id, fields));
            }
            if (entry.State == EntityState.Modified && entry.Metadata.FindProperty("Version") is not null)
            {
                var version = entry.Property("Version");
                version.CurrentValue = (long)version.OriginalValue! + 1;
            }
        }
        return base.SaveChangesAsync(cancellationToken);
    }

    private static string? Show(object? value) => value switch
    {
        null => null,
        DateTimeOffset d => d.ToString("O"),
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() is { Length: > 100 } text ? text[..100] + "…" : value.ToString(),
    };

    public async Task LockAsync<T>(IEnumerable<Guid> ids, CancellationToken ct) where T : Entity
    {
        var table = Model.FindEntityType(typeof(T))!.GetTableName();
        var ordered = ids.Distinct().Order().ToArray();
        if (ErpModel.Immutable.Contains(typeof(T)))
        {
            // Immutable ledgers intentionally have no UPDATE grant, which PostgreSQL FOR UPDATE requires.
            foreach (var id in ordered)
            {
                var key = $"immutable:{table}:{id:D}";
                await Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
            }
            await Set<T>().Where(x => ordered.Contains(x.Id)).LoadAsync(ct);
            return;
        }
        // Table names come exclusively from the compiled EF model; values stay parameterized.
        #pragma warning disable EF1002 // Identifier is read from the compiled model, never request data.
        await Set<T>().FromSqlRaw($"SELECT * FROM erp.\"{table}\" WHERE id = ANY (@ids) ORDER BY id FOR UPDATE",
            new Npgsql.NpgsqlParameter("ids", ordered)).LoadAsync(ct);
        #pragma warning restore EF1002
    }
}

public sealed record AuditChange(string Entity, Guid Id, Dictionary<string, string?[]> Fields);
