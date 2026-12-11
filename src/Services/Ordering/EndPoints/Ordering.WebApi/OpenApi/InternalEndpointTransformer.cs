using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Ordering.WebApi.Endpoints.Orders;

namespace Ordering.WebApi.OpenApi;

/// <summary>
/// Adds what the generator cannot infer (contracts/place-order.openapi.yaml):
/// <c>x-internal: true</c> on endpoints with <see cref="InternalEndpointAttribute"/> (FR-014), and the
/// Idempotency-Key header as required with its format. The header is bound as optional on purpose, so that a missing
/// key is reported by the validator together with the other errors.
/// </summary>
internal sealed class InternalEndpointTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.Description.ActionDescriptor.EndpointMetadata.OfType<InternalEndpointAttribute>().Any())
        {
            operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
            operation.Extensions["x-internal"] = new JsonNodeExtension(JsonValue.Create(true));
        }

        foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
        {
            if (parameter.In != ParameterLocation.Header || parameter.Name != OrdersEndpoints.IdempotencyKeyHeader)
                continue;

            parameter.Required = true;
            parameter.Description = "کلید یکتای درخواست در محدوده هر مشتری؛ 1 تا 64 نویسه از A-Z، a-z، 0-9، '_' و '-'.";
            parameter.Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                MinLength = 1,
                MaxLength = 64,
                Pattern = "^[A-Za-z0-9_-]{1,64}$"
            };
        }

        return Task.CompletedTask;
    }
}
