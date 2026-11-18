using System.Security.Claims;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YusufErp.Api.Configuration;
using YusufErp.Api.Persistence;

namespace YusufErp.Api.Platform;

public sealed class AuditOutcomeMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IServiceScopeFactory scopes, IOptions<ErpOptions> options, TimeProvider time)
    {
        await next(context);
        if (!options.Value.Enabled || !context.Request.Path.StartsWithSegments("/api/v1") || context.Response.StatusCode < 400) return;
        // This scope owns a separate transaction after business rollback, including early authorization denials.
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            Guid? actorId = null;
            if (context.User.Identity?.IsAuthenticated == true && Guid.TryParse(context.User.FindFirstValue("sub"), out var subject) &&
                await db.Set<AppUser>().AnyAsync(x => x.Id == subject, timeout.Token)) actorId = subject;
            db.Add(new AuditEvent
            {
                ActorId = actorId, Operation = context.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? "HttpRequest",
                TargetType = "HttpRequest", RequestId = context.Items.TryGetValue("ErpRequestId", out var request) ? (Guid?)request : null,
                Outcome = context.Response.StatusCode is 401 or 403 ? "Denied" : "Failed", OccurredAt = time.GetUtcNow(),
                RedactedMetadata = System.Text.Json.JsonSerializer.Serialize(new { status = context.Response.StatusCode })
            });
            await db.SaveChangesAsync(timeout.Token);
        }
        catch { /* Audit persistence is best effort when the database is unavailable; keep the original failure. */ }
    }
}
