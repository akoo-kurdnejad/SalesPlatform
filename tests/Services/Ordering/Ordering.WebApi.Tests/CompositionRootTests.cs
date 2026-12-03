using FluentValidation;
using Framework.Application.Commands;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Ordering.ApplicationService.Common;
using Ordering.ApplicationService.Decorators;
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

    [Fact]
    public void PlaceOrder_handler_resolves_and_is_wrapped_by_validation()
    {
        using var scope = _factory.Services.CreateScope();

        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<PlaceOrderCommand, Guid>>();

        Assert.IsType<ValidationCommandHandlerDecorator<PlaceOrderCommand, Guid>>(handler);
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

        var invalid = new PlaceOrderCommand(
            Guid.Empty,
            new PlaceOrderAddressDTO("Iran", null, "Tehran", "Valiasr St.", "1234567890"),
            null,
            []);

        await Assert.ThrowsAsync<ValidationException>(() => handler.HandleAsync(invalid));
    }

    public sealed class OrderingApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.UseEnvironment("Testing");   // no user-secrets, no startup migrations
    }
}
