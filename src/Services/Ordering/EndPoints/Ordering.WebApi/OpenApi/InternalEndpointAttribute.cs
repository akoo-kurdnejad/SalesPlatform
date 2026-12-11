namespace Ordering.WebApi.OpenApi;

/// <summary>
/// Marks an endpoint as internal (FR-014): it trusts caller-supplied data and must not be exposed to public clients
/// through the gateway. Shown as <c>x-internal: true</c> in the OpenAPI document.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class InternalEndpointAttribute : Attribute;
