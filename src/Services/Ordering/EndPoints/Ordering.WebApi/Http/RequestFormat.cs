using FluentValidation;
using FluentValidation.Results;

namespace Ordering.WebApi.Http;

/// <summary>
/// Converts the route and query values of one request and collects every format error, so the caller gets all of them in one
/// 400 under the names it used. Values are bound as <c>string?</c> for this: a <c>:guid</c> route constraint answers 404, and
/// a typed parameter is reported as an unreadable body (spec 002 R10). Ranges and required values are the validators' job.
/// </summary>
internal sealed class RequestFormat
{
    private readonly List<ValidationFailure> _failures = [];

    /// <summary>
    /// A missing value becomes <see cref="Guid.Empty"/>, which the validator reports. Only the uuid format of the contract
    /// (hyphens, no braces) is accepted.
    /// </summary>
    public Guid ToGuid(string? value, string field, string message)
    {
        if (value is null)
            return Guid.Empty;

        if (Guid.TryParseExact(value, "D", out var id))
            return id;

        _failures.Add(new ValidationFailure(field, message));
        return Guid.Empty;
    }

    /// <summary>Call after the last conversion and before dispatching.</summary>
    public void ThrowIfInvalid()
    {
        if (_failures.Count > 0)
            throw new ValidationException(_failures);
    }
}
