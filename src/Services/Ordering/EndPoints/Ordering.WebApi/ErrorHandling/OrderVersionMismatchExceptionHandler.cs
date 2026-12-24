using Microsoft.AspNetCore.Diagnostics;
using Ordering.ApplicationService.Exceptions;

namespace Ordering.WebApi.ErrorHandling;

/// <summary>
/// <see cref="OrderVersionMismatchException"/> → 412: the order changed since the version in <c>If-Match</c>.
/// No <c>detail</c>: the exception message is for logs only (ADR-0017 Amendment 2).
/// </summary>
internal sealed class OrderVersionMismatchExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not OrderVersionMismatchException)
            return ValueTask.FromResult(false);

        return ProblemResponses.WriteAsync(problemDetailsService, httpContext, exception, new()
        {
            Type = ProblemTypes.PreconditionFailed,
            Title = ProblemTypes.PreconditionFailedTitle,
            Status = StatusCodes.Status412PreconditionFailed
        });
    }
}
