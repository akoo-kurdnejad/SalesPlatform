using Microsoft.AspNetCore.Diagnostics;

namespace Ordering.WebApi.ErrorHandling;

/// <summary>
/// Everything no other handler took → 500 with a generic title only. Must be registered last.
/// It does not log: for a 5xx the exception handler middleware does (see <see cref="ProblemDetailsServiceCollectionExtensions"/>),
/// with the request's trace id on the record, which is the traceId the caller receives (FR-013, ADR-0014 §5).
/// </summary>
internal sealed class UnhandledExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken) =>
        ProblemResponses.WriteAsync(problemDetailsService, httpContext, exception, new()
        {
            Type = ProblemTypes.InternalError,
            Title = ProblemTypes.InternalErrorTitle,
            Status = StatusCodes.Status500InternalServerError
        });
}
