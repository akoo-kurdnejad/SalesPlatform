using Microsoft.AspNetCore.Diagnostics;

namespace Ordering.WebApi.ErrorHandling;

/// <summary>
/// Everything no other handler took → 500 with a generic title only. The full exception is logged with the same
/// traceId the caller receives, so support can find it (FR-013). Must be registered last.
/// </summary>
internal sealed partial class UnhandledExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<UnhandledExceptionHandler> logger) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        LogUnhandled(logger, exception, ProblemResponses.TraceId(httpContext), httpContext.Request.Method, httpContext.Request.Path);

        return ProblemResponses.WriteAsync(problemDetailsService, httpContext, exception, new()
        {
            Type = ProblemTypes.InternalError,
            Title = ProblemTypes.InternalErrorTitle,
            Status = StatusCodes.Status500InternalServerError
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception for {Method} {Path}; traceId {TraceId}")]
    private static partial void LogUnhandled(ILogger logger, Exception exception, string traceId, string method, PathString path);
}
