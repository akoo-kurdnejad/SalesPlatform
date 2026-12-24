using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenApi;
using Ordering.WebApi.Endpoints.Orders;
using Ordering.WebApi.Http;

namespace Ordering.WebApi.OpenApi;

/// <summary>
/// Adds what the generator cannot infer for the endpoints of spec 002 (contracts/orders.openapi.yaml): the format of
/// parameters that are bound as strings (see <see cref="RequestFormat"/>), and the <c>ETag</c> response header.
/// </summary>
internal sealed class OrderContractTransformer : IOpenApiOperationTransformer
{
    private static readonly HashSet<string> OperationsWithETag = [OrdersEndpoints.GetOrderByIdName];

    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
        {
            if (parameter.In == ParameterLocation.Path && parameter.Name == OrdersEndpoints.IdParameter)
            {
                parameter.Description = "شناسه سفارش. قالب غلط 400 می‌گیرد، نه 404.";
                parameter.Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" };
            }
        }

        if (operation.OperationId is { } operationId && OperationsWithETag.Contains(operationId))
            AddETag(operation);

        return Task.CompletedTask;
    }

    private static void AddETag(OpenApiOperation operation)
    {
        var okStatus = StatusCodes.Status200OK.ToString(CultureInfo.InvariantCulture);
        if (operation.Responses?.TryGetValue(okStatus, out var ok) != true || ok is not OpenApiResponse response)
            return;

        response.Headers ??= new Dictionary<string, IOpenApiHeader>();
        response.Headers[HeaderNames.ETag] = new OpenApiHeader
        {
            Required = true,
            Description = "نسخه فعلی سفارش، برچسب قوی.",
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Pattern = OrderETag.Pattern,
                Examples = [JsonValue.Create(OrderETag.Format(1))]
            }
        };
    }
}
