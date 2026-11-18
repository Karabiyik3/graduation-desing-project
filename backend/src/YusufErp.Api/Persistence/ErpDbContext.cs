using Microsoft.EntityFrameworkCore;
using YusufErp.Api.Domain;

namespace YusufErp.Api.Persistence;

public sealed class ErpDbContext(DbContextOptions<ErpDbContext> options) : DbContext(options)
{
    public Guid? ActorId { get; set; }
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
            if (entry.State == EntityState.Modified && entry.Metadata.FindProperty("Version") is not null)
            {
                var version = entry.Property("Version");
                version.CurrentValue = (long)version.OriginalValue! + 1;
            }
        }
        return base.SaveChangesAsync(cancellationToken);
    }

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
