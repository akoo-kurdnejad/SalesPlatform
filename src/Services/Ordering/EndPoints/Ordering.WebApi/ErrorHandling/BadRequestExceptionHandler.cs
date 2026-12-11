using Microsoft.AspNetCore.Diagnostics;

namespace Ordering.WebApi.ErrorHandling;

/// <summary>
/// <see cref="BadHttpRequestException"/> from reading the request: an unreadable body → 400 validation, a body over the
/// endpoint's size limit → 413 (ADR-0017 Amendment 1). Parser and server details are never returned.
/// </summary>
internal sealed class BadRequestExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    internal const string BodyField = "body";

    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not BadHttpRequestException badRequest)
            return ValueTask.FromResult(false);

        if (badRequest.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return ProblemResponses.WriteAsync(problemDetailsService, httpContext, exception, new()
            {
                Type = ProblemTypes.PayloadTooLarge,
                Title = ProblemTypes.PayloadTooLargeTitle,
                Status = StatusCodes.Status413PayloadTooLarge
            });
        }

        return ProblemResponses.WriteAsync(problemDetailsService, httpContext, exception,
            new HttpValidationProblemDetails(new Dictionary<string, string[]>
            {
                [BodyField] = ["بدنه درخواست خوانا نیست یا ساختار آن درست نیست."]
            })
            {
                Type = ProblemTypes.Validation,
                Title = ProblemTypes.ValidationTitle,
                Status = StatusCodes.Status400BadRequest
            });
    }
}
