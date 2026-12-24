using Framework.Domain.Entities;
using Ordering.Domain.Models.Orders.Creation;
using Ordering.Domain.Models.Orders.DomainEvents;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.Exception;
using Ordering.Domain.Models.Orders.States;
using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.Domain.Models.Orders.Entities
{
    public sealed class Order : AggregateRoot<OrderId>
    {
        private Order()
        {
        }

        private Order(OrderId id,CustomerId customerId,Address shippingAddress,Address billingAddress,
                      DateTimeOffset createdAt,IEnumerable<OrderItem> items) : base(id)
        {
            this.CustomerId = customerId;
            this.ShippingAddress = shippingAddress;
            this.BillingAddress = billingAddress;
            this.CreatedAt = createdAt;
            this.Status = OrderStatus.Pending;
            this._items.AddRange(items);
            this.TotalAmount = SumItemsTotal(_items);
        }

        /// <summary>
        /// مشتری
        /// </summary>
        public CustomerId CustomerId { get; private set; }

        /// <summary>
        /// وضعیت سفارش
        /// </summary>
        public OrderStatus Status { get; private set; }

        /// <summary>
        /// آدرس ارسال سفارش
        /// </summary>
        public Address ShippingAddress { get; private set; }

        /// <summary>
        /// آدرس ارسال صورت حساب
        /// </summary>
        public Address BillingAddress { get; private set; }

        /// <summary>
        /// تاریخ و ساعت ایجاد سفارش
        /// </summary>
        public DateTimeOffset CreatedAt { get; private set; }

        /// <summary>
        /// مبلغ کل سفارش
        /// </summary>
        public Money TotalAmount { get; private set; }

        /// <summary>
        /// ایتم های سفارش
        /// </summary>
        public IReadOnlyCollection<OrderItem> Items => _items.AsReadOnly();
        private readonly List<OrderItem> _items = new();

        /// <summary>
        /// نسخه Aggregate برای Optimistic concurrency (Concurrency token در EF).
        /// </summary>
        public long Version { get; private set; }

        /// <summary>
        /// Longest closure reason, counted after trimming (ADR-0011 Amendment 4). The column has the same length.
        /// </summary>
        public const int MaxClosureReasonLength = 500;

        /// <summary>
        /// دلیل لغو یا رد سفارش؛ نوع آن از <see cref="Status"/> معلوم است. فقط در گذار واقعی به Cancelled یا Rejected ثبت می‌شود
        /// (ADR-0011 Amendment 4).
        /// </summary>
        public string? ClosureReason { get; private set; }

        private OrderState? _state;
        private OrderState State => _state ??= OrderState.From(Status);

        #region Behavior
        public static Order Create(CustomerId customerId,
                                   Address shippingAddress,
                                   Address? billingAddress,
                                   IEnumerable<OrderItemInput> items,
                                   DateTimeOffset createdAt)
        {
            ArgumentNullException.ThrowIfNull(customerId);
            ArgumentNullException.ThrowIfNull(shippingAddress);
            ArgumentNullException.ThrowIfNull(items);

            var inputList = items.ToList();
            if (inputList.Count == 0)
                throw new DomainException("Order must contain at least one item.");

            // Invariant: at most one line per product + variant. A repeated line in one creation request is a caller
            // error and is rejected (FR-018); AddItem on an existing order merges instead (same invariant, different input policy).
            var hasDuplicateLine = inputList
                    .GroupBy(x => (x.ProductId, x.ProductVariantId))
                    .Any(g => g.Count() > 1);
            if (hasDuplicateLine)
                throw new DomainException("Order cannot contain the same product variant more than once.");

            var orderItems = inputList
                    .Select(x => OrderItem.Create(
                        x.ProductId,
                        x.ProductVariantId,
                        x.ProductName,
                        x.Sku,
                        x.UnitPrice,
                        x.Quantity))
                    .ToList();

            EnsureSingleCurrency(orderItems);

            // Billing must be a separate instance from Shipping (EF owned types cannot share an instance).
            var effectiveBillingAddress = billingAddress is null || ReferenceEquals(billingAddress, shippingAddress)
                    ? shippingAddress.Copy()
                    : billingAddress;

            var order = new Order(
                    OrderId.New(),
                    customerId,
                    shippingAddress,
                    effectiveBillingAddress,
                    createdAt,
                    orderItems);

            order.RaiseDomainEvent(new OrderPlacedDomainEvent(
                        order.Id,
                        order.CustomerId,
                        order.TotalAmount));

            return order;
        }

        public void AddItem(OrderItemInput itemInput)
        {
            ArgumentNullException.ThrowIfNull(itemInput);
            // The current state decides whether the order may be modified; only Pending calls back into AddItemCore.
            State.AddItem(this, itemInput);
        }

        internal void AddItemCore(OrderItemInput itemInput)
        {
            EnsureCurrencyMatchesExistingItems(itemInput.UnitPrice.Currency);

            var existingItem = _items
                    .FirstOrDefault(x => x.ProductId == itemInput.ProductId &&
                                         x.ProductVariantId == itemInput.ProductVariantId);

            if (existingItem is not null)
            {
                existingItem.IncreaseQuantity(itemInput.Quantity);
            }
            else
            {
                var newItem = OrderItem.Create(
                                    itemInput.ProductId,
                                    itemInput.ProductVariantId,
                                    itemInput.ProductName,
                                    itemInput.Sku,
                                    itemInput.UnitPrice,
                                    itemInput.Quantity);

                _items.Add(newItem);
            }
            this.TotalAmount = SumItemsTotal(_items);
        }

        public void Confirm()
        {
            var previousStatus = Status;
            State.Confirm(this);
            if (Status != previousStatus && Status == OrderStatus.Confirmed)
                RaiseDomainEvent(new OrderConfirmedDomainEvent(Id, CustomerId));
        }

        public void Cancel(string? reason = null)
        {
            var closureReason = NormalizeClosureReason(reason);
            var previousStatus = Status;
            State.Cancel(this, closureReason);
            if (Status != previousStatus && Status == OrderStatus.Cancelled)
            {
                // Only a real transition records the reason: a repeated cancel keeps the first one (Amendment 3).
                ClosureReason = closureReason;
                RaiseDomainEvent(new OrderCancelledDomainEvent(Id, CustomerId, closureReason));
            }
        }

        public void Reject(string? reason = null)
        {
            var closureReason = NormalizeClosureReason(reason);
            var previousStatus = Status;
            State.Reject(this, closureReason);
            if (Status != previousStatus && Status == OrderStatus.Rejected)
            {
                ClosureReason = closureReason;
                RaiseDomainEvent(new OrderRejectedDomainEvent(Id, CustomerId, closureReason));
            }
        }

        internal void SetState(OrderState newState)
        {
            ArgumentNullException.ThrowIfNull(newState);
            this._state = newState;
            this.Status = newState.Status;
        }

        private static Money SumItemsTotal(IReadOnlyList<OrderItem> items)
        {
            var itemList = items.ToList();

            if (items.Count == 0)
                throw new DomainException("Order must contain at least one item.");

            return itemList
                .Select(item => item.TotalPrice)
                .Aggregate((total, next) => total.Add(next));
        }
        #endregion Behavior

        #region BusinessRules
        /// <summary>
        /// Trimmed; empty or only whitespace means no reason. Checked before the state, so a caller without a validator (the
        /// saga's Reject) is held to the same limit as the cancel endpoint (ADR-0011 Amendment 4).
        /// </summary>
        private static string? NormalizeClosureReason(string? reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
                return null;

            var trimmed = reason.Trim();
            if (trimmed.Length > MaxClosureReasonLength)
                throw new DomainException($"Closure reason must be at most {MaxClosureReasonLength} characters.");

            return trimmed;
        }

        private static void EnsureSingleCurrency(IEnumerable<OrderItem> items)
        {
            var itemList = items.ToList();
            if (itemList.Count <= 1)
                return;

            var expectedCurrency = itemList[0].UnitPrice.Currency;

            if (itemList.Skip(1).Any(item =>
                    !string.Equals(item.UnitPrice.Currency, expectedCurrency, StringComparison.OrdinalIgnoreCase)))
            {
                throw new DomainException("All order items must have the same currency.");
            }
        }

        private void EnsureCurrencyMatchesExistingItems(string currency)
        {
            if (_items.Count == 0)
                return;

            var expectedCurrency = _items[0].UnitPrice.Currency;
            if (!string.Equals(currency, expectedCurrency, StringComparison.OrdinalIgnoreCase))
                throw new DomainException("New item currency must match the existing order currency.");
        }

        #endregion BusinessRules
    }
}
