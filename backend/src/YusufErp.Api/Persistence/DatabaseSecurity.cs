using Microsoft.EntityFrameworkCore;

namespace YusufErp.Api.Persistence;

public static class DatabaseSecurity
{
    public const string LedgerProtection = """
        ALTER TABLE erp.app_users ADD CONSTRAINT fk_app_users_managed_auth FOREIGN KEY (id) REFERENCES auth.users(id) ON DELETE RESTRICT;
        REVOKE ALL ON SCHEMA erp FROM PUBLIC, anon, authenticated;
        REVOKE ALL ON ALL TABLES IN SCHEMA erp FROM PUBLIC, anon, authenticated;
        CREATE FUNCTION erp.reject_posted_change() RETURNS trigger
        LANGUAGE plpgsql SET search_path = pg_catalog AS $$
        BEGIN
            RAISE EXCEPTION 'Posted records are immutable' USING ERRCODE = '23514';
        END;
        $$;
        """;

    public static async Task ApplyRuntimeGrantsAsync(ErpDbContext admin, CancellationToken ct)
    {
        await admin.Database.ExecuteSqlRawAsync("""
            REVOKE ALL ON SCHEMA erp FROM PUBLIC, anon, authenticated;
            REVOKE ALL ON ALL TABLES IN SCHEMA erp FROM PUBLIC, anon, authenticated;
            GRANT USAGE ON SCHEMA erp TO erp_runtime;
            GRANT SELECT ON ALL TABLES IN SCHEMA erp TO erp_runtime;
            """, ct);
        foreach (var entity in admin.Model.GetEntityTypes())
        {
            var table = entity.GetTableName()!;
            if (entity.ClrType == typeof(Role) || entity.ClrType == typeof(Permission) || entity.ClrType == typeof(RolePermission)) continue;
            var permissions = ErpModel.Immutable.Contains(entity.ClrType) ? "INSERT" : entity.ClrType == typeof(UserRole) || entity.ClrType == typeof(OrderLine) ? "INSERT, UPDATE, DELETE" : "INSERT, UPDATE";
            var sql = $"GRANT {permissions} ON TABLE erp.\"{table}\" TO erp_runtime";
            // Identifiers and privileges are exclusively compiled model/allowlist values.
            await admin.Database.ExecuteSqlRawAsync(sql, ct);
        }
    }
}
