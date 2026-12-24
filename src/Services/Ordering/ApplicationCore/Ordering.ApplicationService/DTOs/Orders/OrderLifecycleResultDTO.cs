namespace Ordering.ApplicationService.DTOs.Orders;

/// <summary>
/// The order after a cancel or confirm, read after the commit: <paramref name="Version"/> is the stored version, also when the
/// request was a no-op. It becomes the <c>ETag</c> and is not part of the response body.
/// </summary>
/// <param name="Status">The stored value.</param>
public sealed record OrderLifecycleResultDTO(Guid OrderId, string Status, long Version);
