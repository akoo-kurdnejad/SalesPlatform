using Framework.Domain.Entities;
using Ordering.Domain.Models.Orders.DomainEvents;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.ValueObjects;
using Ordering.Domain.Tests.TestData;
using OrderingDomainException = Ordering.Domain.Models.Orders.Exception.DomainException;

namespace Ordering.Domain.Tests.Orders;

public class OrderTests
{
    [Fact]
    public void Create_sets_pending_status_and_total()
    {
        var order = OrderMother.PendingOrder(
            OrderMother.Item(unitPrice: 100m, quantity: 2),
            OrderMother.Item(unitPrice: 50m, quantity: 1));

        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(2, order.Items.Count);
        Assert.Equal(Money.Create(250m, "IRR"), order.TotalAmount);
        Assert.Equal(OrderMother.Now, order.CreatedAt);
    }

    [Fact]
    public void Create_uses_shipping_address_when_billing_is_missing()
    {
        var order = OrderMother.PendingOrder();

        Assert.Equal(order.ShippingAddress, order.BillingAddress);
        // EF Core cannot map one instance to two owned navigations.
        Assert.NotSame(order.ShippingAddress, order.BillingAddress);
    }

    [Fact]
    public void Create_with_same_address_instance_for_both_uses_separate_instances()
    {
        var address = OrderMother.Address();

        var order = Order.Create(CustomerId.New(), address, address, [OrderMother.Item()], OrderMother.Now);

        Assert.NotSame(order.ShippingAddress, order.BillingAddress);
    }

    [Fact]
    public void Create_raises_OrderPlaced_event()
    {
        var order = OrderMother.PendingOrder(OrderMother.Item(unitPrice: 30m, quantity: 3));

        var placed = Assert.Single(((IAggregateRoot)order).DomainEvents.OfType<OrderPlacedDomainEvent>());
        Assert.Equal(order.Id, placed.OrderId);
        Assert.Equal(Money.Create(90m, "IRR"), placed.TotalAmount);
    }

    [Fact]
    public void Create_without_items_throws() =>
        Assert.Throws<OrderingDomainException>(() =>
            Order.Create(CustomerId.New(), OrderMother.Address(), null, [], OrderMother.Now));

    [Fact]
    public void Create_with_mixed_currencies_throws() =>
        Assert.Throws<OrderingDomainException>(() =>
            OrderMother.PendingOrder(
                OrderMother.Item(currency: "IRR"),
                OrderMother.Item(currency: "USD")));

    [Fact]
    public void AddItem_for_same_product_and_variant_merges_quantity()
    {
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var order = OrderMother.PendingOrder(OrderMother.Item(unitPrice: 10m, quantity: 1, productId: productId, variantId: variantId));

        order.AddItem(OrderMother.Item(unitPrice: 10m, quantity: 2, productId: productId, variantId: variantId));

        var item = Assert.Single(order.Items);
        Assert.Equal(3, item.Quantity.Value);
        Assert.Equal(Money.Create(30m, "IRR"), order.TotalAmount);
    }

    [Fact]
    public void AddItem_with_different_currency_throws()
    {
        var order = OrderMother.PendingOrder(OrderMother.Item(currency: "IRR"));

        Assert.Throws<OrderingDomainException>(() => order.AddItem(OrderMother.Item(currency: "USD")));
    }

    [Fact]
    public void Confirm_moves_pending_order_to_confirmed_and_raises_event()
    {
        var order = OrderMother.PendingOrder();

        order.Confirm();

        Assert.Equal(OrderStatus.Confirmed, order.Status);
        var confirmed = Assert.Single(((IAggregateRoot)order).DomainEvents.OfType<OrderConfirmedDomainEvent>());
        Assert.Equal(order.Id, confirmed.OrderId);
    }

    [Fact]
    public void Cancel_moves_pending_order_to_cancelled_and_raises_event()
    {
        var order = OrderMother.PendingOrder();

        order.Cancel("customer request");

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Single(((IAggregateRoot)order).DomainEvents.OfType<OrderCancelledDomainEvent>());
    }

    [Fact]
    public void Reject_moves_pending_order_to_rejected_and_raises_event()
    {
        var order = OrderMother.PendingOrder();

        order.Reject("out of stock");

        Assert.Equal(OrderStatus.Rejected, order.Status);
        Assert.Single(((IAggregateRoot)order).DomainEvents.OfType<OrderRejectedDomainEvent>());
    }

    [Fact]
    public void Confirmed_order_can_be_cancelled()
    {
        var order = OrderMother.PendingOrder();
        order.Confirm();

        order.Cancel();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public void Confirmed_order_cannot_be_confirmed_again()
    {
        var order = OrderMother.PendingOrder();
        order.Confirm();

        Assert.Throws<OrderingDomainException>(order.Confirm);
    }

    [Fact]
    public void Cancelled_order_cannot_be_confirmed()
    {
        var order = OrderMother.PendingOrder();
        order.Cancel();

        Assert.Throws<OrderingDomainException>(order.Confirm);
    }

    [Fact]
    public void Confirmed_order_cannot_receive_new_items()
    {
        var order = OrderMother.PendingOrder();
        order.Confirm();

        Assert.Throws<OrderingDomainException>(() => order.AddItem(OrderMother.Item()));
    }

    [Fact]
    public void RestoreState_continues_lifecycle_from_persisted_status()
    {
        var order = OrderMother.PendingOrder();
        order.Confirm();
        order.RestoreState(order.Status);   // what the repository does after loading

        order.Cancel();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
    }
}
