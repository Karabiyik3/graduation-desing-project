using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YusufErp.Api.Configuration;
using YusufErp.Api.Persistence;

namespace YusufErp.Api.Platform;

public sealed class ErpReadiness(ErpDbContext db, IOptions<ErpOptions> options, IOptions<AuthOptions> auth, IHttpClientFactory clients)
{
    public async Task<IResult> CheckAsync(CancellationToken ct)
    {
        if (!options.Value.Enabled) return Unavailable("erp_not_initialized", "Configure local Supabase and apply the ERP migration first.");
        try
        {
            if (!db.Database.GetMigrations().Any() || db.Database.HasPendingModelChanges() || (await db.Database.GetPendingMigrationsAsync(ct)).Any())
                return Unavailable("schema_not_ready", "Apply the reviewed ERP migrations from the VS Code database task.");
            if (!await db.Database.CanConnectAsync(ct)) return Unavailable("database_unavailable", "The local database is unavailable.");
            var user = await db.Database.SqlQueryRaw<string>("SELECT current_user AS \"Value\"").SingleAsync(ct);
            if (user != "erp_runtime") return Unavailable("database_role_invalid", "The API requires the dedicated runtime database account.");
            using var request = new HttpRequestMessage(HttpMethod.Get, auth.Value.Issuer.TrimEnd('/') + "/health");
            if (!string.IsNullOrEmpty(auth.Value.PublishableKey)) request.Headers.Add("apikey", auth.Value.PublishableKey);
            using var response = await clients.CreateClient("SupabaseAuth").SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return Unavailable("auth_unavailable", "The local Auth service is unavailable.");
            return Results.Ok(new { status = "ready", database = "ready", authentication = "ready" });
        }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or HttpRequestException or TaskCanceledException or InvalidOperationException)
        { return Unavailable("dependencies_unavailable", "Local database/schema or authentication is unavailable."); }
    }
    private static IResult Unavailable(string code, string detail) => Results.Problem(statusCode: 503, title: "ERP prerequisites are not ready.", detail: detail,
        extensions: new Dictionary<string, object?> { ["code"] = code });
}
