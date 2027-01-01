# CLAUDE.md — SalesPlatform

Long-term learning project: an e-commerce platform built with DDD, Clean Architecture, CQRS and microservices on .NET 10.
For the next step read [docs/CHECKPOINT.md](docs/CHECKPOINT.md); for the state of the work (branch, commits, merges) look at `git status` and `git log`. The goal and the phases are in [docs/ROADMAP.md](docs/ROADMAP.md).
The reasoning behind settled decisions is in [docs/adr/](docs/adr/README.md): read an ADR only when the work touches its decision, and do not re-litigate settled design choices. A new architectural decision gets a new ADR (copy `docs/adr/0000-template.md`, written in Persian) before it is implemented; a changed decision supersedes the old ADR instead of editing it. If the core decision stands and only an implementation detail changes, append a dated `## Amendment N` section instead (rules in `docs/adr/README.md`; example: ADR-0011).
Accepted ADRs and this repository's rules take precedence over global (user-level) rules; the complexity of microservices is intentional (ADR-0002).
Project knowledge goes into `.claude/rules/`, an ADR or CHECKPOINT; auto memory is only for personal or machine-specific notes.

**Check the docs, not memory:** for .NET 10, ASP.NET Core 10 and EF Core 10 APIs and behaviour, look them up with the `microsoft-learn` MCP server (`.mcp.json`) before relying on memory.

**Talk to the user in Persian.** Code, identifiers and commit messages are English. User-facing validation messages (FluentValidation) are Persian; `DomainException` messages are English.

## Current state
Next step, open decisions and known limitations: [docs/CHECKPOINT.md](docs/CHECKPOINT.md). CHECKPOINT alone answers "what is next"; open the files it links to only when you start that work. Each task replaces its text instead of adding to it (rules: [docs/ROADMAP.md](docs/ROADMAP.md#روش-کار-ترکیبی)).

## Learning split
- The owner writes the core of each phase: outbox publisher, inbox, saga, Kafka consumer. Only guide and review these, unless the owner asks for the code in the current request.
- You write all test code and repetitive work: DTOs, configuration, migrations, endpoints. For the core parts, the owner decides which failure scenarios the tests cover.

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
powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-VerifyBeforeStop.ps1    # stop gate, with a fake dotnet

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
- Migrations do not run on startup, in Development either (`DatabaseOptions:ApplyMigrationsOnStartup` is `false`, ADR-0008 Amendment 1). The owner runs `dotnet ef database update` on a fresh machine and after every new migration; a missing table or column shows up as a 500.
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
| `.claude/hooks/verify-before-stop.ps1` (Stop hook; `mark-code-change.ps1`, a PostToolUse hook for Edit and Write, marks the session) | ending a turn that changed code while the build or the fast tests (no Docker, no `ExportTests`) fail; at most 3 times per turn | a failure is never hidden from the owner |
| `permissions.ask` in `.claude/settings.json` (asks the owner instead of blocking; without an owner, as in `claude -p`, the command is refused) | `git commit`/`push`/`merge`, `gh pr create`/`merge` | the owner decides |
| | `git restore`, `git checkout --`, `git reset --hard`, `git clean` | throws away uncommitted work, the owner's included |
| | `dotnet ef database update` | changes the local database |
| `permissions.deny` in `.claude/settings.json` | reading any `.env` file and the user-secrets folder | secrets stay out of the conversation |
| `.githooks/commit-msg` (any git client) | tool attribution in the final commit message, `#` lines included | also covers editors, `-F` files and amends |

- When a guard blocks a command, follow its message. Do not work around it (other spelling, script file, `--no-verify`); ask the owner.
- The attribution rule exists twice (`Find-Attribution` in the `.ps1`, and `commit-msg`): change both together and run both their tests.
- `block-dangerous.ps1` fails open: on invalid input or its own error it warns and lets the command through.
- The stop gate can still end a turn with a red warning (`VERIFY RED:`) or unchecked (`VERIFY SKIPPED:`), and does not see code changed only through a shell; CI has the last word.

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
