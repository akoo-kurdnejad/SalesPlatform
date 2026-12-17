using Microsoft.AspNetCore.Diagnostics;
using Ordering.ApplicationService.Exceptions;

namespace Ordering.WebApi.ErrorHandling;

/// <summary>
/// <see cref="OrderNotFoundException"/> → 404: the route is right, but there is no such order.
/// No <c>detail</c>: the exception message is for logs only (ADR-0017 Amendment 2).
/// </summary>
internal sealed class OrderNotFoundExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not OrderNotFoundException)
            return ValueTask.FromResult(false);

        return ProblemResponses.WriteAsync(problemDetailsService, httpContext, exception, new()
        {
            Type = ProblemTypes.NotFound,
            Title = ProblemTypes.NotFoundTitle,
            Status = StatusCodes.Status404NotFound
        });
    }
}
