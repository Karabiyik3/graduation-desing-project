using Microsoft.Extensions.Options;
using YusufErp.Api.Configuration;

namespace YusufErp.Api.Platform;

public static class PlatformEndpoints
{
    public static IEndpointRouteBuilder MapPlatformEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health/live", (IOptions<ApiOptions> options, TimeProvider time) =>
                new LivenessResponse(options.Value.ServiceName, "live", time.GetUtcNow()))
            .WithName("GetLiveness")
            .WithTags("Platform")
            .WithSummary("Checks the API process only; does not assert ERP readiness.");

        endpoints.MapGet("/health/ready", (ErpReadiness readiness, CancellationToken ct) => readiness.CheckAsync(ct))
            .WithName("GetReadiness")
            .WithTags("Platform")
            .WithSummary("Checks the configured schema, runtime account and local Auth service.")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return endpoints;
    }
}

public sealed record LivenessResponse(string Service, string Status, DateTimeOffset CheckedAtUtc);
