using Microsoft.AspNetCore.Diagnostics;
using DomainException = Framework.Domain.Exceptions.DomainException;

namespace Ordering.WebApi.ErrorHandling;

/// <summary>
/// The framework's <see cref="DomainException"/> (also <c>BusinessRuleValidationException</c> and every service's
/// domain exception) → 422 with the English domain message as <c>detail</c>.
/// </summary>
internal sealed class DomainExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DomainException)
            return ValueTask.FromResult(false);

        return ProblemResponses.WriteAsync(problemDetailsService, httpContext, exception, new()
        {
            Type = ProblemTypes.BusinessRule,
            Title = ProblemTypes.BusinessRuleTitle,
            Status = StatusCodes.Status422UnprocessableEntity,
            Detail = exception.Message
        });
    }
}
