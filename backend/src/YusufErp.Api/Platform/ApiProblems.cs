using Microsoft.AspNetCore.Mvc;

namespace YusufErp.Api.Platform;

public static class ApiProblems
{
    public static async Task WriteAsync(HttpContext httpContext, ProblemDetails problem)
    {
        var context = new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem };
        Customize(context);
        httpContext.Response.StatusCode = problem.Status ?? 500;
        var service = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
        if (!await service.TryWriteAsync(context))
            await httpContext.Response.WriteAsJsonAsync(problem, options: null,
                contentType: "application/problem+json", cancellationToken: httpContext.RequestAborted);
    }

    public static void Customize(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;
        problem.Extensions.TryAdd("code", CodeFor(problem.Status ?? 500));
        problem.Extensions["correlationId"] = context.HttpContext.TraceIdentifier;
    }

    public static string CodeFor(int status) => status switch
    {
        400 => "invalid_request",
        401 => "authentication_required",
        403 => "permission_denied",
        404 => "not_found",
        405 => "method_not_allowed",
        409 => "conflict",
        413 => "payload_too_large",
        415 => "unsupported_media_type",
        422 => "validation_failed",
        429 => "rate_limited",
        503 => "dependency_unavailable",
        _ => "unexpected_error"
    };

    public static ProblemDetails Unexpected(int status) => new()
    {
        Status = status,
        Title = status == 400 ? "Invalid request." : "An unexpected error occurred.",
        Detail = status == 400
            ? "Check the request format and try again."
            : "The request could not be completed. Use the correlation ID when reporting this error."
    };
}
