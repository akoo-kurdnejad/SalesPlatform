# CLAUDE.md

Guidance for Claude Code when working in this repository.

## What this is

A reusable .NET 10 class-library framework for DDD + CQRS applications, shipped as NuGet packages. There is no host app; consumers reference these packages.

| Project | Purpose | Depends on |
|---|---|---|
| `Framework.Domain` | Entity, AggregateRoot, ValueObject, Id, DomainEvent, business rules | nothing |
| `Framework.Application` | Command/Query/Event-handler contracts, Autofac command bus + module | Domain, Autofac |
| `Framework.Core` | Cross-cutting abstractions (empty so far) | nothing |
| `Framework.Messaging.Abstractions` | Integration messaging contracts (empty so far) | nothing |

Dependency rule: **Domain must never reference any other project or package.** Application may reference Domain only.

## Commands

```bash
dotnet build Framework.sln
dotnet test Framework.sln
dotnet format Framework.sln --severity warn          # fix style
dotnet format Framework.sln --verify-no-changes --severity warn   # what CI runs
dotnet pack -c Release -o ./artifacts
```

## Build configuration

- Shared settings live in `Directory.Build.props` (target framework, nullable, `TreatWarningsAsErrors`, analyzers at `latest-recommended`, package metadata/version). Don't repeat them in csproj files.
- Package versions live in `Directory.Packages.props` (Central Package Management). In csproj use `<PackageReference Include="X" />` with **no** Version.
- `tests/Directory.Build.props` adds xUnit, test SDK and coverlet to every test project automatically.
- Analyzer warnings are build errors. Fix the code; suppress in `.editorconfig` only with a one-line reason.

## Conventions

- New files: file-scoped namespaces, UTF-8 with BOM, `_camelCase` private fields.
- All async APIs take `CancellationToken cancellationToken = default` and end in `Async`.
- Library code that `await`s must use `.ConfigureAwait(false)` (CA2007 is on for `src/`).
- Validate public arguments with `ArgumentNullException.ThrowIfNull` / `ArgumentOutOfRangeException.ThrowIf*`.
- Domain events are `record`s deriving from `DomainEvent`; raise them only via `AggregateRoot.RaiseDomainEvent`, which stamps the per-aggregate `SequenceNumber`.
- Domain invariants: `BusinessRuleGuard.Check(new SomeRule(...))` → throws `BusinessRuleValidationException`.
- Command input validation: write an `AbstractValidator<TCommand>` in the application assembly. `OrderingApplicationModule` registers it and wraps every command handler in `ValidationCommandHandlerDecorator`, which runs all validators and throws one `FluentValidation.ValidationException` before the handler runs. Input/shape checks go in validators; business invariants stay in the domain as `IBusinessRule`.
- Persistence: handlers depend on `Framework.Application.Persistence.IUnitOfWork` and call `CommitAsync` once per command; infrastructure provides the implementation.

## Tests

- xUnit, one test project per source project under `tests/`, named `<Project>.Tests`.
- Test names: `Behavior_under_condition` (underscores allowed in tests).
- Test real behaviour through public/protected APIs; declare small private test doubles (e.g. a sample `Order` aggregate) inside the test class.

## Commits

Conventional Commits: `feat(scope): ...`, `fix(scope): ...`, `test: ...`, `build: ...`, `docs: ...`.
