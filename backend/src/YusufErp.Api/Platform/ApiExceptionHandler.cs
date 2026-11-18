using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using YusufErp.Api.Domain;

namespace YusufErp.Api.Platform;

public sealed partial class ApiExceptionHandler(
    ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var domain = exception as DomainException;
        var causes = new List<Exception>();
        for (Exception? cause = exception; cause is not null; cause = cause.InnerException) causes.Add(cause);
        var sql = causes.OfType<PostgresException>().FirstOrDefault();
        if (domain is null && exception is DbUpdateConcurrencyException)
            domain = new(409, "stale_version", "The record changed. Reload it and retry.");
        if (domain is null && sql is not null)
            domain = sql.SqlState switch
            {
                "23505" => new(409, "duplicate_record", "The record or request identity already exists."),
                "23503" => new(409, "reference_conflict", "A referenced record is missing or still in use."),
                "22003" or "22001" => new(422, "value_out_of_range", "A value exceeds its supported size or precision."),
                "23514" => new(422, "constraint_failed", "A database integrity rule rejected this input."),
                "40001" or "40P01" => new(409, "concurrent_change", "A concurrent change was detected. Retry with the same requestId."),
                _ => new(503, "database_unavailable", "The database operation could not be completed.")
            };
        if (domain is null && causes.Any(cause => cause is NpgsqlException))
            domain = new(503, "database_unavailable", "The local database is unavailable.");
        var status = domain?.Status ?? (exception is BadHttpRequestException ? 400 : 500);
        if (status == 500)
            RequestFailed(logger, exception.GetType().Name, httpContext.TraceIdentifier);

        await ApiProblems.WriteAsync(httpContext, domain is null ? ApiProblems.Unexpected(status) : new()
        {
            Status = domain.Status, Title = domain.Message,
            Extensions = { ["code"] = domain.Code }
        });
        return true;
    }

    // Exception messages, payloads and stack traces can contain secrets or personal data.
    [LoggerMessage(Level = LogLevel.Error,
        Message = "Request failed. ExceptionType={ExceptionType}; CorrelationId={CorrelationId}")]
    private static partial void RequestFailed(ILogger logger, string exceptionType, string correlationId);
}
