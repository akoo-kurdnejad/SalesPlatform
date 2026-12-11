using FluentValidation;
using Framework.Application.Commands;
using Framework.Application.Idempotency;
using Microsoft.Extensions.DependencyInjection;
using Ordering.ApplicationService.Features.Orders.Commands;
using static Ordering.IntegrationTests.Idempotency.IdempotencyTestData;

namespace Ordering.IntegrationTests.Idempotency;

/// <summary>
/// PlaceOrder with an idempotency key through <see cref="ICommandBus"/> and the real container, without HTTP.
/// Every dispatch runs in a scope of its own, like a separate request.
/// </summary>
public class IdempotentPlaceOrderBusTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private async Task<(Guid OrderId, bool WasReplayed)> DispatchAsync(PlaceOrderCommand command)
    {
        using var scope = Factory.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();

        var id = await bus.DispatchAsync<PlaceOrderCommand, Guid>(command);

        return (id, scope.ServiceProvider.GetRequiredService<IdempotencyContext>().WasReplayed);
    }

    [Fact]
    public async Task Repeating_the_same_command_with_the_same_key_returns_the_first_order()
    {
        var command = Command("retry-key", Guid.NewGuid());

        var first = await DispatchAsync(command);
        var second = await DispatchAsync(command with { });

        Assert.False(first.WasReplayed);
        Assert.True(second.WasReplayed);
        Assert.Equal(first.OrderId, second.OrderId);
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
    }

    [Fact]
    public async Task Same_key_with_a_different_command_is_rejected_and_the_first_order_is_kept()
    {
        var customerId = Guid.NewGuid();
        var first = await DispatchAsync(Command("reused-key", customerId, unitPrice: 100m));

        var ex = await Assert.ThrowsAsync<IdempotencyKeyReusedException>(
            () => DispatchAsync(Command("reused-key", customerId, unitPrice: 200m)));

        Assert.Equal(customerId, ex.Scope);
        Assert.Equal("reused-key", ex.Key);
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
        Assert.Equal(first.OrderId, Assert.Single(await RecordsAsync(Factory)).ResultId.Value);
    }

    [Fact]
    public async Task Two_customers_may_use_the_same_key()
    {
        // FR-005: the key is unique per customer, not globally.
        var a = await DispatchAsync(Command("shared-key", Guid.NewGuid()));
        var b = await DispatchAsync(Command("shared-key", Guid.NewGuid()));

        Assert.NotEqual(a.OrderId, b.OrderId);
        Assert.False(b.WasReplayed);
        Assert.Equal(new RowCounts(2, 2, 2), await CountRowsAsync(Factory));
    }

    [Fact]
    public async Task Invalid_command_leaves_no_record_so_the_key_can_be_used_after_fixing_it()
    {
        // FR-009: a rejected request does not consume the key.
        var valid = Command("fix-and-retry", Guid.NewGuid());

        await Assert.ThrowsAsync<ValidationException>(() => DispatchAsync(valid with { Items = [] }));
        Assert.Equal(new RowCounts(0, 0, 0), await CountRowsAsync(Factory));

        var retried = await DispatchAsync(valid);
        Assert.False(retried.WasReplayed);
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
    }
}
