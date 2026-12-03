using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Framework.Application.Commands;
using Ordering.ApplicationService.Common;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.DataAccess;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.Repository;
using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.WebApi.Tests;

/// <summary>
/// Runs only when ORDERING_TEST_CONNECTION points at a disposable PostgreSQL database
/// (it is dropped and re-created from the migrations). Example:
///   $env:ORDERING_TEST_CONNECTION="Host=localhost;Port=5433;Database=Ordering_DB_Tests;Username=postgres;Password=..."
/// </summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public const string EnvironmentVariable = "ORDERING_TEST_CONNECTION";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariable)))
            Skip = $"Set {EnvironmentVariable} to run PostgreSQL integration tests.";
    }
}

public class PostgresIntegrationTests : IClassFixture<PostgresIntegrationTests.PostgresApiFactory>
{
    private readonly PostgresApiFactory _factory;

    public PostgresIntegrationTests(PostgresApiFactory factory) => _factory = factory;

    [PostgresFact]
    public async Task PlaceOrder_persists_order_items_and_outbox_then_confirm_round_trips()
    {
        await _factory.ResetDatabaseAsync();

        Guid orderId;
        using (var scope = _factory.Services.CreateScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<PlaceOrderCommand, Guid>>();
            orderId = await handler.HandleAsync(new PlaceOrderCommand(
                Guid.NewGuid(),
                new PlaceOrderAddressDTO("Iran", null, "Tehran", "Valiasr St.", "1234567890"),
                null,
                [
                    new PlaceOrderItemDTO(Guid.NewGuid(), Guid.NewGuid(), "Keyboard", "kb-01", 1250.50m, "irr", 2),
                    new PlaceOrderItemDTO(Guid.NewGuid(), Guid.NewGuid(), "Mouse", "ms-01", 99.99m, "IRR", 1)
                ]));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
            var order = await repository.GetByIdAsync(new OrderId(orderId), default);

            Assert.NotNull(order);
            Assert.Equal(OrderStatus.Pending, order.Status);
            Assert.Equal(2, order.Items.Count);
            Assert.Equal(Money.Create(2600.99m, "IRR"), order.TotalAmount);   // numeric(18,2) round-trip
            Assert.Equal(order.ShippingAddress, order.BillingAddress);

            order.Confirm();
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            var order = await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(new OrderId(orderId), default);
            Assert.Equal(OrderStatus.Confirmed, order!.Status);

            var outbox = await db.Set<OutboxMessage>().OrderBy(m => m.OccurredOnUtc).ToListAsync();
            Assert.Equal(2, outbox.Count);
            Assert.EndsWith(nameof(Ordering.Domain.Models.Orders.DomainEvents.OrderPlacedDomainEvent), outbox[0].EventType);
            Assert.EndsWith(nameof(Ordering.Domain.Models.Orders.DomainEvents.OrderConfirmedDomainEvent), outbox[1].EventType);
            Assert.Contains(orderId.ToString(), outbox[0].Payload);   // jsonb accepted and stored
        }
    }

    public sealed class PostgresApiFactory : WebApplicationFactory<Program>
    {
        private static readonly string? ConnectionString =
            Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable);

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            if (ConnectionString is not null)
                builder.UseSetting("ConnectionStrings:OrderingDatabase", ConnectionString);
        }

        public async Task ResetDatabaseAsync()
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            if (!db.Database.GetDbConnection().Database.EndsWith("_Tests", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Refusing to drop a database whose name does not end with '_Tests'.");

            await db.Database.EnsureDeletedAsync();
            await db.Database.MigrateAsync();   // the real migration chain, from scratch
        }
    }
}
