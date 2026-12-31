---
paths:
  - "src/Services/*/ApplicationCore/*.Domain/**"
  - "src/Framework/Framework.Domain/**"
---
# Domain rules

Why: [ADR-0004](../../docs/adr/0004-ddd-tactical-patterns.md), [ADR-0007](../../docs/adr/0007-dtos-never-enter-domain.md), [ADR-0011](../../docs/adr/0011-order-lifecycle-state-pattern.md). Time (`TimeProvider`) and DTO mapping: `application.md`. `Version`: `ef-core.md`.

## Building blocks (Framework.Domain, `FrameworkDomainLibrary`)
- `Entity<TId>`, `ValueObject` (`GetEqualityComponents`), `Id<T>`, `IBusinessRule`, `BusinessRuleGuard`, `BusinessRuleValidationException`, `DomainException`.
- `AggregateRoot<TId>`: `RaiseDomainEvent`, `IAggregateRoot.DomainEvents/ClearDomainEvents`, `SequenceNumber` (not persisted: it restarts from zero after a load, so do not rely on it for event order). It has **no `Version`**; `Order.Version` is defined in the Ordering domain.
- `IDomainEvent`/`DomainEvent`: `EventId`, `OccurredOnUtc`, `Version` (of the event, default 1; not the aggregate's), `SequenceNumber`.

## Aggregates and events
- Aggregates: private ctor for EF + private ctor with invariants + static `Create(...)` factory. Strongly-typed ids (`OrderId : Id<Guid>`).
- Invariant failures throw the service's `DomainException` (Ordering: `Ordering.Domain.Models.Orders.Exception.DomainException`). Reusable rules: `BusinessRuleGuard.Check(new SomeRule(...))` → `BusinessRuleValidationException`.
- An invariant holds in the aggregate even when a validator already reports it: `Order.Create` rejects a repeated product + variant itself. `AddItem` on an existing order merges that line instead.
- Domain events are `record`s deriving from `DomainEvent`, raised only via `AggregateRoot.RaiseDomainEvent` (stamps the per-aggregate `SequenceNumber`).
- **Owned types can't share an instance:** never assign the same `Address`/`Money` object to two owned navigations (EF throws on `Add`). `Order.Create` copies the shipping address for billing via `Address.Copy()`.
- A *program or data* error must **not** derive from `DomainException` (it would surface as 422). Give it its own type so it maps to 500 ([ADR-0017](../../docs/adr/0017-api-error-contract-problem-details.md)).
- `Ordering.Domain` uses `<Nullable>annotations</Nullable>`; changing `?` on a mapped property changes the schema (CLAUDE.md, Commands).

## Order lifecycle (State pattern, `Models/Orders/States`)
- Only `Status` is persisted. The state object is derived lazily inside `Order` (`State => _state ??= OrderState.From(Status)`, `_state` unmapped), so every load path works without help from the repository.
- Transitions go through `Order.SetState`, which updates `_state` and `Status` together. Everything else uses `State`, never `_state` directly (Amendment 1).
- New mutating behaviour = new virtual on `OrderState` + override in the states that allow it.
- **A transition to the status the order is already in is a no-op** (Amendment 3): the target state overrides the method with an empty body, so `Order` changes nothing, raises no second event and keeps its `Version` (`CancelledOrderState.Cancel`, `ConfirmedOrderState.Confirm`). The first event's data and the first `ClosureReason` stay.
- **Closure reason** (Amendment 4): `Order.Cancel`/`Reject` normalise the reason themselves (trim, blank → `null`, more than `Order.MaxClosureReasonLength` = 500 → `DomainException`, checked before the state) and set `ClosureReason` only on a real transition, in the same place that raises the event. Callers pass the raw reason; the event carries the normalised one. A validator may repeat the limit for a 400, using the domain constant.
- `OrderState.From` throws `UnsupportedOrderStatusException` (not a `DomainException`) for a status without a state class, so it maps to 500, not 422 (Amendment 2).
