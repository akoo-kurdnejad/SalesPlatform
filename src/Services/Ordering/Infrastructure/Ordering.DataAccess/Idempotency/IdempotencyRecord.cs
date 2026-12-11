using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.DataAccess.Idempotency
{
    /// <summary>
    /// The stored outcome of an idempotent command (data-model.md §4): which order a customer's key produced and the
    /// fingerprint of the command that produced it. A persistence record, not part of the Order aggregate.
    /// Inserted in the same <c>SaveChanges</c> as the order and never updated; deleted together with the order.
    /// </summary>
    internal sealed class IdempotencyRecord
    {
        public IdempotencyRecord(Guid customerId, string key, string fingerprint, OrderId resultId, DateTimeOffset createdAt)
        {
            CustomerId = customerId;
            Key = key;
            Fingerprint = fingerprint;
            ResultId = resultId;
            CreatedAt = createdAt;
        }

        public Guid CustomerId { get; private set; }

        public string Key { get; private set; }

        public string Fingerprint { get; private set; }

        /// <summary>The order the key produced. Typed as <see cref="OrderId"/> so EF can map the foreign key to <c>Orders.Id</c>.</summary>
        public OrderId ResultId { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }
    }
}
