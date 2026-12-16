---
paths:
  - "src/Services/*/EndPoints/**"
---
# HTTP API rules

Why: [ADR-0017](../../docs/adr/0017-api-error-contract-problem-details.md), [ADR-0013](../../docs/adr/0013-idempotent-commands.md). Which exceptions may derive from `DomainException`: `domain.md`.

## Endpoints
- Minimal API (`MapGroup` + `TypedResults`), no Controllers.
- An endpoint only maps Request → Command, dispatches through `ICommandBus` and maps the result; no try/catch.
- An endpoint that trusts caller data (price, name) is internal: add `InternalEndpointAttribute` (→ `x-internal` in OpenAPI) and say so in its description.
- Cap the body per endpoint with `RequestSizeLimitAttribute` metadata, not globally (Amendment 1).
- `RequestBodySizeLimitMiddleware` enforces that cap itself, because TestServer ignores `IHttpMaxRequestBodySizeFeature`. It must stay after `UseRouting`; `UseExceptionHandler` stays first.

## Error contract
- Every error is `application/problem+json` with a fixed `type` URN from `ProblemTypes` (`urn:salesplatform:problem:*`) and a `traceId`.

| Error | Status |
|---|---|
| Validation, unreadable body | 400 |
| Business rule (`DomainException`, `BusinessRuleValidationException`) | 422 |
| Idempotency key reused | 422 |
| Concurrency | 409 |
| Payload too large | 413 |
| Everything else, without internal details | 500 |

- **A new error category** = new URN + Amendment in ADR-0017 + row in [problem-types.md](../../specs/001-place-order-api/contracts/problem-types.md). Existing URNs never change.
- It also needs its own `IExceptionHandler`, registered in `AddOrderingProblemDetails()` before `UnhandledExceptionHandler`, which stays last.
- `errors` keys are the caller's camelCase JSON paths (`items[1].quantity`). Header names stay verbatim: list them in `ValidationExceptionHandler.HeaderFields`.
- Keep `RouteHandlerOptions.ThrowOnBadRequest = true`; by default only Development throws, and elsewhere an unreadable body ends as an empty 400.
- In .NET 10 exceptions handled by an `IExceptionHandler` are not logged by the middleware; `UnhandledExceptionHandler` logs the 500 itself (with `traceId`).

## Idempotency over HTTP
- The key comes from the required `Idempotency-Key` header. Bind it as optional, so the validator reports a missing key together with the other errors.
- A replay returns the stored result (same status, `Location` and body) with `Idempotent-Replayed: true`.
