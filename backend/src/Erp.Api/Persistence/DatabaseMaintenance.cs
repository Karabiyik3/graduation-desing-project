using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Erp.Api.Configuration;
using Erp.Api.Domain;
using Erp.Api.Identity;

namespace Erp.Api.Persistence;

public static class DatabaseMaintenance
{
    private static readonly HashSet<string> Modes = ["--migrate", "--seed-demo", "--integrity", "--smoke-auth"];
    public static string[] ConfigurationArgs(string[] args)
    {
        var filtered = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (Modes.Contains(args[i])) continue;
            if (args[i] == "--restore-target") { i++; continue; }
            filtered.Add(args[i]);
        }
        return filtered.ToArray();
    }
    public static async Task<bool> TryRunAsync(WebApplication app, string[] args)
    {
        var mode = args.FirstOrDefault(x => x is "--migrate" or "--seed-demo" or "--integrity" or "--smoke-auth");
        if (mode is null) return false;
        var stage = "configuration";
        var rootPath = FindRoot(app.Environment.ContentRootPath);
        try
        {
            Rules.Require(app.Environment.IsDevelopment(), "local_only", "Maintenance is available only in the local development profile.");
            var root = FindRoot(app.Environment.ContentRootPath);
            using var adminFile = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, ".local/database-admin.json")));
            var adminConnection = adminFile.RootElement.GetProperty("MigrationConnection").GetString()!;
            var parsed = new NpgsqlConnectionStringBuilder(adminConnection);
            Rules.Require(parsed.Host is "127.0.0.1" or "localhost" or "::1" && parsed.Database == "postgres", "local_only", "Maintenance requires the configured local Supabase database.");
            if (args.Contains("--restore-target"))
            {
                var position = Array.IndexOf(args, "--restore-target");
                Rules.Require(mode == "--integrity" && position + 1 < args.Length && System.Text.RegularExpressions.Regex.IsMatch(args[position + 1], "^erp_restore_[0-9]{14}_[0-9]+$"),
                    "invalid_restore_target", "Only a newly created local restore-check database can be inspected.");
                parsed.Database = args[position + 1]; adminConnection = parsed.ConnectionString;
            }
            await using var admin = new ErpDbContext(new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(adminConnection, x => x.MigrationsHistoryTable("__EFMigrationsHistory", "erp")).Options);
            if (mode == "--migrate")
            {
                var runtime = new NpgsqlConnectionStringBuilder(app.Services.GetRequiredService<IOptions<ErpOptions>>().Value.RuntimeConnection);
                await using (var connection = new NpgsqlConnection(adminConnection))
                {
                    stage = "database_connection";
                    await connection.OpenAsync();
                    stage = "runtime_role";
                    await using var create = new NpgsqlCommand("DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'erp_runtime') THEN CREATE ROLE erp_runtime LOGIN NOCREATEDB NOCREATEROLE NOINHERIT; END IF; END $$", connection);
                    await create.ExecuteNonQueryAsync();
                    // Supabase's postgres role cannot explicitly alter superuser/BYPASSRLS attributes.
                    // New roles default to false; verify those flags instead of requiring a superuser operation.
                    await using var verify = new NpgsqlCommand("SELECT COUNT(*) FROM pg_roles WHERE rolname='erp_runtime' AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreatedb AND NOT rolcreaterole AND NOT rolinherit", connection);
                    Rules.Require((long)(await verify.ExecuteScalarAsync())! == 1, "runtime_role_not_restricted", "The existing runtime role has unexpected privileges.");
                    var password = runtime.Password ?? throw new InvalidOperationException();
                    // Secret is read only from the private local settings, escaped as a PostgreSQL literal and never logged.
                    await using var configure = new NpgsqlCommand("ALTER ROLE erp_runtime WITH LOGIN NOCREATEDB NOCREATEROLE NOINHERIT PASSWORD '" + password.Replace("'", "''", StringComparison.Ordinal) + "'", connection);
                    await configure.ExecuteNonQueryAsync();
                }
                stage = "migration";
                await admin.Database.MigrateAsync();
                stage = "runtime_grants";
                await DatabaseSecurity.ApplyRuntimeGrantsAsync(admin, CancellationToken.None);
                Console.WriteLine("ERP migration uygulandi; runtime hesabi ve erisim sinirlari hazirlandi.");
            }
            else if (mode == "--seed-demo")
            {
                stage = "seed_catalog";
                await SeedCatalog.ApplyAsync(admin, CancellationToken.None);
                stage = "seed_auth";
                await SeedDemoUsersAsync(app, admin, root);
                Console.WriteLine("Sentetik demo kayitlari hazirlandi. Giris bilgileri yalnizca Git disindaki .local/demo-accounts.json dosyasindadir.");
            }
            else if (mode == "--smoke-auth")
            {
                stage = "auth_smoke";
                await SmokeAuthAsync(app, root);
                Console.WriteLine("Yerel Supabase girisi, dokuz rol ve hassas veri erisim siniri gercek API uzerinden dogrulandi.");
            }
            else
            {
                stage = "integrity";
                var issues = await IntegrityAsync(admin, CancellationToken.None);
                Rules.Require(issues == 0, "integrity_failed", "ERP ledger integrity checks found inconsistencies.");
                Console.WriteLine("Stok, muhasebe, odeme ve enerji tutarlilik kontrolleri basarili.");
            }
            await File.WriteAllTextAsync(Path.Combine(rootPath, ".local/maintenance-state.txt"), mode + ": ready\n");
        }
        catch (Exception exception)
        {
            var sqlException = exception as PostgresException ?? exception.InnerException as PostgresException;
            var safeCode = exception is DomainException domain ? domain.Code : sqlException?.SqlState ?? exception.GetType().Name;
            await File.WriteAllTextAsync(Path.Combine(rootPath, ".local/maintenance-state.txt"), mode + ": " + stage + ": " + safeCode + "\n");
            Console.Error.WriteLine($"Yerel veritabani gorevi tamamlanamadi ({safeCode}). Docker/Supabase, yerel ayarlar ve migration durumunu kontrol et. Gizli hata ayrintilari yazdirilmadi.");
            Environment.ExitCode = 1;
        }
        return true;
    }

    public static string FindRoot(string start)
    {
        var directory = new DirectoryInfo(start);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Erp.code-workspace"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Workspace not found.");
    }

    public static async Task<long> IntegrityAsync(ErpDbContext db, CancellationToken ct) => await db.Database.SqlQueryRaw<long>("""
        SELECT (
            (SELECT COUNT(*) FROM (
                SELECT COALESCE(b.product_id,l.product_id) FROM erp.stock_balances b
                FULL JOIN (SELECT product_id,warehouse_id,SUM(signed_quantity) q,SUM(signed_value) v FROM erp.stock_lines GROUP BY product_id,warehouse_id) l
                ON b.product_id=l.product_id AND b.warehouse_id=l.warehouse_id
                WHERE COALESCE(b.quantity,0)<>COALESCE(l.q,0) OR COALESCE(b.inventory_value,0)<>COALESCE(l.v,0)
            ) inconsistent_stock) +
            (SELECT COUNT(*) FROM (SELECT journal_id FROM erp.journal_lines GROUP BY journal_id HAVING SUM(debit)<>SUM(credit)) bad_journals) +
            (SELECT COUNT(*) FROM (SELECT m.id FROM erp.stock_movements m JOIN erp.stock_lines l ON l.movement_id=m.id
                WHERE m.kind='Transfer' GROUP BY m.id HAVING SUM(signed_quantity)<>0 OR SUM(signed_value)<>0) bad_transfers) +
            (SELECT COUNT(*) FROM erp.invoices i WHERE (SELECT COALESCE(SUM(a.amount),0) FROM erp.allocations a WHERE a.invoice_id=i.id)
                + (SELECT COALESCE(SUM(c.total),0) FROM erp.credit_notes c WHERE c.invoice_id=i.id)>i.total) +
            (SELECT COUNT(*) FROM erp.payments p WHERE (SELECT COALESCE(SUM(a.amount),0) FROM erp.allocations a WHERE a.payment_id=p.id)>p.amount) +
            (SELECT COUNT(*) FROM erp.energy_observations o WHERE (SELECT COALESCE(SUM(a.quantity),0) FROM erp.energy_allocations a WHERE a.observation_id=o.id)>COALESCE(o.quantity,0)) +
            (SELECT COUNT(*) FROM (SELECT leg_id FROM erp.transport_shares GROUP BY leg_id HAVING SUM(share)>1) bad_shares)
        )::bigint AS "Value"
        """).SingleAsync(ct);

    private sealed record DemoAccount(string Email, string Password, Guid AuthSubject, string Role);

    private static async Task SmokeAuthAsync(WebApplication app, string root)
    {
        var accounts = JsonSerializer.Deserialize<List<DemoAccount>>(await File.ReadAllTextAsync(Path.Combine(root, ".local/demo-accounts.json")))!;
        using var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient("SupabaseAuth");
        client.Timeout = TimeSpan.FromSeconds(30);
        var api = new Uri("http://127.0.0.1:5080");
        foreach (var account in accounts)
        {
            await File.WriteAllTextAsync(Path.Combine(root, ".local/auth-smoke-state.txt"), "sign_in:" + account.Role + "\n");
            using var signIn = await client.PostAsJsonAsync(new Uri(api, "/api/development/token"), new Erp.Contracts.Erp.LoginInput(account.Email, account.Password));
            Rules.Require(signIn.IsSuccessStatusCode, "smoke_sign_in_failed", "Local Supabase sign-in did not succeed.");
            var token = (await signIn.Content.ReadFromJsonAsync<Erp.Contracts.Erp.TokenResult>())!;
            await File.WriteAllTextAsync(Path.Combine(root, ".local/auth-smoke-state.txt"), "actor:" + account.Role + "\n");
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(api, "/api/v1/me"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
            using var me = await client.SendAsync(request);
            Rules.Require(me.IsSuccessStatusCode, "smoke_actor_failed", "The real API rejected the managed identity.");
            var actor = (await me.Content.ReadFromJsonAsync<Erp.Contracts.Erp.ActorDto>())!;
            Rules.Require(actor.Id == account.AuthSubject && actor.Roles.Contains(account.Role), "smoke_role_mismatch", "The managed identity did not resolve to its expected ERP role.");
            if (account.Role == "Manager")
            {
                using var denied = new HttpRequestMessage(HttpMethod.Get, new Uri(api, "/api/v1/employees"));
                denied.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
                using var response = await client.SendAsync(denied);
                Rules.Require(response.StatusCode == System.Net.HttpStatusCode.Forbidden, "smoke_sensitive_access", "Manager summary must not grant HR detail access.");
            }
        }
        await File.WriteAllTextAsync(Path.Combine(root, ".local/auth-smoke-state.txt"), "ready:9_roles\n");
    }

    private static async Task SeedDemoUsersAsync(WebApplication app, ErpDbContext db, string root)
    {
        var options = app.Services.GetRequiredService<IOptions<AuthOptions>>().Value;
        Rules.Require(AuthOptions.IsLoopback(new Uri(options.Issuer)) && !string.IsNullOrEmpty(options.AdminKey), "local_only", "Synthetic account seeding requires local Auth administration.");
        var file = Path.Combine(root, ".local/demo-accounts.json");
        var accounts = File.Exists(file) ? JsonSerializer.Deserialize<List<DemoAccount>>(await File.ReadAllTextAsync(file))! : [];
        var roles = await db.Set<Role>().ToDictionaryAsync(x => x.Name);
        using var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient("SupabaseAuth");
        client.DefaultRequestHeaders.Add("apikey", options.AdminKey);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.AdminKey);
        foreach (var pair in Capabilities.RolePermissions.Select((entry, index) => (entry.Key, Index: index)))
        {
            var account = accounts.SingleOrDefault(x => x.Role == pair.Key);
            if (account is null)
            {
                var email = "demo-" + pair.Index + "@erp.invalid";
                var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
                using var response = await client.PostAsJsonAsync(options.Issuer.TrimEnd('/') + "/admin/users", new { email, password, email_confirm = true });
                Rules.Require(response.IsSuccessStatusCode, "demo_account_creation_failed", "Demo Auth provisioning failed. Existing unmapped identities need reconciliation.", 503);
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                account = new(email, password, document.RootElement.GetProperty("id").GetGuid(), pair.Key);
                accounts.Add(account);
                await File.WriteAllTextAsync(file, JsonSerializer.Serialize(accounts, new JsonSerializerOptions { WriteIndented = true }));
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            if (!await db.Set<AppUser>().AnyAsync(x => x.Id == account.AuthSubject))
            {
                db.Add(new AppUser { Id = account.AuthSubject, DisplayName = "Synthetic " + pair.Key, Active = true });
                db.Add(new UserRole { UserId = account.AuthSubject, RoleId = roles[pair.Key].Id });
                if (pair.Key != "Employee") db.Add(new UserRole { UserId = account.AuthSubject, RoleId = roles["Employee"].Id });
                db.Add(new Employee { Code = "DEMO-EMP-" + pair.Index, UserId = account.AuthSubject, Name = "Synthetic " + pair.Key,
                    DemoBaseSalary = 30000, LeaveAllowance = 20, Active = true });
                await db.SaveChangesAsync();
            }
        }
    }
}
