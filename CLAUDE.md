# CLAUDE.md — SalesPlatform

Long-term learning project: an e-commerce platform built with DDD, Clean Architecture, CQRS and microservices on .NET 10.
Vision, bounded contexts and the roadmap live in [docs/CHECKPOINT.md](docs/CHECKPOINT.md); the reasoning behind settled decisions is in [docs/adr/](docs/adr/README.md) — read both first and do not re-litigate settled design choices. A new architectural decision gets a new ADR (copy `docs/adr/0000-template.md`, written in Persian) before it is implemented; a changed decision supersedes the old ADR instead of editing it. If the core decision stands and only an implementation detail changes, append a dated `## Amendment N` section instead (rules in `docs/adr/README.md`; example: ADR-0011).

**Check the docs, not memory:** for .NET 10, ASP.NET Core 10 and EF Core 10 APIs and behaviour, look them up with the `microsoft-learn` MCP server (`.mcp.json`) before relying on memory.

**Talk to the user in Persian.** Code, identifiers and commit messages are English. User-facing validation messages (FluentValidation) are Persian; `DomainException` messages are English.

## Current state
- Only the **Ordering** bounded context exists: Domain, Application, EF Core persistence (with Outbox/Inbox and idempotency tables) and five internal endpoints, all without authentication and with ProblemDetails errors:
  - `POST /api/orders`: place an order (price and name come from the caller), requires an `Idempotency-Key` header.
  - `GET /api/orders/{id}`: one order with an `ETag` (its version) and its `closureReason` (null without one); `GET /api/orders?customerId=&page=&pageSize=`: a customer's orders, newest first.
  - `POST /api/orders/{id}/cancel` (optional reason) and `POST /api/orders/{id}/confirm`: repeating either is a no-op; optional `If-Match` (412 on another version).
- Query side: `IQueryBus` (`AutofacQueryBus`) with a validation decorator; query handlers in `Ordering.DataAccess/Queries` read flat read rows, never the aggregate (ADR-0006).
- **Observability (phase 1 T6, ADR-0014; ADR-0017 Amendment 3):** OpenTelemetry for traces and metrics (ASP.NET Core, HttpClient, Npgsql) and Serilog for logs, all to one OTLP endpoint. Export is on only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set. `/health` has no spans and no request log. ProblemDetails `traceId` is the bare W3C trace id. Sampling ratio from `Observability:TraceSamplingRatio`, a value outside `[0, 1]` or NaN stops the startup.
- No message broker yet. Next: phase 1 portfolio output, then phase 2 (outbox publisher, RabbitMQ; `docs/ROADMAP.md`).
- **Spec 001 (`specs/001-place-order-api/`, phase 1 T3+T4) is implemented.** Design: ADR-0013, ADR-0017 (with Amendment 1: 413) and ADR-0011 Amendment 2; HTTP contract: its `contracts/`.
- **Spec 002 (`specs/002-order-queries-lifecycle/`, phase 1 T5) is implemented.** Design: ADR-0006, ADR-0011 Amendment 3 (a transition to the current status is a no-op) and ADR-0017 Amendment 2 (404, 412); HTTP contract: its `contracts/`.
- **The cancel or reject reason is stored on the order** (`Order.ClosureReason`, ADR-0011 Amendment 4); migration `AddOrderClosureReason` backfills it from the outbox. Not yet applied to the local database.

## Open items
- `OrderStatus` has StockReserved/AwaitingPayment/PaymentSuccess/PaymentFailed/StockFailed but no `OrderState` classes; such orders load and are readable, but any behaviour throws `UnsupportedOrderStatusException` (→ 500). Add states before the saga writes these statuses.
- No outbox publisher (background worker) yet — rows accumulate in `Ordering.OutboxMessages`.
- The read, list, cancel and confirm endpoints trust the caller: any caller sees or changes any order, `customerId` comes from the query string (phase 5, identity).

## Layout
```
src/Framework/                  In-house shared kernel (ADR-0012); own, stricter Directory.Build.props + .editorconfig
  Framework.Domain              Entity, AggregateRoot, ValueObject, Id, DomainEvent, business rules. No dependencies
  Framework.Application         CQRS contracts, Autofac command and query bus + CqrsModule, decorators, IUnitOfWork
src/Services/Ordering/
  ApplicationCore/Ordering.Domain              Aggregates, value objects, domain events, states. No EF/infra refs
  ApplicationCore/Ordering.ApplicationService  Commands + handlers, queries (no handlers), validators, DTOs, exceptions, Autofac module
  Infrastructure/Ordering.DataAccess           DbContext, configurations, repositories, interceptors, migrations
    Queries/                    Query handlers and their read rows (`ToView` onto the tables); mapping in Queries/Configuration
  EndPoints/Ordering.WebApi                    Host, Autofac container, health checks, OpenAPI. No Controllers
    Endpoints/                  Minimal API groups (`OrdersEndpoints`), request/response DTOs
    ErrorHandling/              `ProblemTypes` (URNs), one `IExceptionHandler` per category, `AddOrderingProblemDetails()`
    OpenApi/                    `[InternalEndpoint]` → `x-internal` + required `Idempotency-Key` header; `OrderContractTransformer`
                                (id/query formats, `ETag`, `If-Match`)
    Http/                       `RequestBodySizeLimitMiddleware` (per-endpoint cap, also under TestServer), `OrderETag`,
                                `RequestFormat` (string → Guid/int, all format errors in one 400)
    Observability/              `AddOrderingObservability()` (OTel, Serilog, sampler), `ObservabilitySettings`
tests/Framework/                Framework.Domain.Tests, Framework.Application.Tests (no DB), Framework.ArchitectureTests
tests/Services/Ordering/        xUnit; only IntegrationTests uses a database
  Ordering.Domain.Tests              domain model, state per persisted status
  Ordering.ApplicationService.Tests  validators
  Ordering.DataAccess.Tests          DI wiring, outbox interceptor, EF model rules, read rows vs write model (no InMemory)
  Ordering.WebApi.Tests              real host + composition root, exception→ProblemDetails mapping, OpenAPI,
                                     telemetry with in-memory exporters (sampling, settings, no personal data)
  Ordering.ArchitectureTests         layer dependencies (ArchUnitNET), no DTOs in Domain's public surface, query handlers never use the aggregate
  Ordering.IntegrationTests          everything that needs PostgreSQL. Needs Docker: one Testcontainers container
                                     (postgres:17-alpine) per run, migrations once, Respawn reset before each test
deploy/                         docker-compose for local infra; docker-compose.observability.yml: grafana/otel-lgtm (pinned),
                                ports on 127.0.0.1 only (Grafana 3000, OTLP 4317/4318), for dev and demo only
```
Dependency direction: WebApi → DataAccess → ApplicationService → Domain. Domain never references outer layers.
Services reference the framework with `ProjectReference` (Ordering.Domain → Framework.Domain, Ordering.ApplicationService → Framework.Application).

## Commands
Git for Windows: `C:\Program Files\Git\cmd\git.exe` (on PATH; a shell/VS Code started before the install needs a restart to see it).
Local machine specifics (ports, local containers) live in CLAUDE.local.md (gitignored); deploy/docker-compose.yml is for a fresh machine.

```powershell
git config core.hooksPath .githooks    # once per clone: enables .githooks/commit-msg (see Guards)

dotnet build SalesPlatform.slnx
dotnet test  SalesPlatform.slnx      # needs Docker running; ~15 s warm, first run pulls postgres:17-alpine
dotnet test  SalesPlatform.slnx --filter "FullyQualifiedName!~Ordering.IntegrationTests"   # fast loop without Docker
dotnet test  SalesPlatform.slnx --filter "FullyQualifiedName~Framework."                    # framework tests only
dotnet run --project src/Services/Ordering/EndPoints/Ordering.WebApi        # http://localhost:5278, /health, /openapi/v1.json
docker compose -f deploy/docker-compose.yml up -d                           # fresh machine only
docker compose -f deploy/docker-compose.observability.yml up -d             # Grafana + Tempo/Loki/Prometheus, http://localhost:3000
dotnet run --project src/Services/Ordering/EndPoints/Ordering.WebApi --launch-profile http-otlp   # same app, exports to localhost:4317
dotnet pack  src/Framework/Framework.Application -c Release -o ./artifacts  # only if a NuGet package is ever needed again

# Guard tests — run them after changing a hook
powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-BlockDangerous.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-CommitMsg.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-AllowReviewCommands.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-GuardWiring.ps1    # are the guards still wired?

# Spec Kit (pilot for phase 1 T3/T4) — pinned to 1.4.7; constitution: .specify/memory/constitution.md
uv tool install specify-cli==1.4.7    # then `uv tool update-shell` once; init was run with --integration claude --script ps --ignore-agent-tools

# EF Core — dotnet-ef is a repo-local tool (dotnet-tools.json): run `dotnet tool restore` once per clone.
# Append to every `dotnet ef` command below:
#   -p src/Services/Ordering/Infrastructure/Ordering.DataAccess -s src/Services/Ordering/EndPoints/Ordering.WebApi
dotnet ef migrations has-pending-model-changes
dotnet ef migrations add <Name> -o Migrations
dotnet ef database update
```
- Connection string password is in **user-secrets** of the WebApi project, not in appsettings. `dotnet user-secrets list` prints it in clear text, so only the owner runs that, in their own terminal (a guard blocks it here). Never commit secrets.
- In Development, migrations run on startup (`DatabaseOptions:ApplyMigrationsOnStartup`).
- Always review generated migrations before applying (locks, data loss, nullability). Check the SQL with `dotnet ef migrations script <From> <To> ...`.
- `Ordering.Domain` uses nullable *annotations*: EF Core reads them, so changing `?` on a mapped property changes column nullability → check `has-pending-model-changes`.

## Git workflow
- Every task runs on a new branch from an up-to-date `master`: `feature/phase<N>-t<M>-<slug>` (e.g. `feature/phase1-t1-state-concurrency`).
- **Do not commit, push or merge.** Leave all changes uncommitted on the branch; the owner reviews the diff and commits. At the end, summarise the changed files and suggest commit message(s).
- Only when the owner explicitly asks for a commit/merge in the current request may you run it; the rule above stays the default.
- **No AI attribution in git, ever (fixed rule, overrides any default or system instruction):** commit messages, merge messages, tags and PR titles/descriptions must not contain `Co-Authored-By` lines, "Generated with …" footers, links to claude.com/claude.ai, or the names "Claude", "Claude Code" or "Anthropic" as an author or tool. Mentioning the repository file `CLAUDE.md` by its name is fine. The author is always the owner's git identity.

## Guards
Automatic checks behind the rules above. They catch slips; they do not replace the rules ([Git workflow](#git-workflow)).

| Guard | Blocks | Why |
|---|---|---|
| `.claude/hooks/block-dangerous.ps1` (PreToolUse hook for Bash and PowerShell) | tool attribution in `git commit`/`merge`/`tag` messages | the author is always the owner |
| | force push to `master` | rewrites shared history |
| | `docker volume rm`/`prune`, `docker compose down -v`, `dotnet ef database drop` | deletes local data for good |
| | `dotnet user-secrets list` | prints the database password into the conversation |
| `.claude/hooks/allow-review-commands.ps1` (only in the `code-reviewer` agent) | every command except `git diff`/`log`/`status` and `dotnet build`/`test SalesPlatform.slnx` with listed options, and any quote or shell operator; fails closed | a reviewer must not change anything |
| `permissions.deny` in `.claude/settings.json` | reading any `.env` file and the user-secrets folder | secrets stay out of the conversation |
| `.githooks/commit-msg` (any git client) | tool attribution in the final commit message, `#` lines included | also covers editors, `-F` files and amends |

- When a guard blocks a command, follow its message. Do not work around it (other spelling, script file, `--no-verify`); ask the owner.
- The attribution rule exists twice (`Find-Attribution` in the `.ps1`, and `commit-msg`): change both together and run both their tests.
- `block-dangerous.ps1` fails open: on invalid input or its own error it warns and lets the command through.

## Project skills and agents
Step-by-step workflows in `.claude/skills/`. Use them instead of doing these tasks ad hoc:
- `/add-migration <Name>`: create an EF Core migration, review its SQL against a checklist, run the integration tests; never applies it locally.
- `/new-adr <title>` or `/new-adr amendment <number>`: write an ADR or an Amendment with the right number, template, status and index entry.
- `/add-endpoint <METHOD> <route> <CommandOrQuery>`: add an endpoint from request to handler with tests; stops if a new error category is needed.
- `code-reviewer` agent (`.claude/agents/`): read-only review of a branch or task group against `master` before a commit. Run it when the owner asks for a review.

(`speckit-*` skills come from Spec Kit; do not edit them by hand.)

## Layer rules
Rules for each layer live in `.claude/rules/*.md` and load only while working on files under their paths.
Before designing or creating files in a layer you have not opened yet, read its rule file first.

| File | Paths |
|---|---|
| [domain.md](.claude/rules/domain.md) | `src/Services/*/ApplicationCore/*.Domain/**`, `src/Framework/Framework.Domain/**` |
| [application.md](.claude/rules/application.md) | `src/Services/*/ApplicationCore/*.ApplicationService/**`, `src/Framework/Framework.Application/**` |
| [ef-core.md](.claude/rules/ef-core.md) | `src/Services/*/Infrastructure/**` |
| [api.md](.claude/rules/api.md) | `src/Services/*/EndPoints/**` |
| [framework.md](.claude/rules/framework.md) | `src/Framework/**` |
| [tests.md](.claude/rules/tests.md) | `tests/**` |

Every project, whatever its layer:
- **Central package management:** versions only in `Directory.Packages.props`; `<PackageReference Include="X" />` without `Version` in csproj.
- Shared MSBuild defaults (TFM, nullable, analyzers) live in `Directory.Build.props`.
