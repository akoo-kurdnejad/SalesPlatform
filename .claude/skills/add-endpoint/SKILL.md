---
name: add-endpoint
description: Add one HTTP endpoint to the Ordering WebApi, from request to handler, with validation, OpenAPI metadata and tests. Use when a new route for a command or query is requested. Not for changing the behaviour of an existing endpoint.
argument-hint: "<METHOD> <route> <CommandOrQueryName>"
---

# Add an HTTP endpoint

Input: `$ARGUMENTS` (method, route, command or query). If one of them is missing and neither the request nor the spec settles it, ask.

## 1. Read first
1. `.claude/rules/api.md` and `.claude/rules/application.md`; before the tests `.claude/rules/tests.md`; if the domain changes `.claude/rules/domain.md`.
2. The reference implementation (Spec 001): `OrdersEndpoints` and the request/response records next to it, `PlaceOrderCommand` with its validator and handler.
3. If the work belongs to a feature under `specs/`: its `spec.md`, `plan.md`, `tasks.md` and `contracts/`. They win over assumptions.

## 2. Stop conditions
Check these before writing code. If one applies, stop, report it and propose the next step.
- **New error category** (an error or status that is not in the table in `api.md`, e.g. 404): propose an Amendment to ADR-0017 with `/new-adr amendment 0017`. Never add a URN, status or `IExceptionHandler` silently.
- **Query without a query side:** check that an `IQueryBus` implementation and the registration of `IQueryHandler<,>` exist in `src/Framework/Framework.Application`. If they do not, they are a separate task (phase 1 / T5). Do not inject a handler or a DbContext into the endpoint as a shortcut.
- **Idempotency for a command that does not create an aggregate:** not covered by ADR-0013; it needs its own decision.
- **Other architectural decision** (versioning, paging convention, authorization, ...): `/new-adr`.

## 3. Application layer
1. Command or query as a `sealed record`, under `Features/<Aggregate>/Commands` or `Queries`.
2. FluentValidation validator with Persian messages, for every field the caller controls.
3. Handler: maps DTOs to value objects; a command handler persists through `IUnitOfWork`. A query returns a DTO, never an aggregate.
4. A creating command that must not run twice implements `IIdempotentCommand`.

Registration is by assembly scan; add nothing by hand.

## 4. Endpoint
1. Request/response as `sealed record`s in `Endpoints/<Resource>/`. No validation attributes: reference types are nullable, so missing values reach the validator.
2. Map it in the resource's `MapGroup`. For a new resource, add a `Map<Resource>Endpoints` extension and call it in `Program.cs`.
3. The method only builds the command or query, dispatches it through the bus with the `CancellationToken`, and returns a `TypedResults` value with an explicit return type. No try/catch, no business logic, no DbContext.
4. Metadata: `WithName`, `WithSummary`, `WithDescription`, and a `Produces*` call for every error status it can really return.
5. Internal endpoint: `InternalEndpointAttribute`, and the reason in the description.
6. Endpoint with a body: `RequestSizeLimitAttribute` with a justified cap.

## 5. Tests
| Where | What |
|---|---|
| `Ordering.ApplicationService.Tests` | validator rules |
| `Ordering.WebApi.Tests/CompositionRootTests` | the handler resolves from the real container; for a command also its decorator chain |
| `Ordering.WebApi.Tests/Http` | error → ProblemDetails mapping for this route (`ProblemDetailsMappingTests`); OpenAPI metadata (`OpenApiDocumentTests`) |
| `Ordering.IntegrationTests` | end-to-end behaviour over HTTP on PostgreSQL: success, every error path that reaches the database, stored state and outbox rows |

Add a runnable sample to `Ordering.WebApi.http`.

## 6. Documents
- Feature from Spec Kit: update its `contracts/` in the same change (OpenAPI file; `problem-types.md` only after an accepted amendment). Contract and generated OpenAPI must agree.
- Update "Current state" / "Open items" in CLAUDE.md if they are no longer true.
- A persisted model change needs a migration: `/add-migration <Name>`.

## 7. Finish
1. `dotnet build SalesPlatform.slnx` without warnings, then `dotnet test SalesPlatform.slnx` (needs Docker; if unavailable, report the integration tests as not run).
2. Report: route and status codes, changed files, test results, deviations from the spec, and a suggested commit message. Do not commit.
