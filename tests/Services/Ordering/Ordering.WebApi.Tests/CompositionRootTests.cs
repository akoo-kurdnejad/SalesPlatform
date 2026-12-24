using FluentValidation;
using Framework.Application.Autofac;
using Framework.Application.Commands;
using Framework.Application.Idempotency;
using Framework.Application.Persistence;
using Framework.Application.Queries;
using Framework.Application.Validation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.ApplicationService.Features.Orders.Queries;
using Ordering.DataAccess.Queries;
using Ordering.Domain.Models.Orders.Repository;
using Ordering.WebApi.ErrorHandling;

namespace Ordering.WebApi.Tests;

/// <summary>
/// Boots the real host (Autofac modules + EF registration) without touching a database,
/// to catch missing/duplicate registrations before they surface as 500s.
/// </summary>
public class CompositionRootTests : IClassFixture<CompositionRootTests.OrderingApiFactory>
{
    private readonly OrderingApiFactory _factory;

    public CompositionRootTests(OrderingApiFactory factory) => _factory = factory;

    private static PlaceOrderCommand InvalidPlaceOrder() =>
        new("composition-root",
            Guid.Empty,
            new PlaceOrderAddressDTO("Iran", null, "Tehran", "Valiasr St.", "1234567890"),
            null,
            []);

    [Fact]
    public void PlaceOrder_handler_chain_is_validation_then_idempotency_then_the_handler()
    {
        // ADR-0013: an invalid command never reaches the key lookup, and the key is checked before the handler runs.
        using var scope = _factory.Services.CreateScope();

        var chain = HandlerChain(scope.ServiceProvider.GetRequiredService<ICommandHandler<PlaceOrderCommand, Guid>>());

        Assert.Equal(
            [
                typeof(ValidationCommandHandlerDecorator<PlaceOrderCommand, Guid>),
                typeof(IdempotentCommandHandlerDecorator<PlaceOrderCommand, Guid>),
                typeof(PlaceOrderCommandHandler)
            ],
            chain.Select(h => h.GetType()));
    }

    [Fact]
    public void Validation_decorator_is_applied_exactly_once()
    {
        // Registering the CQRS plumbing twice (e.g. a service module and CqrsModule both adding the decorator)
        // would wrap the handler in two decorators and run every validator twice.
        using var scope = _factory.Services.CreateScope();

        var chain = HandlerChain(scope.ServiceProvider.GetRequiredService<ICommandHandler<PlaceOrderCommand, Guid>>());

        Assert.Single(chain, h => h is ValidationCommandHandlerDecorator<PlaceOrderCommand, Guid>);
    }

    [Fact]
    public void Idempotency_decorator_is_applied_exactly_once()
    {
        // Two idempotency decorators would look the key up twice and the inner one would start a second pending
        // record in the same scope (IdempotencyContext.Begin throws).
        using var scope = _factory.Services.CreateScope();

        var chain = HandlerChain(scope.ServiceProvider.GetRequiredService<ICommandHandler<PlaceOrderCommand, Guid>>());

        Assert.Single(chain, h => h is IdempotentCommandHandlerDecorator<PlaceOrderCommand, Guid>);
    }

    [Fact]
    public void Idempotency_services_resolve_from_the_real_container()
    {
        using var scope = _factory.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IIdempotencyStore>());

        // One context per scope (request): the decorator and the unit of work must see the same instance.
        Assert.Same(
            scope.ServiceProvider.GetRequiredService<IdempotencyContext>(),
            scope.ServiceProvider.GetRequiredService<IdempotencyContext>());
        using var other = _factory.Services.CreateScope();
        Assert.NotSame(
            scope.ServiceProvider.GetRequiredService<IdempotencyContext>(),
            other.ServiceProvider.GetRequiredService<IdempotencyContext>());
    }

    [Fact]
    public void Exception_handlers_resolve_in_order_with_the_catch_all_last()
    {
        // ASP.NET Core asks the handlers in registration order and stops at the first that handles the exception;
        // a catch-all anywhere but last would turn every later category into a 500 (ADR-0017).
        using var scope = _factory.Services.CreateScope();

        var handlers = scope.ServiceProvider.GetServices<IExceptionHandler>().Select(h => h.GetType()).ToList();

        Assert.Equal(
            [
                typeof(ValidationExceptionHandler),
                typeof(BadRequestExceptionHandler),
                typeof(IdempotencyKeyReusedExceptionHandler),
                typeof(DomainExceptionHandler),
                typeof(ConcurrencyExceptionHandler),
                typeof(OrderNotFoundExceptionHandler),
                typeof(OrderVersionMismatchExceptionHandler),
                typeof(UnhandledExceptionHandler)
            ],
            handlers);
    }

    /// <summary>The handler and every decorator around it, outermost first, followed through their <c>_inner</c> fields.</summary>
    private static List<object> HandlerChain(object handler)
    {
        var chain = new List<object>();
        for (object? current = handler; current is not null && chain.Count < 10;)
        {
            chain.Add(current);
            current = current.GetType()
                .GetField("_inner", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.GetValue(current);
        }

        return chain;
    }

    [Fact]
    public void CommandBus_resolves_from_the_real_container()
    {
        using var scope = _factory.Services.CreateScope();

        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();

        Assert.IsType<AutofacCommandBus>(bus);
    }

    [Fact]
    public void QueryBus_resolves_from_the_real_container()
    {
        using var scope = _factory.Services.CreateScope();

        Assert.IsType<AutofacQueryBus>(scope.ServiceProvider.GetRequiredService<IQueryBus>());
    }

    [Fact]
    public void GetOrderById_handler_chain_is_validation_then_the_handler()
    {
        // The handler is registered by the DataAccess module and the decorator by CqrsModule: both must meet, exactly once.
        using var scope = _factory.Services.CreateScope();

        var chain = HandlerChain(scope.ServiceProvider.GetRequiredService<IQueryHandler<GetOrderByIdQuery, OrderDetailsDTO>>());

        Assert.Equal(
            [typeof(ValidationQueryHandlerDecorator<GetOrderByIdQuery, OrderDetailsDTO>), typeof(GetOrderByIdQueryHandler)],
            chain.Select(h => h.GetType()));
    }

    [Fact]
    public void CancelOrder_handler_chain_is_validation_then_the_handler_without_idempotency()
    {
        // A cancel is not an IIdempotentCommand: repeating it is safe because the state itself makes it a no-op (R9).
        using var scope = _factory.Services.CreateScope();

        var chain = HandlerChain(scope.ServiceProvider.GetRequiredService<ICommandHandler<CancelOrderCommand, OrderLifecycleResultDTO>>());

        Assert.Equal(
            [typeof(ValidationCommandHandlerDecorator<CancelOrderCommand, OrderLifecycleResultDTO>), typeof(CancelOrderCommandHandler)],
            chain.Select(h => h.GetType()));
    }

    [Fact]
    public void ConfirmOrder_handler_chain_is_validation_then_the_handler_without_idempotency()
    {
        using var scope = _factory.Services.CreateScope();

        var chain = HandlerChain(scope.ServiceProvider.GetRequiredService<ICommandHandler<ConfirmOrderCommand, OrderLifecycleResultDTO>>());

        Assert.Equal(
            [typeof(ValidationCommandHandlerDecorator<ConfirmOrderCommand, OrderLifecycleResultDTO>), typeof(ConfirmOrderCommandHandler)],
            chain.Select(h => h.GetType()));
    }

    [Fact]
    public void GetCustomerOrders_handler_chain_is_validation_then_the_handler()
    {
        using var scope = _factory.Services.CreateScope();

        var chain = HandlerChain(scope.ServiceProvider.GetRequiredService<IQueryHandler<GetCustomerOrdersQuery, OrderSummaryPageDTO>>());

        Assert.Equal(
            [typeof(ValidationQueryHandlerDecorator<GetCustomerOrdersQuery, OrderSummaryPageDTO>), typeof(GetCustomerOrdersQueryHandler)],
            chain.Select(h => h.GetType()));
    }

    [Fact]
    public async Task Invalid_PlaceOrder_dispatched_through_the_bus_is_rejected_by_validation()
    {
        using var scope = _factory.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();

        var ex = await Assert.ThrowsAsync<ValidationException>(
            () => bus.DispatchAsync<PlaceOrderCommand, Guid>(InvalidPlaceOrder()));

        Assert.Contains(ex.Errors, e => e.PropertyName == nameof(PlaceOrderCommand.CustomerId));
        Assert.Contains(ex.Errors, e => e.PropertyName == nameof(PlaceOrderCommand.Items));
    }

    [Fact]
    public void Persistence_services_resolve()
    {
        using var scope = _factory.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IOrderRepository>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public async Task Invalid_PlaceOrder_is_rejected_by_validation_before_reaching_the_database()
    {
        using var scope = _factory.Services.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<PlaceOrderCommand, Guid>>();

        await Assert.ThrowsAsync<ValidationException>(() => handler.HandleAsync(InvalidPlaceOrder()));
    }

    public sealed class OrderingApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.UseEnvironment("Testing");   // no user-secrets, no startup migrations
    }
}
