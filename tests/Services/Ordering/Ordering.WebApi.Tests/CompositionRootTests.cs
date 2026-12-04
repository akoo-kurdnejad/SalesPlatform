using FluentValidation;
using Framework.Application.Autofac;
using Framework.Application.Commands;
using Framework.Application.Persistence;
using Framework.Application.Validation;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.Domain.Models.Orders.Repository;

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
        new(Guid.Empty,
            new PlaceOrderAddressDTO("Iran", null, "Tehran", "Valiasr St.", "1234567890"),
            null,
            []);

    [Fact]
    public void PlaceOrder_handler_resolves_and_is_wrapped_by_the_framework_validation_decorator()
    {
        using var scope = _factory.Services.CreateScope();

        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<PlaceOrderCommand, Guid>>();

        Assert.IsType<ValidationCommandHandlerDecorator<PlaceOrderCommand, Guid>>(handler);
    }

    [Fact]
    public void Validation_decorator_is_applied_exactly_once()
    {
        // Registering the CQRS plumbing twice (e.g. a service module and CqrsModule both adding the decorator)
        // would wrap the handler in two decorators and run every validator twice.
        using var scope = _factory.Services.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<PlaceOrderCommand, Guid>>();

        var inner = typeof(ValidationCommandHandlerDecorator<PlaceOrderCommand, Guid>)
            .GetField("_inner", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(handler);

        Assert.IsType<PlaceOrderCommandHandler>(inner);
    }

    [Fact]
    public void CommandBus_resolves_from_the_real_container()
    {
        using var scope = _factory.Services.CreateScope();

        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();

        Assert.IsType<AutofacCommandBus>(bus);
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
