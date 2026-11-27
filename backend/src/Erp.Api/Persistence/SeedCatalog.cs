using Microsoft.EntityFrameworkCore;
using Erp.Api.Identity;

namespace Erp.Api.Persistence;

public static class SeedCatalog
{
    public static async Task ApplyAsync(ErpDbContext db, CancellationToken ct)
    {
        foreach (var name in Capabilities.RolePermissions.Keys)
            if (!await db.Set<Role>().AnyAsync(x => x.Name == name, ct)) db.Add(new Role { Name = name });
        foreach (var code in Capabilities.RolePermissions.Values.SelectMany(x => x).Distinct())
            if (!await db.Set<Permission>().AnyAsync(x => x.Code == code, ct)) db.Add(new Permission { Code = code });
        await db.SaveChangesAsync(ct);
        var roles = await db.Set<Role>().ToDictionaryAsync(x => x.Name, ct);
        var permissions = await db.Set<Permission>().ToDictionaryAsync(x => x.Code, ct);
        foreach (var pair in Capabilities.RolePermissions)
            foreach (var code in pair.Value)
            {
                var roleId = roles[pair.Key].Id; var permissionId = permissions[code].Id;
                if (!await db.Set<RolePermission>().AnyAsync(x => x.RoleId == roleId && x.PermissionId == permissionId, ct))
                    db.Add(new RolePermission { RoleId = roleId, PermissionId = permissionId });
            }
        var accounts = new (string Code, string Name, string Kind)[]
        {
            ("INVENTORY", "Demo inventory", "Asset"), ("AR", "Demo receivables", "Asset"), ("AP", "Demo payables", "Liability"),
            ("RECEIPT_ACCRUAL", "Demo goods received accrual", "Liability"), ("REVENUE", "Demo sales revenue", "Income"),
            ("COGS", "Demo cost of sales", "Expense"), ("INPUT_TAX", "Illustrative input tax", "Asset"), ("OUTPUT_TAX", "Illustrative output tax", "Liability"),
            ("CASH", "Demo cash; no external transfers", "Cash"), ("BANK", "Demo bank; no external transfers", "Cash"), ("OPENING_CLEARING", "Demo opening stock clearing", "Equity"),
            ("LABOR_CLEARING", "Demo labor clearing", "Clearing"), ("OVERHEAD_CLEARING", "Demo overhead clearing", "Clearing")
        };
        foreach (var account in accounts)
            if (!await db.Set<Account>().AnyAsync(x => x.Code == account.Code, ct)) db.Add(new Account { Code = account.Code, Name = account.Name, Kind = account.Kind, Active = true });
        if (!await db.Set<Product>().AnyAsync(x => x.Code == "DEMO-RAW", ct)) db.Add(new Product { Code = "DEMO-RAW", Name = "Synthetic raw material", Unit = "unit", ReorderLevel = 10, Active = true });
        if (!await db.Set<Product>().AnyAsync(x => x.Code == "DEMO-FINISHED", ct)) db.Add(new Product { Code = "DEMO-FINISHED", Name = "Synthetic finished item", Unit = "unit", ReorderLevel = 5, Active = true });
        foreach (var code in new[] { "DEMO-A", "DEMO-B" })
            if (!await db.Set<Warehouse>().AnyAsync(x => x.Code == code, ct)) db.Add(new Warehouse { Code = code, Name = "Synthetic warehouse " + code, Active = true });
        await db.SaveChangesAsync(ct);
    }
}
