---
paths:
  - "src/Services/*/EndPoints/**"
---
# HTTP API rules

Why: [ADR-0017](../../docs/adr/0017-api-error-contract-problem-details.md), [ADR-0013](../../docs/adr/0013-idempotent-commands.md), [ADR-0014](../../docs/adr/0014-observability-opentelemetry-serilog.md) (telemetry: export switch, sampling, `/health`, no personal data). Which exceptions may derive from `DomainException`: `domain.md`.

## Endpoints
- Minimal API (`MapGroup` + `TypedResults`), no Controllers.
- An endpoint only maps Request → Command or Query, dispatches through `ICommandBus` or `IQueryBus` and maps the result; no try/catch. Request and response are their own types; never bind a command as the body (ADR-0007).
- Take a route id and a query-string number as `string` / `string?` (no `:guid` or `:int` constraint) and convert them with `Http/RequestFormat`. A malformed value is then a 400 under its own name, together with the request's other format errors, and never a 404 or an empty 400.
- An endpoint that trusts caller data (price, name) is internal: add `InternalEndpointAttribute` (→ `x-internal` in OpenAPI) and say so in its description.
- Cap the body per endpoint with `RequestSizeLimitAttribute` metadata, not globally (Amendment 1).
- `RequestBodySizeLimitMiddleware` enforces that cap itself, because TestServer ignores `IHttpMaxRequestBodySizeFeature`. It must stay after `UseRouting`; `UseExceptionHandler` stays first.

## Error contract
- Every error is `application/problem+json` with a fixed `type` URN from `ProblemTypes` (`urn:salesplatform:problem:*`) and a `traceId`.

| Error | Status |
|---|---|
| Validation, unreadable body | 400 |
| Not found (`OrderNotFoundException`) | 404 |
| Business rule (`DomainException`, `BusinessRuleValidationException`) | 422 |
| Idempotency key reused | 422 |
| Concurrency | 409 |
| `If-Match` does not match the version (`OrderVersionMismatchException`) | 412 |
| Payload too large | 413 |
| Everything else, without internal details | 500 |

- **A new error category** = new URN + Amendment in ADR-0017 + row in [problem-types.md](../../specs/001-place-order-api/contracts/problem-types.md). Existing URNs never change.
- It also needs its own `IExceptionHandler`, registered in `AddOrderingProblemDetails()` before `UnhandledExceptionHandler`, which stays last.
- `errors` keys are the caller's camelCase JSON paths (`items[1].quantity`). Header names stay verbatim: list them in `ValidationExceptionHandler.HeaderFields`.
- Keep `RouteHandlerOptions.ThrowOnBadRequest = true`; by default only Development throws, and elsewhere an unreadable body ends as an empty 400.
- In .NET 10 an exception an `IExceptionHandler` handled loses its log, the `HandledException` event and `error.type` on `http.server.request.duration`. `ExceptionHandlerOptions.SuppressDiagnosticsCallback` keeps that suppression for responses **below 500 only** (ADR-0014 §5): a 5xx is logged at Error by the middleware, with the exception, and counted with `error.type`; a 4xx is neither. So no handler logs an exception itself, `UnhandledExceptionHandler` included.
- `traceId` is the bare W3C trace id (32 lowercase hex, `ProblemResponses.TraceId`), the same one the request's spans and log records carry; without a W3C activity it falls back to `HttpContext.TraceIdentifier`. The 500 log has it in its trace field (Loki `trace_id`), not in the message text (ADR-0017 Amendment 3).
- 404 and 412 have neither `detail` nor `errors`, and never echo the order id or a version (Amendment 2).

## ETag and If-Match (ADR-0017 Amendment 2, ADR-0011 Amendment 3)
- The ETag of an order is its `Version` as a strong tag, `"3"` with the quotes (`Http/OrderETag`). Read, cancel and confirm set it; cancel and confirm also after a no-op.
- `If-Match` is optional and only on state changes. Read it from `Request.Headers`, not by binding, with `OrderETag.TryParse`: exactly one strong tag, so `W/"3"`, `*`, a list or two headers are 400 under `If-Match`.
- The version is compared in the handler, not in the endpoint: an order already in the target status is a no-op whatever the version (→ 200); otherwise a different version is 412. A change committed in between is still 409 from the concurrency token, never 412.

## Idempotency over HTTP
- The key comes from the required `Idempotency-Key` header. Bind it as optional, so the validator reports a missing key together with the other errors.
- A replay returns the stored result (same status, `Location` and body) with `Idempotent-Replayed: true`.
