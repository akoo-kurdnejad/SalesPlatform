using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace Ordering.WebApi.ErrorHandling;

/// <summary><see cref="DbUpdateConcurrencyException"/> → 409: reload and retry makes sense (ADR-0017).</summary>
internal sealed class ConcurrencyExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DbUpdateConcurrencyException)
            return ValueTask.FromResult(false);

        return ProblemResponses.WriteAsync(problemDetailsService, httpContext, exception, new()
        {
            Type = ProblemTypes.ConcurrencyConflict,
            Title = ProblemTypes.ConcurrencyConflictTitle,
            Status = StatusCodes.Status409Conflict
        });
    }
}
