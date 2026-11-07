using Microsoft.AspNetCore.Diagnostics;

namespace YusufErp.Api.Platform;

public sealed partial class ApiExceptionHandler(
    ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var status = exception is BadHttpRequestException ? 400 : 500;
        if (status == 500)
            RequestFailed(logger, exception.GetType().Name, httpContext.TraceIdentifier);

        await ApiProblems.WriteAsync(httpContext, ApiProblems.Unexpected(status));
        return true;
    }

    // Exception messages, payloads and stack traces can contain secrets or personal data.
    [LoggerMessage(Level = LogLevel.Error,
        Message = "Request failed. ExceptionType={ExceptionType}; CorrelationId={CorrelationId}")]
    private static partial void RequestFailed(ILogger logger, string exceptionType, string correlationId);
}
