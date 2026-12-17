namespace Ordering.WebApi.ErrorHandling;

/// <summary>
/// The error categories of the API (ADR-0017, contracts/problem-types.md). Callers recognise a category by
/// <c>type</c> only, so these URNs never change; a new category gets a new URN through an ADR-0017 amendment.
/// Titles are for humans and are not part of the machine contract.
/// </summary>
internal static class ProblemTypes
{
    public const string Validation = "urn:salesplatform:problem:validation";
    public const string ValidationTitle = "One or more validation errors occurred.";

    public const string BusinessRule = "urn:salesplatform:problem:business-rule";
    public const string BusinessRuleTitle = "The request violates a business rule.";

    public const string IdempotencyKeyReused = "urn:salesplatform:problem:idempotency-key-reused";
    public const string IdempotencyKeyReusedTitle = "Idempotency key was already used with a different request.";

    public const string ConcurrencyConflict = "urn:salesplatform:problem:concurrency-conflict";
    public const string ConcurrencyConflictTitle = "The resource was changed by another request.";

    // ADR-0017 Amendment 1.
    public const string PayloadTooLarge = "urn:salesplatform:problem:payload-too-large";
    public const string PayloadTooLargeTitle = "The request body is too large.";

    // ADR-0017 Amendment 2.
    public const string NotFound = "urn:salesplatform:problem:not-found";
    public const string NotFoundTitle = "The resource was not found.";

    public const string PreconditionFailed = "urn:salesplatform:problem:precondition-failed";
    public const string PreconditionFailedTitle = "The resource has changed since the version given in If-Match.";

    public const string InternalError = "urn:salesplatform:problem:internal-error";
    public const string InternalErrorTitle = "An unexpected error occurred.";
}
