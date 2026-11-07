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

        endpoints.MapGet("/health/ready", () => Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "ERP prerequisites are not ready.",
                detail: "Database schema verification and authentication are pending B01/B02. " +
                        "Only the B00 API foundation is available.",
                extensions: new Dictionary<string, object?> { ["code"] = "erp_not_initialized" }))
            .WithName("GetReadiness")
            .WithTags("Platform")
            .WithSummary("Returns unavailable until database and access prerequisites are implemented.")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return endpoints;
    }
}

public sealed record LivenessResponse(string Service, string Status, DateTimeOffset CheckedAtUtc);
