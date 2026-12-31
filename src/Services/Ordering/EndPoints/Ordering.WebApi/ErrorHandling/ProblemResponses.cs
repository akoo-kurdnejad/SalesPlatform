using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Ordering.WebApi.ErrorHandling;

/// <summary>Writes a problem response through <see cref="IProblemDetailsService"/>, so every error gets the same traceId.</summary>
internal static class ProblemResponses
{
    /// <summary>
    /// The value written as <c>traceId</c>: the bare W3C trace id (32 hex characters), the same one the log records and spans
    /// of the request carry; without a W3C activity, <see cref="HttpContext.TraceIdentifier"/> (ADR-0017 §5, Amendment 3).
    /// </summary>
    public static string TraceId(HttpContext httpContext) =>
        Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity
            ? activity.TraceId.ToHexString()
            : httpContext.TraceIdentifier;

    public static ValueTask<bool> WriteAsync(
        IProblemDetailsService problemDetailsService, HttpContext httpContext, Exception exception, ProblemDetails problem)
    {
        httpContext.Response.StatusCode = problem.Status!.Value;

        return problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem
        });
    }
}
