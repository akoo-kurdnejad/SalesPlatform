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
    public const string GetCustomerOrdersName = "GetCustomerOrders";
    public const string CancelOrderName = "CancelOrder";
    public const string ConfirmOrderName = "ConfirmOrder";

    /// <summary>Query string parameters of the customer order list; also the keys of their errors.</summary>
    public const string CustomerIdParameter = "customerId";
    public const string PageParameter = "page";
    public const string PageSizeParameter = "pageSize";

    /// <summary>
    /// Body size cap of POST /api/orders. The largest valid order (50 items, every text field at its column limit) is
    /// about 40 KB of JSON; anything far beyond it is refused with 413 before it is parsed (ADR-0017 Amendment 1).
    /// </summary>
    public const long MaxRequestBodyBytes = 256 * 1024;

    /// <summary>
    /// Body size cap of POST /api/orders/{id}/cancel. The longest valid reason, every character escaped by JSON, is about
    /// 3 KB (R11); anything beyond 16 KB is refused with 413 before it is parsed (ADR-0017 Amendment 1).
    /// </summary>
    public const long MaxCancelRequestBodyBytes = 16 * 1024;

    private const string MalformedOrderId = "شناسه سفارش باید یک UUID معتبر باشد.";
    private const string MalformedCustomerId = "شناسه مشتری باید یک UUID معتبر باشد.";
    private const string MalformedPage = "شماره صفحه باید یک عدد صحیح باشد.";
    private const string MalformedPageSize = "اندازه صفحه باید یک عدد صحیح باشد.";
    private const string MalformedIfMatch = "هدر If-Match باید یک ETag قوی از نسخه سفارش باشد، مثل \"3\".";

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

        orders.MapGet("/", GetCustomerOrdersAsync)
            .WithName(GetCustomerOrdersName)
            .WithSummary("List a customer's orders, newest first (internal callers only)")
            .WithDescription(
                "داخلی و بدون احراز هویت: هر فراخواننده‌ای سفارش هر مشتری را می‌بیند. customerId از ورودی گرفته می‌شود و تا فاز 5 (هویت) " +
                "ناامن است. نباید از طریق Gateway در دسترس کلاینت عمومی قرار گیرد. " +
                "ترتیب: زمان ثبت نزولی، سپس شناسه نزولی.")
            .WithMetadata(new InternalEndpointAttribute())
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        orders.MapPost("/{id}/cancel", CancelOrderAsync)
            .WithName(CancelOrderName)
            .WithSummary("Cancel an order (internal callers only)")
            .WithDescription(
                "داخلی و بدون احراز هویت: هر فراخواننده‌ای هر سفارشی را لغو می‌کند. نباید از طریق Gateway در دسترس کلاینت عمومی قرار گیرد. " +
                "از Pending و Confirmed مجاز است. لغو سفارش لغوشده موفقیت بی‌اثر است: بدون رویداد دوم، و دلیل اول می‌ماند. " +
                "Idempotency-Key لازم نیست.")
            .WithMetadata(new InternalEndpointAttribute(), new RequestSizeLimitAttribute(MaxCancelRequestBodyBytes))
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        orders.MapPost("/{id}/confirm", ConfirmOrderAsync)
            .WithName(ConfirmOrderName)
            .WithSummary("Confirm a pending order (internal callers only)")
            .WithDescription(
                "داخلی و بدون احراز هویت: هر فراخواننده‌ای هر سفارشی را تأیید می‌کند. نباید از طریق Gateway در دسترس کلاینت عمومی قرار گیرد. " +
                "فقط از Pending مجاز است. تأیید سفارش تأییدشده موفقیت بی‌اثر است: بدون رویداد دوم. " +
                "Idempotency-Key لازم نیست. بدنه ندارد.")
            .WithMetadata(new InternalEndpointAttribute())
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }

    // No body is read. If-Match is read from the headers, not bound, so a malformed one is a 400 under its name together with
    // a malformed id (RequestFormat). The ETag is the version after the confirm, also when it was a no-op.
    private static async Task<Ok<OrderLifecycleResponse>> ConfirmOrderAsync(
        string id,
        ICommandBus commandBus,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var format = new RequestFormat();
        var orderId = format.ToGuid(id, IdParameter, MalformedOrderId);
        var expectedVersion = format.ToExpectedVersion(httpContext.Request.Headers.IfMatch, OrderETag.IfMatchHeader, MalformedIfMatch);
        format.ThrowIfInvalid();

        var result = await commandBus.DispatchAsync<ConfirmOrderCommand, OrderLifecycleResultDTO>(
            new ConfirmOrderCommand(orderId, expectedVersion), cancellationToken);

        httpContext.Response.Headers.ETag = OrderETag.Format(result.Version);
        return TypedResults.Ok(OrderLifecycleResponse.From(result));
    }

    // The body is optional: none, {} and a null reason all mean no reason (R11). If-Match is read as in ConfirmOrderAsync.
    // The ETag is the version after the cancel, also when it was a no-op.
    private static async Task<Ok<OrderLifecycleResponse>> CancelOrderAsync(
        string id,
        CancelOrderRequest? request,
        ICommandBus commandBus,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var format = new RequestFormat();
        var orderId = format.ToGuid(id, IdParameter, MalformedOrderId);
        var expectedVersion = format.ToExpectedVersion(httpContext.Request.Headers.IfMatch, OrderETag.IfMatchHeader, MalformedIfMatch);
        format.ThrowIfInvalid();

        var result = await commandBus.DispatchAsync<CancelOrderCommand, OrderLifecycleResultDTO>(
            new CancelOrderCommand(orderId, request?.Reason, expectedVersion), cancellationToken);

        httpContext.Response.Headers.ETag = OrderETag.Format(result.Version);
        return TypedResults.Ok(OrderLifecycleResponse.From(result));
    }

    // All three values are strings: a malformed one is a 400 under its own name, together with the others (RequestFormat).
    // A missing page or size takes its default; a missing customer id is left for the validator to refuse.
    private static async Task<Ok<OrderSummaryPageResponse>> GetCustomerOrdersAsync(
        [FromQuery(Name = CustomerIdParameter)] string? customerId,
        [FromQuery(Name = PageParameter)] string? page,
        [FromQuery(Name = PageSizeParameter)] string? pageSize,
        IQueryBus queryBus,
        CancellationToken cancellationToken)
    {
        var format = new RequestFormat();
        var query = new GetCustomerOrdersQuery(
            format.ToGuid(customerId, CustomerIdParameter, MalformedCustomerId),
            format.ToInt(page, PageParameter, MalformedPage, GetCustomerOrdersQueryValidator.FirstPage),
            format.ToInt(pageSize, PageSizeParameter, MalformedPageSize, GetCustomerOrdersQueryValidator.DefaultPageSize));
        format.ThrowIfInvalid();

        var result = await queryBus.QueryAsync<GetCustomerOrdersQuery, OrderSummaryPageDTO>(query, cancellationToken);

        return TypedResults.Ok(OrderSummaryPageResponse.From(result));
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
