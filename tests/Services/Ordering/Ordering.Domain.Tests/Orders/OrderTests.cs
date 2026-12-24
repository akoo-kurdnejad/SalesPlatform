using Framework.Domain.Entities;
using Framework.Domain.Events;
using Ordering.Domain.Models.Orders.DomainEvents;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.Exception;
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
    public void Create_with_same_product_and_variant_twice_throws()
    {
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();

        // Create rejects duplicates (FR-018: a repeated line in one request is a caller error), whereas AddItem on an
        // existing order merges. Both keep the invariant "at most one line per product + variant".
        var ex = Assert.Throws<OrderingDomainException>(() =>
            OrderMother.PendingOrder(
                OrderMother.Item(quantity: 1, productId: productId, variantId: variantId),
                OrderMother.Item(quantity: 2, productId: productId, variantId: variantId)));
        Assert.Contains("same product variant", ex.Message);
    }

    [Fact]
    public void Create_with_same_product_in_different_variants_creates_separate_lines()
    {
        var productId = Guid.NewGuid();

        var order = OrderMother.PendingOrder(
            OrderMother.Item(productId: productId, variantId: Guid.NewGuid()),
            OrderMother.Item(productId: productId, variantId: Guid.NewGuid()));

        Assert.Equal(2, order.Items.Count);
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
    public void Confirming_a_confirmed_order_again_is_a_no_op_without_a_second_event()
    {
        // ADR-0011 Amendment 3: a repeated confirm succeeds and changes nothing.
        var order = OrderMother.PendingOrder();
        order.Confirm();

        order.Confirm();

        Assert.Equal(OrderStatus.Confirmed, order.Status);
        Assert.Single(((IAggregateRoot)order).DomainEvents.OfType<OrderConfirmedDomainEvent>());
    }

    [Fact]
    public void Confirming_a_loaded_confirmed_order_raises_no_event()
    {
        var order = OrderMother.Materialized(OrderStatus.Confirmed);

        order.Confirm();

        Assert.Equal(OrderStatus.Confirmed, order.Status);
        Assert.Empty(((IAggregateRoot)order).DomainEvents);
    }

    [Fact]
    public void Cancelling_a_cancelled_order_again_is_a_no_op_and_keeps_the_first_reason()
    {
        // ADR-0011 Amendment 3: a repeated cancel succeeds without a second event; the first reason stays on the order
        // (Amendment 4) and in its event.
        var order = OrderMother.PendingOrder();
        order.Cancel("first reason");

        order.Cancel("second reason");

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal("first reason", order.ClosureReason);
        var cancelled = Assert.Single(((IAggregateRoot)order).DomainEvents.OfType<OrderCancelledDomainEvent>());
        Assert.Equal("first reason", cancelled.reason);
    }

    [Fact]
    public void Cancelling_a_loaded_cancelled_order_raises_no_event()
    {
        var order = OrderMother.Materialized(OrderStatus.Cancelled);

        order.Cancel("again");

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Empty(((IAggregateRoot)order).DomainEvents);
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
    public void New_order_starts_at_version_zero_until_persisted()
    {
        var order = OrderMother.PendingOrder();

        Assert.Equal(0, order.Version);
    }
}

/// <summary>
/// The reason of a cancel or a reject is kept on the order (ADR-0011 Amendment 4): normalised and capped by the aggregate
/// itself, so a caller without a validator (the saga's Reject) is held to the same rule.
/// </summary>
public class OrderClosureReasonTests
{
    private static IEnumerable<IDomainEvent> Events(Order order) => ((IAggregateRoot)order).DomainEvents;

    [Fact]
    public void New_order_has_no_closure_reason()
    {
        Assert.Null(OrderMother.PendingOrder().ClosureReason);
    }

    [Fact]
    public void Limit_is_500_characters()
    {
        Assert.Equal(500, Order.MaxClosureReasonLength);
    }

    [Theory]
    [InlineData("customer request", "customer request")]
    [InlineData("  Wrong size \t\n", "Wrong size")]
    [InlineData("", null)]
    [InlineData("   \t ", null)]
    [InlineData(null, null)]
    public void Cancel_stores_the_trimmed_reason_and_blank_means_none(string? reason, string? stored)
    {
        var order = OrderMother.PendingOrder();

        order.Cancel(reason);

        Assert.Equal(stored, order.ClosureReason);
        Assert.Equal(stored, Assert.Single(Events(order).OfType<OrderCancelledDomainEvent>()).reason);
    }

    [Theory]
    [InlineData("out of stock", "out of stock")]
    [InlineData("  payment declined  ", "payment declined")]
    [InlineData(" ", null)]
    [InlineData(null, null)]
    public void Reject_stores_the_trimmed_reason_and_blank_means_none(string? reason, string? stored)
    {
        var order = OrderMother.PendingOrder();

        order.Reject(reason);

        Assert.Equal(stored, order.ClosureReason);
        Assert.Equal(stored, Assert.Single(Events(order).OfType<OrderRejectedDomainEvent>()).Reason);
    }

    [Fact]
    public void Cancelling_a_confirmed_order_stores_the_reason()
    {
        var order = OrderMother.Materialized(OrderStatus.Confirmed);

        order.Cancel("changed my mind");

        Assert.Equal("changed my mind", order.ClosureReason);
    }

    [Fact]
    public void Reason_of_exactly_500_characters_after_trimming_is_kept()
    {
        var reason = new string('a', 500);
        var order = OrderMother.PendingOrder();

        order.Cancel("  " + reason + "  ");

        Assert.Equal(reason, order.ClosureReason);
    }

    public static TheoryData<string> TooLong => new() { "cancel", "reject" };

    [Theory]
    [MemberData(nameof(TooLong))]
    public void Reason_longer_than_500_characters_is_refused_and_changes_nothing(string operation)
    {
        var order = OrderMother.PendingOrder();
        ((IAggregateRoot)order).ClearDomainEvents();
        var reason = new string('a', 501);

        var ex = Assert.Throws<OrderingDomainException>(() =>
        {
            if (operation == "cancel") order.Cancel(reason);
            else order.Reject(reason);
        });

        Assert.Contains("500", ex.Message);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Null(order.ClosureReason);
        Assert.Empty(Events(order));
    }

    [Fact]
    public void Repeated_cancel_keeps_the_first_reason_also_when_the_first_had_none()
    {
        var order = OrderMother.PendingOrder();
        order.Cancel();

        order.Cancel("later reason");

        Assert.Null(order.ClosureReason);
        Assert.Single(Events(order).OfType<OrderCancelledDomainEvent>());
    }

    [Fact]
    public void Repeated_cancel_of_a_loaded_order_keeps_the_stored_reason()
    {
        var order = OrderMother.Materialized(OrderStatus.Pending);
        order.Cancel("first");
        ((IAggregateRoot)order).ClearDomainEvents();   // as after the save

        order.Cancel("second");

        Assert.Equal("first", order.ClosureReason);
        Assert.Empty(Events(order));
    }

    [Fact]
    public void Refused_transition_stores_no_reason()
    {
        var order = OrderMother.Materialized(OrderStatus.Shipped);

        Assert.Throws<OrderingDomainException>(() => order.Cancel("too late"));

        Assert.Null(order.ClosureReason);
    }

    [Fact]
    public void Confirming_stores_no_reason()
    {
        var order = OrderMother.PendingOrder();

        order.Confirm();

        Assert.Null(order.ClosureReason);
    }
}

/// <summary>
/// The state object is derived lazily from the persisted <see cref="OrderStatus"/>, so an order loaded by any path
/// (repository, query, NoTracking) behaves according to its status without anyone restoring it.
/// </summary>
public class MaterializedOrderStateTests
{
    public enum Operation { AddItem, Confirm, Cancel, Reject }

    public static TheoryData<OrderStatus, Operation, OrderStatus?> Transitions => new()
    {
        // status            operation             resulting status (null = not allowed)
        { OrderStatus.Pending,   Operation.AddItem, OrderStatus.Pending },
        { OrderStatus.Pending,   Operation.Confirm, OrderStatus.Confirmed },
        { OrderStatus.Pending,   Operation.Cancel,  OrderStatus.Cancelled },
        { OrderStatus.Pending,   Operation.Reject,  OrderStatus.Rejected },

        { OrderStatus.Confirmed, Operation.AddItem, null },
        { OrderStatus.Confirmed, Operation.Confirm, OrderStatus.Confirmed },   // no-op (ADR-0011 Amendment 3)
        { OrderStatus.Confirmed, Operation.Cancel,  OrderStatus.Cancelled },
        { OrderStatus.Confirmed, Operation.Reject,  null },

        { OrderStatus.Shipped,   Operation.AddItem, null },
        { OrderStatus.Shipped,   Operation.Confirm, null },
        { OrderStatus.Shipped,   Operation.Cancel,  null },
        { OrderStatus.Shipped,   Operation.Reject,  null },

        { OrderStatus.Completed, Operation.AddItem, null },
        { OrderStatus.Completed, Operation.Confirm, null },
        { OrderStatus.Completed, Operation.Cancel,  null },
        { OrderStatus.Completed, Operation.Reject,  null },

        { OrderStatus.Cancelled, Operation.AddItem, null },
        { OrderStatus.Cancelled, Operation.Confirm, null },
        { OrderStatus.Cancelled, Operation.Cancel,  OrderStatus.Cancelled },   // no-op (ADR-0011 Amendment 3)
        { OrderStatus.Cancelled, Operation.Reject,  null },

        { OrderStatus.Rejected,  Operation.AddItem, null },
        { OrderStatus.Rejected,  Operation.Confirm, null },
        { OrderStatus.Rejected,  Operation.Cancel,  null },
        { OrderStatus.Rejected,  Operation.Reject,  null },
    };

    [Theory]
    [MemberData(nameof(Transitions))]
    public void Loaded_order_behaves_according_to_its_persisted_status(OrderStatus persisted, Operation operation, OrderStatus? expected)
    {
        var order = OrderMother.Materialized(persisted);

        void Act()
        {
            switch (operation)
            {
                case Operation.AddItem: order.AddItem(OrderMother.Item()); break;
                case Operation.Confirm: order.Confirm(); break;
                case Operation.Cancel: order.Cancel("test"); break;
                case Operation.Reject: order.Reject("test"); break;
            }
        }

        if (expected is null)
        {
            Assert.Throws<OrderingDomainException>(Act);
            Assert.Equal(persisted, order.Status);
        }
        else
        {
            Act();
            Assert.Equal(expected, order.Status);
        }
    }

    [Theory]
    [InlineData(OrderStatus.StockReserved)]
    [InlineData(OrderStatus.AwaitingPayment)]
    [InlineData(OrderStatus.PaymentSuccess)]
    [InlineData(OrderStatus.PaymentFailed)]
    [InlineData(OrderStatus.StockFailed)]
    public void Saga_statuses_without_a_state_load_fine_but_reject_behaviour(OrderStatus persisted)
    {
        // Loading must not throw (read paths keep working); only behaviour needs a state class (phase 4).
        var order = OrderMother.Materialized(persisted);
        Assert.Equal(persisted, order.Status);

        // A status without a state class is a data/programming error, not a business-rule violation: it must not be a
        // DomainException, otherwise the API would answer 422 instead of 500 (ADR-0011 Amendment 2).
        var ex = Assert.Throws<UnsupportedOrderStatusException>(() => order.Cancel());
        Assert.Equal(persisted, ex.Status);
        Assert.Contains("Unsupported order status", ex.Message);
        Assert.IsNotAssignableFrom<Framework.Domain.Exceptions.DomainException>(ex);
    }

    [Fact]
    public void State_follows_status_across_transitions_after_loading()
    {
        var order = OrderMother.Materialized(OrderStatus.Pending);

        order.Confirm();
        order.Cancel();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Throws<OrderingDomainException>(() => order.Confirm());
    }
}
