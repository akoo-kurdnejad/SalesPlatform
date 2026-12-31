---
paths:
  - "src/Framework/**"
---
# Framework rules (in-house shared kernel)

Why: [ADR-0012](../../docs/adr/0012-framework-monorepo-project-reference.md). What each library offers: `domain.md` and `application.md`. Framework tests: `tests.md`.

- The framework lived in its own repository (github.com/akoo-kurdnejad/Framework) and was merged here with `git subtree add` (merge commit `4c2868f`). History: `git log -- src/Framework`, `git log --follow <file>`.
  `Framework.Core` and `Framework.Messaging.Abstractions` were empty and were not brought over.
- Changes to the framework are ordinary changes in this repository: no packing, no package versions, no local feed.
- **Dependencies:**
  - Framework.Domain references no project and no package (so no Autofac, FluentValidation or EF Core).
  - Framework.Application references Framework.Domain, Autofac and FluentValidation only.
  - The framework never references a service (`src/Services/**`).
- No framework type name contains a bounded-context name (Ordering, Catalog, Inventory, Payment, Basket, Pricing, Fulfillment, Notification, Customer, Identity).
- **Stricter build** (`src/Framework/Directory.Build.props`, which imports the root one):
  - `TreatWarningsAsErrors`, `AnalysisLevel=latest-recommended`, XML docs (CS1591 suppressed), `IsPackable=true` with the existing `PackageId`s.
  - `src/Framework/.editorconfig` turns CA2007 on (library code must use `.ConfigureAwait(false)`) and CA1711 off (`IDomainEventHandler` is an intentional DDD name).
  - Fix analyzer findings in code; suppress in that `.editorconfig` only with a one-line reason.
- Validate public arguments with `ArgumentNullException.ThrowIfNull` / `ArgumentOutOfRangeException.ThrowIf*`.
- Async APIs take `CancellationToken cancellationToken = default` and end in `Async`.
- Planned: move `AutofacCommandBus` and `CqrsModule` into a separate `Framework.Autofac` project (backlog in `docs/plans/phase-1.md`).
- Messaging abstractions (phase 2), once needed, become a new project under `src/Framework/`, not part of an existing one.
