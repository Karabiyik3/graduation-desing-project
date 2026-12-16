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
    private static readonly HashSet<string> Modes = ["--migrate", "--seed-demo", "--integrity", "--smoke-auth", "--setup-shared", "--smoke-shared", "--anonymize-cvs"];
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
        var mode = args.FirstOrDefault(Modes.Contains);
        if (mode is null) return false;
        var shared = mode is "--setup-shared" or "--smoke-shared";
        var stage = "configuration";
        var rootPath = FindRoot(app.Environment.ContentRootPath);
        var statusFile = Path.Combine(rootPath, shared ? ".local/shared-maintenance-state.txt" : ".local/maintenance-state.txt");
        try
        {
            Rules.Require(app.Environment.IsDevelopment(), "local_only", "Maintenance is available only in the local development profile.");
            var root = rootPath;
            if (shared)
            {
                var auth = app.Services.GetRequiredService<IOptions<AuthOptions>>().Value;
                var project = ConnectionRules.HostedProject(new Uri(auth.Issuer));
                Rules.Require(project is not null, "shared_supabase_required", "Shared setup requires an explicit hosted Supabase project.");
                stage = mode == "--setup-shared" ? "shared_setup" : "auth_smoke";
                if (mode == "--setup-shared")
                    await SetupSharedAsync(app, root, project!);
                else
                    await SmokeAuthAsync(app, root, shared: true);
                await File.WriteAllTextAsync(statusFile, mode + ": ready\n");
                Console.WriteLine(mode == "--setup-shared" ? "Ortak ERP şeması ve test hesapları hazırlandı." : "Dokuz ortak test hesabı ERP API üzerinden doğrulandı.");
                return true;
            }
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
                    await ConfigureRuntimeAsync(connection, runtime.Password!);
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
                await SeedDemoUsersAsync(app, admin, root, shared: false);
                Console.WriteLine("Sentetik demo kayitlari hazirlandi. Giris bilgileri yalnizca Git disindaki .local/demo-accounts.json dosyasindadir.");
            }
            else if (mode == "--anonymize-cvs")
            {
                // B20c retention job; needs the migration account because the runtime account cannot change CV files.
                stage = "cv_retention";
                var days = app.Configuration.GetValue(Modules.CvRetention.ConfigKey, Modules.CvRetention.DefaultDays);
                var count = await Modules.CvRetention.AnonymizeAsync(admin, days, DateTimeOffset.UtcNow, CancellationToken.None);
                Console.WriteLine($"CV saklama suresi ({days} gun) uygulandi: {count} basvuru anonimlestirildi.");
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
            await File.WriteAllTextAsync(statusFile, mode + ": ready\n");
        }
        catch (Exception exception)
        {
            var sqlException = exception as PostgresException ?? exception.InnerException as PostgresException;
            var safeCode = exception is DomainException domain ? domain.Code : sqlException?.SqlState ?? exception.GetType().Name;
            await File.WriteAllTextAsync(statusFile, mode + ": " + stage + ": " + safeCode + "\n");
            Console.Error.WriteLine($"Veritabanı görevi {stage} aşamasında tamamlanamadı ({safeCode}).");
            Environment.ExitCode = 1;
        }
        return true;
    }

    private static async Task ConfigureRuntimeAsync(NpgsqlConnection connection, string password)
    {
        await using var create = new NpgsqlCommand("""
            DO $$ BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'erp_runtime') THEN
                    CREATE ROLE erp_runtime LOGIN NOCREATEDB NOCREATEROLE NOINHERIT;
                END IF;
            END $$
            """, connection);
        await create.ExecuteNonQueryAsync();
        await using var verify = new NpgsqlCommand("""
            SELECT COUNT(*) FROM pg_roles
            WHERE rolname = 'erp_runtime' AND NOT rolsuper AND NOT rolbypassrls
              AND NOT rolcreatedb AND NOT rolcreaterole AND NOT rolinherit AND NOT rolreplication
              AND NOT EXISTS (SELECT 1 FROM pg_auth_members WHERE member = pg_roles.oid)
            """, connection);
        Rules.Require((long)(await verify.ExecuteScalarAsync())! == 1, "runtime_role_not_restricted", "The existing runtime role has unexpected privileges.");

        // PostgreSQL accepts a SCRAM verifier, allowing setup to keep the password out of SQL statements.
        const int iterations = 4096;
        var salt = RandomNumberGenerator.GetBytes(16);
        var salted = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);
        var clientKey = HMACSHA256.HashData(salted, "Client Key"u8);
        var serverKey = HMACSHA256.HashData(salted, "Server Key"u8);
        var verifier = $"SCRAM-SHA-256${iterations}:{Convert.ToBase64String(salt)}${Convert.ToBase64String(SHA256.HashData(clientKey))}:{Convert.ToBase64String(serverKey)}";
        await using var configure = new NpgsqlCommand($"ALTER ROLE erp_runtime LOGIN PASSWORD '{verifier}'", connection);
        await configure.ExecuteNonQueryAsync();
    }

    private static async Task SetupSharedAsync(WebApplication app, string root, string project)
    {
        var erp = app.Services.GetRequiredService<IOptions<ErpOptions>>().Value;
        var auth = app.Services.GetRequiredService<IOptions<AuthOptions>>().Value;
        var maintenance = new NpgsqlConnectionStringBuilder(erp.MigrationConnection);
        var runtime = new NpgsqlConnectionStringBuilder(erp.RuntimeConnection);
        Rules.Require(ConnectionRules.IsSessionPooler(maintenance) && maintenance.Host == runtime.Host &&
            maintenance.Username == $"postgres.{project}" && runtime.Username == $"erp_runtime.{project}" &&
            maintenance.Database == "postgres" && runtime.Database == maintenance.Database &&
            maintenance.SslMode == SslMode.VerifyFull && auth.AdminKey.StartsWith("sb_secret_", StringComparison.Ordinal),
            "invalid_shared_setup", "Shared setup requires the project's verified session pooler and server secret.");

        using var authCheck = new HttpRequestMessage(HttpMethod.Get, auth.Issuer.TrimEnd('/') + "/admin/users?per_page=1");
        authCheck.Headers.Add("apikey", auth.AdminKey);
        using var authClient = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient("SupabaseAuth");
        using var authResponse = await authClient.SendAsync(authCheck);
        Rules.Require(authResponse.IsSuccessStatusCode, "shared_auth_key_invalid", "The shared Supabase secret does not have Auth administration access.");

        await using var connection = new NpgsqlConnection(maintenance.ConnectionString);
        await connection.OpenAsync();
        await using var setupLock = new NpgsqlCommand("SELECT pg_try_advisory_lock(159776862, 1)", connection);
        Rules.Require(await setupLock.ExecuteScalarAsync() is true, "shared_setup_in_progress", "Shared setup is already running.");
        try
        {
            await ConfigureRuntimeAsync(connection, runtime.Password!);
            await using var db = new ErpDbContext(new DbContextOptionsBuilder<ErpDbContext>()
                .UseNpgsql(maintenance.ConnectionString, settings => settings.MigrationsHistoryTable("__EFMigrationsHistory", "erp")).Options);
            await db.Database.MigrateAsync();
            await DatabaseSecurity.ApplyRuntimeGrantsAsync(db, CancellationToken.None);
            await SeedCatalog.ApplyAsync(db, CancellationToken.None);
            await SeedDemoUsersAsync(app, db, root, shared: true);
        }
        finally
        {
            await using var release = new NpgsqlCommand("SELECT pg_advisory_unlock(159776862, 1)", connection);
            await release.ExecuteNonQueryAsync();
        }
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

    private static async Task SmokeAuthAsync(WebApplication app, string root, bool shared = false)
    {
        var accounts = JsonSerializer.Deserialize<List<DemoAccount>>(await File.ReadAllTextAsync(Path.Combine(root, shared ? ".local/shared-demo-accounts.json" : ".local/demo-accounts.json")))!;
        using var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient("SupabaseAuth");
        client.Timeout = TimeSpan.FromSeconds(30);
        var api = new Uri(shared ? "http://127.0.0.1:5081" : "http://127.0.0.1:5080");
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
        if (!shared) await File.WriteAllTextAsync(Path.Combine(root, ".local/auth-smoke-state.txt"), "ready:9_roles\n");
    }

    private static async Task SeedDemoUsersAsync(WebApplication app, ErpDbContext db, string root, bool shared)
    {
        var options = app.Services.GetRequiredService<IOptions<AuthOptions>>().Value;
        Rules.Require((shared || AuthOptions.IsLoopback(new Uri(options.Issuer))) && !string.IsNullOrEmpty(options.AdminKey), "local_only", "Synthetic account seeding requires local Auth administration.");
        var file = Path.Combine(root, shared ? ".local/shared-demo-accounts.json" : ".local/demo-accounts.json");
        var accounts = File.Exists(file) ? JsonSerializer.Deserialize<List<DemoAccount>>(await File.ReadAllTextAsync(file))! : [];
        var roles = await db.Set<Role>().ToDictionaryAsync(x => x.Name);
        using var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient("SupabaseAuth");
        client.DefaultRequestHeaders.Add("apikey", options.AdminKey);
        if (!options.AdminKey.StartsWith("sb_secret_", StringComparison.Ordinal))
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.AdminKey);
        foreach (var pair in Capabilities.RolePermissions.Select((entry, index) => (entry.Key, Index: index)))
        {
            var account = accounts.SingleOrDefault(x => x.Role == pair.Key);
            if (account is null)
            {
                var email = shared
                    ? $"erp-test-{pair.Index}-{Guid.NewGuid():N}@erp.invalid"
                    : "demo-" + pair.Index + "@erp.invalid";
                var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
                using var response = await client.PostAsJsonAsync(options.Issuer.TrimEnd('/') + "/admin/users", new { email, password, email_confirm = true });
                Rules.Require(response.IsSuccessStatusCode, "demo_account_creation_failed", "Demo Auth provisioning failed. Existing unmapped identities need reconciliation.", 503);
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                account = new(email, password, document.RootElement.GetProperty("id").GetGuid(), pair.Key);
                accounts.Add(account);
                var temp = file + ".tmp";
                var fileOptions = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None };
                if (!OperatingSystem.IsWindows()) fileOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                await using (var stream = new FileStream(temp, fileOptions))
                    await JsonSerializer.SerializeAsync(stream, accounts, new JsonSerializerOptions { WriteIndented = true });
                File.Move(temp, file, overwrite: true);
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
