using Framework.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Ordering.DataAccess.Messaging;
using System.Text.Json;

namespace Ordering.DataAccess.Interceptors
{
    internal sealed class OutboxDomainEventInterceptor : SaveChangesInterceptor
    {
        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context is not null)
                AddDomainEventsToOutbox(eventData.Context);

            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            if (eventData.Context is not null)
                AddDomainEventsToOutbox(eventData.Context);
            return result;
        }

        private void AddDomainEventsToOutbox(DbContext context)
        {
            var aggregates = context.ChangeTracker
                    .Entries()
                    .Where(e => e.Entity is IAggregateRoot aggregate && aggregate.DomainEvents.Count > 0)
                    .Select(e => (IAggregateRoot)e.Entity)
                    .ToList();

            if (aggregates.Count == 0)
                return;

            var domainEvents = aggregates
                    .SelectMany(a => a.DomainEvents)
                    .ToList();

            // پاک کردن رویدادها از Aggregateها تا دوبار پردازش نشوند
            foreach (var aggregate in aggregates)
                aggregate.ClearDomainEvents();

            var outboxSet = context.Set<OutboxMessage>();

            foreach (var domainEvent in domainEvents)
            {
                var clrType = domainEvent.GetType();

                // FullName (namespace + type), not AssemblyQualifiedName: the latter embeds the assembly
                // version, so every rebuild with a new version would make stored messages unresolvable.
                var eventType = clrType.FullName ?? clrType.Name;

                var payload = JsonSerializer.Serialize(domainEvent, clrType, SerializerOptions);

                // Outbox Id = the event's own EventId, so consumers can deduplicate (Inbox) on a stable key
                // and the timestamp reflects when the event happened, not when it was saved.
                var outboxMessage = new OutboxMessage(
                        Id: domainEvent.EventId,
                        EventType: eventType,
                        Payload: payload,
                        OccurredOnUtc: domainEvent.OccurredOnUtc);

                outboxSet.Add(outboxMessage);
            }
        }
    }
}
