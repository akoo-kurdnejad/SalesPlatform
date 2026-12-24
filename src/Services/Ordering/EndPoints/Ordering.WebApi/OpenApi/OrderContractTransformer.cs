using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenApi;
using Ordering.ApplicationService.Features.Orders.Queries;
using Ordering.WebApi.Endpoints.Orders;
using Ordering.WebApi.Http;

namespace Ordering.WebApi.OpenApi;

/// <summary>
/// Adds what the generator cannot infer for the endpoints of spec 002 (contracts/orders.openapi.yaml): the format of
/// parameters that are bound as strings (see <see cref="RequestFormat"/>): the order id, and the customer id, page and page
/// size of the order list with their limits; the <c>ETag</c> response header; and the optional <c>If-Match</c> request header
/// of cancel and confirm.
/// </summary>
internal sealed class OrderContractTransformer : IOpenApiOperationTransformer
{
    private static readonly HashSet<string> OperationsWithETag =
        [OrdersEndpoints.GetOrderByIdName, OrdersEndpoints.CancelOrderName, OrdersEndpoints.ConfirmOrderName];

    private static readonly HashSet<string> OperationsWithIfMatch = [OrdersEndpoints.CancelOrderName, OrdersEndpoints.ConfirmOrderName];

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

        if (operation.OperationId is { } changeId && OperationsWithIfMatch.Contains(changeId))
            AddIfMatch(operation);

        if (operation.OperationId == OrdersEndpoints.GetCustomerOrdersName)
            DescribeListParameters(operation);

        return Task.CompletedTask;
    }

    /// <summary>Limits and defaults come from the validator, so the document cannot drift from what is enforced.</summary>
    private static void DescribeListParameters(OpenApiOperation operation)
    {
        foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
        {
            if (parameter.In != ParameterLocation.Query)
                continue;

            switch (parameter.Name)
            {
                case OrdersEndpoints.CustomerIdParameter:
                    parameter.Required = true;
                    parameter.Description = "شناسه مشتری. تا فاز 5 (هویت) از ورودی گرفته می‌شود و ناامن است.";
                    parameter.Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" };
                    break;
                case OrdersEndpoints.PageParameter:
                    parameter.Required = false;
                    parameter.Description = "شماره صفحه، از 1.";
                    parameter.Schema = Int32(GetCustomerOrdersQueryValidator.FirstPage, maximum: null, GetCustomerOrdersQueryValidator.FirstPage);
                    break;
                case OrdersEndpoints.PageSizeParameter:
                    parameter.Required = false;
                    parameter.Description = "اندازه صفحه.";
                    parameter.Schema = Int32(1, GetCustomerOrdersQueryValidator.MaxPageSize, GetCustomerOrdersQueryValidator.DefaultPageSize);
                    break;
            }
        }
    }

    private static OpenApiSchema Int32(int minimum, int? maximum, int @default) => new()
    {
        Type = JsonSchemaType.Integer,
        Format = "int32",
        Minimum = minimum.ToString(CultureInfo.InvariantCulture),
        Maximum = maximum?.ToString(CultureInfo.InvariantCulture),
        Default = JsonValue.Create(@default)
    };

    /// <summary>
    /// The header is read from the request, not bound (see <see cref="RequestFormat"/>), so the generator does not see it.
    /// Same format as the ETag the caller got (contracts IfMatch).
    /// </summary>
    private static void AddIfMatch(OpenApiOperation operation)
    {
        operation.Parameters ??= new List<IOpenApiParameter>();
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = OrderETag.IfMatchHeader,
            In = ParameterLocation.Header,
            Required = false,
            Description =
                "اختیاری: ETag نسخه‌ای که فراخواننده دیده است. فقط یک برچسب قوی؛ برچسب ضعیف (W/)، ستاره و فهرست 400 می‌گیرند. " +
                "اگر سفارش از قبل در وضعیت هدف باشد، مقدار آن نادیده گرفته می‌شود و پاسخ 200 بی‌اثر است؛ پس تکرار همان درخواست امن است. " +
                "اگر سفارش از آن نسخه تغییر کرده و در وضعیت هدف نیست، 412. قالب نادرست در هر حال 400 می‌گیرد.",
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Pattern = OrderETag.Pattern,
                Examples = [JsonValue.Create(OrderETag.Format(1))]
            }
        });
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
