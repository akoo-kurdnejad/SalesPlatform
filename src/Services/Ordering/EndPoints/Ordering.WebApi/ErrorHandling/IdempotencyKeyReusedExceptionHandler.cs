using Framework.Application.Idempotency;
using Microsoft.AspNetCore.Diagnostics;

namespace Ordering.WebApi.ErrorHandling;

/// <summary><see cref="IdempotencyKeyReusedException"/> → 422 with its own type, so callers can tell it from a business rule.</summary>
internal sealed class IdempotencyKeyReusedExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not IdempotencyKeyReusedException)
            return ValueTask.FromResult(false);

        return ProblemResponses.WriteAsync(problemDetailsService, httpContext, exception, new()
        {
            Type = ProblemTypes.IdempotencyKeyReused,
            Title = ProblemTypes.IdempotencyKeyReusedTitle,
            Status = StatusCodes.Status422UnprocessableEntity,
            // Fixed text: the exception message carries the customer id, which does not belong in a response.
            Detail = "The idempotency key was already used for a different request by this customer."
        });
    }
}
