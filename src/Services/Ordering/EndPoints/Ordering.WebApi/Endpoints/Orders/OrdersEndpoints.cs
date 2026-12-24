using Framework.Application.Commands;
using Framework.Application.Idempotency;
using Framework.Application.Queries;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.ApplicationService.Features.Orders.Queries;
using Ordering.WebApi.Http;
using Ordering.WebApi.OpenApi;

namespace Ordering.WebApi.Endpoints.Orders;

internal static class OrdersEndpoints
{
    public const string IdempotencyKeyHeader = PlaceOrderCommandValidator.IdempotencyKeyField;
    public const string ReplayedHeader = "Idempotent-Replayed";

    /// <summary>Route parameter of every endpoint for one order; also the key of its errors.</summary>
    public const string IdParameter = "id";

    public const string GetOrderByIdName = "GetOrderById";

    /// <summary>
    /// Body size cap of POST /api/orders. The largest valid order (50 items, every text field at its column limit) is
    /// about 40 KB of JSON; anything far beyond it is refused with 413 before it is parsed (ADR-0017 Amendment 1).
    /// </summary>
    public const long MaxRequestBodyBytes = 256 * 1024;

    private const string MalformedOrderId = "شناسه سفارش باید یک UUID معتبر باشد.";

    public static IEndpointRouteBuilder MapOrdersEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var orders = endpoints.MapGroup("/api/orders")
            .WithTags("Orders (internal)");

        orders.MapPost("/", PlaceOrderAsync)
            .WithName("PlaceOrder")
            .WithSummary("Place an order (internal callers only)")
            .WithDescription(
                "داخلی: قیمت واحد و نام کالا را از فراخواننده می‌پذیرد، چون سرویس Pricing هنوز وجود ندارد. " +
                "فقط برای سیستم‌های داخلی است و نباید از طریق Gateway در دسترس کلاینت عمومی قرار گیرد. " +
                "هدر Idempotency-Key اجباری است: تکرار با همان کلید و همان محتوا همان سفارش را برمی‌گرداند.")
            .WithMetadata(new InternalEndpointAttribute(), new RequestSizeLimitAttribute(MaxRequestBodyBytes))
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        orders.MapGet("/{id}", GetOrderByIdAsync)
            .WithName(GetOrderByIdName)
            .WithSummary("Get one order (internal callers only)")
            .WithDescription(
                "داخلی و بدون احراز هویت: هر فراخواننده‌ای هر سفارشی را می‌بیند. نباید از طریق Gateway در دسترس کلاینت عمومی قرار گیرد. " +
                "سفارش در هر وضعیت ذخیره‌شده خواندنی است.")
            .WithMetadata(new InternalEndpointAttribute())
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }

    // No ":guid" constraint on the route: a malformed id is a 400 under "id", not a 404 (RequestFormat).
    private static async Task<Ok<OrderDetailsResponse>> GetOrderByIdAsync(
        string id,
        IQueryBus queryBus,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var format = new RequestFormat();
        var orderId = format.ToGuid(id, IdParameter, MalformedOrderId);
        format.ThrowIfInvalid();

        var order = await queryBus.QueryAsync<GetOrderByIdQuery, OrderDetailsDTO>(new GetOrderByIdQuery(orderId), cancellationToken);

        httpContext.Response.Headers.ETag = OrderETag.Format(order.Version);
        return TypedResults.Ok(OrderDetailsResponse.From(order));
    }

    // Errors are exceptions from the bus, mapped by the IExceptionHandler chain (ADR-0017); the endpoint only
    // translates request → command → response.
    private static async Task<Created<PlaceOrderResponse>> PlaceOrderAsync(
        [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
        PlaceOrderRequest request,
        ICommandBus commandBus,
        IdempotencyContext idempotencyContext,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        // A missing header becomes an empty key, so the validator reports it on Idempotency-Key with the other errors.
        var command = ToCommand(idempotencyKey ?? string.Empty, request);

        var orderId = await commandBus.DispatchAsync<PlaceOrderCommand, Guid>(command, cancellationToken);

        if (idempotencyContext.WasReplayed)
            httpContext.Response.Headers[ReplayedHeader] = "true";

        return TypedResults.Created($"/api/orders/{orderId}", new PlaceOrderResponse(orderId));
    }

    private static PlaceOrderCommand ToCommand(string idempotencyKey, PlaceOrderRequest request) =>
        new(idempotencyKey,
            request.CustomerId,
            ToDto(request.ShippingAddress)!,
            ToDto(request.BillingAddress),
            request.Items?.Select(ToDto).ToList()!);

    private static PlaceOrderAddressDTO? ToDto(PlaceOrderAddressRequest? address) =>
        address is null
            ? null
            : new PlaceOrderAddressDTO(address.Country!, address.Province, address.City!, address.Street!, address.PostalCode!);

    private static PlaceOrderItemDTO ToDto(PlaceOrderItemRequest? item) =>
        item is null
            ? null!
            : new PlaceOrderItemDTO(item.ProductId, item.ProductVariantId, item.ProductName!, item.Sku!,
                item.UnitPriceAmount, item.Currency!, item.Quantity);
}
