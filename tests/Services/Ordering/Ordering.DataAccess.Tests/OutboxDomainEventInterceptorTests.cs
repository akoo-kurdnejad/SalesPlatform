using Framework.Domain.Entities;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess.Ef;
using Ordering.DataAccess.Interceptors;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.Creation;
using Ordering.Domain.Models.Orders.DomainEvents;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.DataAccess.Tests;

public class OutboxDomainEventInterceptorTests
{
    [Fact]
    public void Domain_events_are_written_to_outbox_with_event_identity()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();

        var order = NewOrder();
        var placed = ((IAggregateRoot)order).DomainEvents.OfType<OrderPlacedDomainEvent>().Single();
        dbContext.Orders.Add(order);   // tracking only, no database round-trip

        new OutboxDomainEventInterceptor().SavingChanges(
            new DbContextEventData(null!, null!, dbContext),
            default);

        var outbox = dbContext.ChangeTracker.Entries<OutboxMessage>().Select(e => e.Entity).Single();
        Assert.Equal(placed.EventId, outbox.Id);
        Assert.Equal(placed.OccurredOnUtc, outbox.OccurredOnUtc);
        Assert.Equal(typeof(OrderPlacedDomainEvent).FullName, outbox.EventType);
        Assert.DoesNotContain("Version=", outbox.EventType);
        Assert.Empty(((IAggregateRoot)order).DomainEvents);
    }

    private static ServiceProvider BuildProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:OrderingDatabase"] = "Host=localhost;Database=unused;Username=unused"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddOrderingDataAccessEf(configuration);
        return services.BuildServiceProvider();
    }

    private static Order NewOrder() =>
        Order.Create(
            CustomerId.New(),
            Address.Create("Iran", null, "Tehran", "Valiasr St.", "1234567890"),
            billingAddress: null,
            [new OrderItemInput(ProductId.New(), ProductVariantId.New(), "Product", "SKU-1", Money.Create(10m, "IRR"), Quantity.Create(1))],
            DateTimeOffset.UtcNow);
}
