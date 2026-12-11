using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.DataAccess;
using Ordering.DataAccess.Idempotency;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.Creation;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.IntegrationTests.Idempotency;

/// <summary>Builders and row counts shared by the idempotency tests.</summary>
internal static class IdempotencyTestData
{
    public static PlaceOrderCommand Command(string key, Guid customerId, decimal unitPrice = 100m) =>
        new(key,
            customerId,
            new PlaceOrderAddressDTO("Iran", null, "Tehran", "Valiasr St.", "1234567890"),
            null,
            [new PlaceOrderItemDTO(
                Guid.Parse("11111111-1111-1111-1111-111111111111"),
                Guid.Parse("22222222-2222-2222-2222-222222222222"),
                "Keyboard", "kb-01", unitPrice, "IRR", 1)]);

    public static Order NewOrder() =>
        Order.Create(
            CustomerId.New(),
            Address.Create("Iran", null, "Tehran", "Valiasr St.", "1234567890"),
            null,
            [new OrderItemInput(ProductId.New(), ProductVariantId.New(), "Product", "sku-1", Money.Create(10m, "IRR"), Quantity.Create(1))],
            DateTimeOffset.UtcNow);

    /// <summary>Counts every row (the schema is emptied before each test), read in a scope of its own.</summary>
    public static async Task<RowCounts> CountRowsAsync(OrderingApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();

        return new RowCounts(
            await db.Orders.CountAsync(),
            await db.Set<OutboxMessage>().CountAsync(),
            await db.Set<IdempotencyRecord>().CountAsync());
    }

    public static async Task<List<IdempotencyRecord>> RecordsAsync(OrderingApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<OrderingDbContext>()
            .Set<IdempotencyRecord>().AsNoTracking().ToListAsync();
    }
}

internal readonly record struct RowCounts(int Orders, int OutboxMessages, int IdempotencyRecords);
