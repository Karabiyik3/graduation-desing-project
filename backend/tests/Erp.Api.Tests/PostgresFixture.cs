using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Npgsql;
using Xunit;
using Erp.Api.Identity;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Tests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("ERP_POSTGRES_TESTS") != "1" || !File.Exists(Path.Combine(DatabaseMaintenance.FindRoot(AppContext.BaseDirectory), ".local/database-admin.json")))
            Skip = "Run the PostgreSQL integration task in VS Code after local Supabase/database setup.";
    }
}

public sealed class PostgresFixture : IAsyncDisposable
{
    private const string Key = "synthetic-postgresql-test-key-not-a-provider-secret-64-characters";
    private const string Issuer = "http://127.0.0.1:59999/auth/v1";
    private readonly string database = "erp_test_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, Guid> subjects = [];
    private string adminConnection = "";
    private string runtimeConnection = "";
    private WebApplicationFactory<Program>? application;
    public ErpDbContext Admin { get; private set; } = null!;
    public Guid Raw { get; private set; }
    public Guid Finished { get; private set; }
    public Guid A { get; private set; }
    public Guid B { get; private set; }
    public Guid Cash { get; private set; }
    /// <summary>Captures e-mails instead of sending them; the background worker is off and tests drive the outbox.</summary>
    public FakeMailSender Mail { get; } = new();
    public IServiceProvider Services => application!.Services;

    private Dictionary<string, string?> extraConfig = [];
    private Action<IServiceCollection>? extraServices;

    public static async Task<PostgresFixture> CreateAsync(Dictionary<string, string?>? config = null, Action<IServiceCollection>? services = null)
    {
        var fixture = new PostgresFixture { extraConfig = config ?? [], extraServices = services };
        try { await fixture.InitializeAsync(); return fixture; }
        catch { await fixture.DisposeAsync(); throw; }
    }

    private async Task InitializeAsync()
    {
        var root = DatabaseMaintenance.FindRoot(AppContext.BaseDirectory);
        using var adminJson = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, ".local/database-admin.json")));
        adminConnection = adminJson.RootElement.GetProperty("MigrationConnection").GetString()!;
        using var runtimeJson = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "backend/src/Erp.Api/appsettings.Local.json")));
        runtimeConnection = runtimeJson.RootElement.GetProperty("Erp").GetProperty("RuntimeConnection").GetString()!;
        var parsed = new NpgsqlConnectionStringBuilder(adminConnection);
        Assert.Contains(parsed.Host, new[] { "127.0.0.1", "localhost", "::1" });
        Assert.Equal("postgres", parsed.Database);
        await using (var connection = new NpgsqlConnection(adminConnection))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("CREATE DATABASE " + database, connection);
            await command.ExecuteNonQueryAsync();
        }
        parsed.Database = database;
        Admin = new(new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(parsed.ConnectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", "erp")).Options);
        // Test-only identity table in a fresh isolated database. Production uses managed auth.users.
        await Admin.Database.ExecuteSqlRawAsync("CREATE SCHEMA auth; CREATE TABLE auth.users(id uuid PRIMARY KEY)");
        await Admin.Database.MigrateAsync();
        await DatabaseSecurity.ApplyRuntimeGrantsAsync(Admin, CancellationToken.None);
        await SeedCatalog.ApplyAsync(Admin, CancellationToken.None);
        var roles = await Admin.Set<Role>().ToDictionaryAsync(x => x.Name);
        foreach (var role in Capabilities.RolePermissions.Keys)
        {
            var id = Guid.NewGuid(); subjects.Add(role, id);
            await Admin.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO auth.users(id) VALUES ({id})");
            Admin.Add(new AppUser { Id = id, DisplayName = "Synthetic " + role, Active = true });
            Admin.Add(new UserRole { UserId = id, RoleId = roles[role].Id });
            if (role != "Employee") Admin.Add(new UserRole { UserId = id, RoleId = roles["Employee"].Id });
            Admin.Add(new Employee { UserId = id, Code = id.ToString("N"), Name = "Synthetic " + role, Active = true, DemoBaseSalary = 30000, LeaveAllowance = 20 });
        }
        await Admin.SaveChangesAsync();
        Raw = (await Admin.Set<Product>().SingleAsync(x => x.Code == "DEMO-RAW")).Id;
        Finished = (await Admin.Set<Product>().SingleAsync(x => x.Code == "DEMO-FINISHED")).Id;
        A = (await Admin.Set<Warehouse>().SingleAsync(x => x.Code == "DEMO-A")).Id;
        B = (await Admin.Set<Warehouse>().SingleAsync(x => x.Code == "DEMO-B")).Id;
        Cash = (await Admin.Set<Account>().SingleAsync(x => x.Code == "CASH")).Id;
        var runtime = new NpgsqlConnectionStringBuilder(runtimeConnection) { Database = database };
        runtimeConnection = runtime.ConnectionString;
        application = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment("Development")
            .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Erp:Enabled"] = "true", ["Erp:RuntimeConnection"] = runtimeConnection,
                ["Auth:Issuer"] = Issuer, ["Auth:Audience"] = "authenticated", ["Auth:SigningSecret"] = Key,
                ["Integrations:RunWorker"] = "false", ["Integrations:Smtp:Host"] = "", ["Integrations:ChatWebhookUrl"] = "",
                ["Integrations:Google:ClientId"] = "", ["Integrations:Google:RefreshToken"] = "",
            }).AddInMemoryCollection(extraConfig))
            .ConfigureServices(services =>
            {
                services.AddSingleton<Erp.Api.Modules.IMailSender>(Mail);
                extraServices?.Invoke(services);
            }));
    }

    public Guid Subject(string role) => subjects[role];
    public HttpClient Client(string role, string? aal = null)
    {
        var client = application!.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AuthenticationTests.Token(Key, Issuer, "authenticated", "authenticated", subjects[role].ToString(), false, aal));
        return client;
    }
    public async Task<TOut> SendAsync<TIn, TOut>(string role, string path, TIn data, Guid? requestId = null, HttpMethod? method = null)
    {
        using var client = Client(role);
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(new Command<TIn>(requestId ?? Guid.NewGuid(), data)) };
        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode} {body}");
        return JsonSerializer.Deserialize<TOut>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
    public async Task<HttpStatusCode> StatusAsync<T>(string role, string path, T data, Guid? requestId = null, HttpMethod? method = null)
    {
        using var client = Client(role); using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(new Command<T>(requestId ?? Guid.NewGuid(), data)) };
        using var response = await client.SendAsync(request); return response.StatusCode;
    }
    public async Task<NpgsqlConnection> RuntimeAsync() { var connection = new NpgsqlConnection(runtimeConnection); await connection.OpenAsync(); return connection; }
    public AsyncServiceScope Scope(string role)
    {
        var scope = application!.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        { User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new("sub", subjects[role].ToString()), new("role", "authenticated")], "SyntheticFixture")) };
        return scope;
    }
    public Task<MovementResult> OpenStockAsync(Guid productId, decimal quantity, decimal cost) => SendAsync<MovementInput, MovementResult>("Warehouse Officer", "/api/v1/stock-movements", new("In", A, null, [new(productId, quantity, cost)], "Synthetic test opening"));
    public Task<StockBalance> BalanceAsync(Guid productId, Guid? warehouseId = null) => Admin.Set<StockBalance>().AsNoTracking().SingleAsync(x => x.ProductId == productId && x.WarehouseId == (warehouseId ?? A));
    public async Task AssertIntegrityAsync() => Assert.Equal(0, await DatabaseMaintenance.IntegrityAsync(Admin, CancellationToken.None));

    public async ValueTask DisposeAsync()
    {
        if (application is not null) await application.DisposeAsync();
        if (Admin is not null) await Admin.DisposeAsync();
        if (string.IsNullOrEmpty(adminConnection)) return;
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(adminConnection); await connection.OpenAsync();
        // Only this fixture's generated disposable database can be removed; never the ERP database.
        if (!database.StartsWith("erp_test_", StringComparison.Ordinal) || database.Length != 41) throw new InvalidOperationException();
        await using var command = new NpgsqlCommand("DROP DATABASE IF EXISTS " + database + " WITH (FORCE)", connection); await command.ExecuteNonQueryAsync();
    }
}

public sealed class FakeMailSender : Erp.Api.Modules.IMailSender
{
    public List<(string To, string Subject, string Text, string? Attachment)> Sent { get; } = [];
    public bool Enabled => true;
    public Task SendAsync(string to, string subject, string text, string html, (string Name, string Content)? attachment, CancellationToken ct)
    {
        lock (Sent) Sent.Add((to, subject, text, attachment?.Content));
        return Task.CompletedTask;
    }
}
