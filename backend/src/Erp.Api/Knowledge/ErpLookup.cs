using Npgsql;

namespace Erp.Api.Knowledge;

public sealed record CodeName(Guid Id, string Code, string Name);

/// <summary>
/// Read-only code/name lookups so the model can speak in product, warehouse and supplier codes instead of ids.
/// Only master-data labels are read here; every business figure comes from IErpTools, which
/// re-checks the actor's current permissions.
/// </summary>
public sealed class ErpLookup(KnowledgeDatabase database)
{
    public Task<CodeName?> ProductAsync(string code, CancellationToken ct) =>
        FindAsync("SELECT id, code, name FROM erp.products WHERE lower(code) = lower(@code) AND active", code, ct);

    public Task<CodeName?> WarehouseAsync(string code, CancellationToken ct) =>
        FindAsync("SELECT id, code, name FROM erp.warehouses WHERE lower(code) = lower(@code) AND active", code, ct);

    public Task<CodeName?> SupplierAsync(string code, CancellationToken ct) =>
        FindAsync("SELECT id, code, name FROM erp.business_partners WHERE lower(code) = lower(@code) AND active AND kind = 'Supplier'", code, ct);

    public async Task<string[]> CodesAsync(string table, CancellationToken ct)
    {
        var sql = table switch
        {
            "products" => "SELECT code FROM erp.products WHERE active ORDER BY code LIMIT 25",
            "warehouses" => "SELECT code FROM erp.warehouses WHERE active ORDER BY code LIMIT 25",
            "suppliers" => "SELECT code FROM erp.business_partners WHERE active AND kind = 'Supplier' ORDER BY code LIMIT 25",
            _ => throw new ArgumentOutOfRangeException(nameof(table)),
        };
        await using var conn = await database.Source.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand(sql, conn);
        var codes = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) codes.Add(r.GetString(0));
        return [.. codes];
    }

    /// <summary>Latest active single-level recipe of a product.</summary>
    public async Task<Guid?> ActiveRecipeAsync(Guid productId, CancellationToken ct)
    {
        await using var conn = await database.Source.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT id FROM erp.boms WHERE product_id = @p AND active ORDER BY created_at DESC LIMIT 1", conn);
        cmd.Parameters.AddWithValue("p", productId);
        return await cmd.ExecuteScalarAsync(ct) is Guid id ? id : null;
    }

    public async Task<Dictionary<Guid, CodeName>> NamesAsync(IEnumerable<Guid> productIds, IEnumerable<Guid> warehouseIds, CancellationToken ct)
    {
        await using var conn = await database.Source.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT id, code, name FROM erp.products WHERE id = ANY(@p)
            UNION ALL
            SELECT id, code, name FROM erp.warehouses WHERE id = ANY(@w)
            """, conn);
        cmd.Parameters.AddWithValue("p", productIds.Distinct().ToArray());
        cmd.Parameters.AddWithValue("w", warehouseIds.Distinct().ToArray());
        var result = new Dictionary<Guid, CodeName>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) result[r.GetGuid(0)] = new CodeName(r.GetGuid(0), r.GetString(1), r.GetString(2));
        return result;
    }

    private async Task<CodeName?> FindAsync(string sql, string code, CancellationToken ct)
    {
        await using var conn = await database.Source.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("code", code.Trim());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new CodeName(r.GetGuid(0), r.GetString(1), r.GetString(2)) : null;
    }
}
