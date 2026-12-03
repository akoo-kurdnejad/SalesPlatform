# Framework

Building blocks for DDD + CQRS applications on .NET 10.

## Packages

| Package | Contents |
|---|---|
| `FrameworkDomainLibrary` | `Entity<TId>`, `AggregateRoot<TId>`, `ValueObject`, `Id<T>`, `DomainEvent`, `IBusinessRule` / `BusinessRuleGuard` |
| `FrameworkApplicationLibrary` | `ICommand` / `ICommandHandler` / `ICommandBus`, `IQuery` / `IQueryHandler` / `IQueryBus`, `IDomainEventHandler`, Autofac command bus |
| `FrameworkCoreLibrary` | Cross-cutting abstractions |
| `FrameworkMessagingAbstractions` | Integration messaging contracts |

## Quick example

```csharp
public sealed record OrderPlaced(Guid OrderId) : DomainEvent;

public sealed class Order : AggregateRoot<Guid>
{
    public Order(Guid id) : base(id) { }

    public void Place()
    {
        BusinessRuleGuard.Check(new OrderMustHaveLinesRule(this));
        RaiseDomainEvent(new OrderPlaced(Id));
    }
}
```

Register the command bus and all handlers in an assembly with Autofac:

```csharp
builder.RegisterModule(new OrderingApplicationModule(typeof(PlaceOrderHandler).Assembly));
```

Any FluentValidation `AbstractValidator<TCommand>` in that assembly runs automatically before the handler:

```csharp
public sealed class PlaceOrderValidator : AbstractValidator<PlaceOrder>
{
    public PlaceOrderValidator() => RuleFor(c => c.Customer).NotEmpty();
}
```

## Development

Requires the .NET 10 SDK or newer (see `global.json`).

```bash
dotnet build
dotnet test
dotnet format --verify-no-changes --severity warn
```

- Common build settings: `Directory.Build.props`
- Package versions: `Directory.Packages.props`
- Code style: `.editorconfig` (enforced at build time; warnings are errors)
