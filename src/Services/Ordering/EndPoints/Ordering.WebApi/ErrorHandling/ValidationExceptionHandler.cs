using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Ordering.ApplicationService.Features.Orders.Commands;

namespace Ordering.WebApi.ErrorHandling;

/// <summary>
/// <see cref="ValidationException"/> → 400 with <c>errors</c> keyed by the field path as the caller wrote it in JSON
/// (<c>Items[1].Quantity</c> → <c>items[1].quantity</c>). Header names stay as they are.
/// </summary>
internal sealed class ValidationExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    private static readonly HashSet<string> HeaderFields =
        [PlaceOrderCommandValidator.IdempotencyKeyField, CancelOrderCommandValidator.ExpectedVersionField];

    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not ValidationException validation)
            return ValueTask.FromResult(false);

        var errors = validation.Errors
            .GroupBy(e => ToJsonPath(e.PropertyName), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray(), StringComparer.Ordinal);

        return ProblemResponses.WriteAsync(problemDetailsService, httpContext, exception, new HttpValidationProblemDetails(errors)
        {
            Type = ProblemTypes.Validation,
            Title = ProblemTypes.ValidationTitle,
            Status = StatusCodes.Status400BadRequest
        });
    }

    internal static string ToJsonPath(string propertyName)
    {
        if (string.IsNullOrEmpty(propertyName) || HeaderFields.Contains(propertyName))
            return propertyName;

        // Same naming policy as the request body, applied to each segment ("Items[1]" → "items[1]").
        return string.Join('.', propertyName.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
    }
}
