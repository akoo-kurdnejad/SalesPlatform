# SalesPlatform — Development Checkpoint

> **AI Continuation Instructions:** Read this file as the single source of truth for project vision, architectural boundaries, custom Framework contracts, completed milestones, and active implementation phase. Do not restart from scratch or re-litigate settled design choices (reasoning: [adr/](adr/README.md)). Resume directly from the active phase and next step in [ROADMAP.md](ROADMAP.md). Respond in Persian.

- **Last Updated:** 2026-12-31
- **Active Bounded Context:** `Ordering`
- **Current Phase:** فاز 1، Vertical Slice سرویس Ordering ([plan](plans/phase-1.md)).
  - ✅ T1 (State + Concurrency)، ✅ T2 (زیرساخت تست)، ✅ ادغام Framework در Monorepo (بخش 1 و 2، [ADR-0012](adr/0012-framework-monorepo-project-reference.md))، ✅ راه‌اندازی Spec Kit 1.4.7 و Constitution v1.0.0: همه در `master`.
  - ✅ **Spec 001** (T3+T4، ثبت سفارش از HTTP با Idempotency) با Spec Kit، هر 74 Task انجام شده و در `master` Merge شده (2026-12-11).
    - هر گروه یک Commit جدا؛ Branch بعد از Merge حذف شد.
    - Spec، Plan و Tasks آماده‌اند: [`specs/001-place-order-api/`](../specs/001-place-order-api/) (74 Task در شش گروه).
    - [ADR-0013](adr/0013-idempotent-commands.md) (Idempotency) و [ADR-0017](adr/0017-api-error-contract-problem-details.md) (قرارداد خطای HTTP و Minimal API): Accepted.
    - [ADR-0011](adr/0011-order-lifecycle-state-pattern.md) Amendment 2: `UnsupportedOrderStatusException` → 500.
    - **پیاده‌سازی:** ✅ T001 و گروه 1 (Domain و قواعد ورودی؛ Commit `fc2698e`). ✅ گروه 2 (T012–T022، Framework Idempotency: `IIdempotentCommand`، Fingerprint، `IdempotencyContext`، `IIdempotencyStore`، Decorator و ثبت در `CqrsModule` با زنجیره Validation → Idempotency → Handler؛ Commit `08c9f52`). ✅ گروه 3 (T023–T039: `PlaceOrderCommand` Idempotent با قاعده `Idempotency-Key`، جدول `IdempotencyRecords` و Migration `AddIdempotencyRecords`، `IdempotencyStore`، `UnitOfWork` با ذخیره اتمیک سابقه و ترجمه `23505`؛ Commit `fa7569e`). ✅ گروه 4 (T040–T056: `POST /api/orders` با Minimal API، زنجیره `IExceptionHandler` و ProblemDetails با `traceId`، سقف بدنه 256 KB با 413 طبق [ADR-0017](adr/0017-api-error-contract-problem-details.md) Amendment 1، `x-internal` در OpenAPI؛ `Controllers/` حذف شد؛ Commit `77bf420`). ✅ گروه 5 (T057–T068: تست‌های HTTP روی PostgreSQL برای Story 1 تا 6 و SC-001 تا SC-004؛ SC-001 با 10 درخواست هم‌زمان و مسیر Conflict قطعی؛ Commit `573ed5f`). هیچ باگ تولیدی پیدا نشد. Build و Test کل Solution با Docker سبز (261 تست). ✅ گروه 6 (مستندات، T069–T074).
  - ✅ **Spec 002** (T5، خواندن سفارش، فهرست سفارش‌های مشتری، لغو و تأیید) با Spec Kit طبق [ADR-0018](adr/0018-spec-driven-development-with-spec-kit.md)، در `master` Merge شده (PR #1). دلیل لغو و رد روی سفارش (ADR-0011 Amendment 4) هم Merge شده (PR #2).
    - Spec، Plan و Tasks: [`specs/002-order-queries-lifecycle/`](../specs/002-order-queries-lifecycle/) (نُه گروه).
    - [ADR-0011](adr/0011-order-lifecycle-state-pattern.md) Amendment 3 (گذار به وضعیت فعلی بی‌اثر است؛ ترتیب بررسی `If-Match`) و [ADR-0017](adr/0017-api-error-contract-problem-details.md) Amendment 2 (404 و 412): Accepted.
    - **پیاده‌سازی:** ✅ گروه 1 (Query bus و Decorator اعتبارسنجی Query در Framework؛ `92aea53`). ✅ گروه 2 (404 و 412؛ `a95514f`). ✅ گروه 3 (ردیف‌های خواندنی؛ `9286b5e`). ✅ گروه 4 (`GET /api/orders/{id}` با `ETag`؛ `83681a4`). ✅ گروه 5 (Index `IX_Orders_CustomerId_CreatedAt_Id` با `CREATE INDEX CONCURRENTLY`، `87c10f7`؛ فهرست صفحه‌بندی‌شده، `49a29b5`). ✅ گروه 6 (لغو؛ `1f21225`). ✅ گروه 7 (تأیید؛ `e95263f`). ✅ گروه 8 (`If-Match` اختیاری و تست هم‌زمانی؛ `1ba7560`). ✅ گروه 9 (قرارداد خطا از HTTP و مستندات).
  - ✅ **T6** (Observability پایه) روی Branch `feature/phase1-t6-observability`؛ هنوز Commit نشده.
    - [ADR-0014](adr/0014-observability-opentelemetry-serilog.md) (OpenTelemetry برای Trace و Metric، Serilog برای Log، یک مقصد OTLP) و [ADR-0017](adr/0017-api-error-contract-problem-details.md) Amendment 3 (`traceId` خالص).
    - کد در `Ordering.WebApi/Observability`. ارسال فقط با `OTEL_EXPORTER_OTLP_ENDPOINT` روشن می‌شود. Backend محلی: `deploy/docker-compose.observability.yml` (`grafana/otel-lgtm:0.44.0`) و Launch profile `http-otlp`.
    - Sampler: والد راه دور با پرچم `00` هم با همان نسبت تصمیم گرفته می‌شود (ADR-0014 بند 2). `NaN` برای نسبت، Startup را متوقف می‌کند.
    - DoD روی otel-lgtm واقعی و سنجش Index با یک میلیون سفارش و `EXPLAIN (ANALYZE, BUFFERS)` در [plan فاز 1](plans/phase-1.md) ثبت شده است (2026-12-31).
  - **قدم بعدی دقیق:**
    1. Review و Commit T6، سپس Merge در `master`.
    2. خروجی Portfolio پایان فاز 1 ([plan](plans/phase-1.md#خروجی-portfolio-پایان-فاز-1)) و بعد فاز 2 (Outbox publisher و RabbitMQ).
    - ✅ `dotnet ef database update` روی دیتابیس محلی (5433) با user-secrets انجام شد (2026-12-24)؛ خطای قبلی `28P01` برطرف شده است. بررسی دستی Spec 002 روی PostgreSQL موقت انجام شد ([quickstart §3](../specs/002-order-queries-lifecycle/quickstart.md)).
  - Follow-up: `Framework.Autofac` (Backlog phase-1).
  - فاز 0 کامل است.
- **CI:** سبز روی `master` ([GitHub Actions](https://github.com/akoo-kurdnejad/SalesPlatform/actions))
- **Tech Stack:** .NET 10، EF Core 10 (`Npgsql`)، PostgreSQL 17 (Docker Desktop؛ تست‌ها با `postgres:17-alpine`)، Autofac، FluentValidation، OpenTelemetry و Serilog (OTLP)، xUnit — DDD / Clean Architecture / CQRS

---

## هدف پروژه
پروژه تمرینی بلندمدت برای یادگیری و پیاده‌سازی (و هدف دوم: نمونه‌کار حرفه‌ای — Track Portfolio در ROADMAP):

- DDD
- Microservices
- Bounded Context
- Aggregate Root / Entity / Value Object
- Clean Architecture
- CQRS
- REST
- gRPC
- RabbitMQ
- PostgreSQL
- MongoDB
- Redis
- Ocelot
- Docker / Docker Compose
- Outbox / Inbox
- Saga
- Eventual Consistency
- Observability
- Resilience

---

## Bounded Contextهای شناسایی‌شده
هر Bounded Context یک سرویس مستقل با دیتابیس خودش ([ADR-0002](adr/0002-microservices-by-bounded-context.md)، [ADR-0008](adr/0008-postgresql-efcore-database-per-service.md)):

- Catalog
- Pricing
- Basket
- Ordering *(تمرکز فعلی)*
- Inventory
- Payment
- Fulfillment
- Notification
- Customer
- Identity

---

## Framework اختصاصی

در `SalesPlatform` از Framework شخصی استفاده می‌شود و مفاهیم پایه آن دوباره ساخته نمی‌شوند ([ADR-0012](adr/0012-framework-monorepo-project-reference.md)، جایگزین [ADR-0005](adr/0005-in-house-framework-as-shared-kernel.md)).
- **سورس:** داخل همین ریپو، در `src/Framework/` با تست‌های `tests/Framework/`.
  - ریپوی جدای `github.com/akoo-kurdnejad/Framework` با `git subtree add` و تاریخچه کامل وارد شد (Merge commit `4c2868f`، از `master` آن ریپو در `29f998b`).
- **مصرف:** `ProjectReference`، نه پکیج NuGet. `nuget-local/` و منبع محلی NuGet حذف شدند. تغییر Framework بدون Pack و نسخه‌گذاری در همان Build دیده می‌شود.
- **Build سخت‌گیرانه‌تر:** `src/Framework/Directory.Build.props` (`TreatWarningsAsErrors`، `latest-recommended`، XML docs، `IsPackable`) و `src/Framework/.editorconfig` (CA2007 روشن، CA1711 خاموش).
- **منتقل نشدند:** `Framework.Core` و `Framework.Messaging.Abstractions` (خالی بودند)، `Framework.sln`، CI و `global.json` ریپوی قدیمی.

### `Framework.Domain` (پکیج `FrameworkDomainLibrary`)
- `Entity<TId>`
- `AggregateRoot<TId>` (`RaiseDomainEvent`، `SequenceNumber`)
- `IAggregateRoot` (`DomainEvents`، `ClearDomainEvents`)
- `ValueObject`
- `Id<TValue>`
- `IDomainEvent` (`EventId`، `OccurredOnUtc`، `Version`، `SequenceNumber`)
- `DomainEvent`
- `IBusinessRule`
- `BusinessRuleGuard`
- `BusinessRuleValidationException`
- `DomainException`

### `Framework.Application` (پکیج `FrameworkApplicationLibrary`)
- `ICommand`
- `ICommand<TResult>`
- `ICommandHandler`
- `ICommandBus` (+ پیاده‌سازی `AutofacCommandBus`)
- `IQuery<TResult>`
- `IQueryHandler`
- `IQueryBus` (+ پیاده‌سازی `AutofacQueryBus`)
- `IDomainEventHandler`
- `IDomainEventDispatcher`
- `ValidationCommandHandlerDecorator<>` / `<,>` و `ValidationQueryHandlerDecorator<,>` (FluentValidation)
- `IUnitOfWork` (`CommitAsync`)
- `CqrsModule` (Autofac: ثبت `ICommandBus`، `IQueryBus`، Command handlerها، Validatorها و Decoratorهای اعتبارسنجی برای یک Assembly؛ Query handlerها را Scan نمی‌کند، چون در لایه DataAccess هستند؛ نام قبلی `OrderingApplicationModule`)

> **بدون تکرار:** Ordering از Decorator، `IUnitOfWork` (`CommitAsync`) و `CqrsModule` فریم‌ورک استفاده می‌کند. `OrderingApplicationModule` در Ordering فقط `CqrsModule` را ثبت می‌کند.
> قواعد Framework با `tests/Framework/Framework.ArchitectureTests` اجرا می‌شوند.
>
> Messaging abstractions (فاز 2) هر وقت لازم شد به‌صورت پروژه جدید در `src/Framework/` ساخته می‌شود.

---

## معماری و ساختار لایه‌ها

### جریان داده و DTOها
DTOهای API یا Application وارد Domain نمی‌شوند ([ADR-0007](adr/0007-dtos-never-enter-domain.md)):

```text
API (Request / Response)
       ↓
Application (Command / Query / Result)
       ↓
Domain (Entity / ValueObject / Aggregate / BusinessRule)
```

- Mapping در Handler و به‌صورت دستی انجام می‌شود: DTO ← Value Object / ID قوی ← نوع ورودی Domain (مثلاً `OrderItemInput`).
- Domain هیچ نوعی از Application یا API نمی‌شناسد.
- خروجی Query مستقیم به DTO Project می‌شود، نه Entity.
- در WebApi، Request/Response جدا از Command تعریف می‌شود. Command مستقیم به‌عنوان Body استفاده نمی‌شود.

### لایه‌های هر سرویس
وابستگی فقط به سمت داخل است ([ADR-0003](adr/0003-clean-architecture-layering.md)):

```text
EndPoints/<Ctx>.WebApi                    Host، Composition Root (Autofac)، Health check، OpenAPI، (Controllerها)
Infrastructure/<Ctx>.DataAccess           EF Core، Configurationها، Repository، UnitOfWork، Outbox interceptor، Migration، Query handler و ردیف‌های خواندنی
ApplicationCore/<Ctx>.ApplicationService  Command/Query، Command handler، Validator، DTO، Autofac module (CqrsModule فریم‌ورک)
ApplicationCore/<Ctx>.Domain              Aggregate، Entity، ValueObject، DomainEvent، State، IRepository
```
`WebApi → DataAccess → ApplicationService → Domain`. Domain فقط به `Framework.Domain` وابسته است.

### قراردادهای کلیدی
- **Aggregate:** سازنده `private` + Factory `Create(...)` با چک Invariantها؛ شناسه‌های قوی (`OrderId : Id<Guid>`)؛ نقض Invariant ← `DomainException` با پیام انگلیسی ([ADR-0004](adr/0004-ddd-tactical-patterns.md)).
- **CQRS:** Command ← `ICommandBus` ← Handler ← Repository/Aggregate ← `IUnitOfWork.CommitAsync` (همه از Framework). اعتبارسنجی با Decorator عمومی Autofac فریم‌ورک (FluentValidation، پیام فارسی) ([ADR-0006](adr/0006-cqrs-command-query-handlers.md)، [ADR-0010](adr/0010-autofac-di-container.md)).
  Query ← `IQueryBus` ← Query handler در DataAccess ← ردیف‌های خواندنی (`ToView` روی همان جدول‌ها، `AsNoTracking`) ← DTO؛ بدون Aggregate و Repository (Architecture test).
- **چرخه عمر سفارش:** State Pattern ([ADR-0011](adr/0011-order-lifecycle-state-pattern.md) + Amendment 1 تا 3). گذار به وضعیتی که سفارش در آن است (لغو دوباره، تأیید دوباره) بی‌اثر است: بدون رویداد دوم و بدون تغییر نسخه. فقط `Status` ذخیره می‌شود. شیء State داخل `Order` به‌صورت Lazy از آن ساخته می‌شود (`State => _state ??= OrderState.From(Status)`)، پس هر مسیر بارگذاری بدون کمک Repository درست کار می‌کند.
- **Optimistic concurrency:** `Order.Version` (`long`) یک Concurrency token است. `AggregateVersionInterceptor` با تغییر **هر** جزء Aggregate (ریشه، آیتم یا Owned type) نسخه ریشه را یکی زیاد می‌کند. سفارش جدید نسخه 1 می‌گیرد و Conflict به `DbUpdateConcurrencyException` منجر می‌شود.
  `Version` در `Order` تعریف شده، نه در Framework، چون `AggregateRoot` در Framework اصلاً `Version` ندارد (فقط `SequenceNumber`).
- **رویدادها:** Interceptor در `SaveChanges`، Domain eventها را در همان تراکنش در `OutboxMessages` ذخیره می‌کند. `Id` = `EventId` و `EventType` = `FullName` ([ADR-0009](adr/0009-transactional-outbox-inbox.md)).
- **دیتابیس:** Schema `Ordering`، پول `numeric(18,2)`، زمان `timestamptz`، Payload `jsonb`، Owned typeها `NOT NULL`.
- **زمان:** `TimeProvider` تزریق می‌شود؛ `DateTime.UtcNow` در Domain/Application ممنوع.
- **Secret:** رمز دیتابیس در user-secrets؛ هرگز در `appsettings` یا git.

---

## Milestoneهای انجام‌شده

### Ordering — Domain
- [x] Aggregate `Order` + `OrderItem`؛ Value Objectهای `Money`، `Quantity`، `Address`؛ شناسه‌های قوی
- [x] Domain eventها: `OrderPlaced` / `Confirmed` / `Cancelled` / `Rejected`
- [x] State Pattern برای Pending، Confirmed، Shipped، Completed، Cancelled، Rejected (`SetState` حالا `Status` را هم به‌روز می‌کند)
- [x] `AddItem` از مسیر State؛ ادغام اقلام تکراری؛ قانون یک ارز واحد

### Ordering — Application
- [x] `PlaceOrderCommand` + Handler + Validator (آدرس ارسال و صورت‌حساب، طول فیلدها هم‌خوان با دیتابیس)
- [x] Decorator اعتبارسنجی، `IUnitOfWork` و `CqrsModule` از Framework؛ `ICommandBus` از Container واقعی Resolve می‌شود (ادغام Framework، بخش 2)
- [x] **Spec 001 / T4، Idempotency** ([ADR-0013](adr/0013-idempotent-commands.md)): `Framework.Application.Idempotency` (Fingerprint v1، Context، Store، Decorator؛ زنجیره Validation → Idempotency → Handler)، `PlaceOrderCommand : IIdempotentCommand`، سقف اقلام و تعداد و قاعده قلم تکراری در Validator و Domain.
  جدول `IdempotencyRecords` (Migration `AddIdempotencyRecords`) در همان `SaveChanges` سفارش و Outbox؛ درخواست هم‌زمان روی کلید اصلی منتظر می‌ماند و همان نتیجه را می‌گیرد.
- [x] **Spec 002 / T5:** `GetOrderByIdQuery` و `GetCustomerOrdersQuery` (Handler در DataAccess)، `CancelOrderCommand` (دلیل اختیاری، حداکثر 500 نویسه) و `ConfirmOrderCommand`، هر دو با `ExpectedVersion` اختیاری. `OrderNotFoundException` و `OrderVersionMismatchException` (نه `DomainException`).

### Ordering — DataAccess
- [x] `OrderingDbContext`، Configurationها، `OrderRepository`، `UnitOfWork`
- [x] Outbox/Inbox: جدول‌ها و `OutboxDomainEventInterceptor` (ثبت‌شده در DI)
- [x] Migrationها: `initial`، `add_outbox_inbox`، `RequiredOwnedColumnsAndProvince` — هر سه روی `Ordering_DB` اعمال شده‌اند
- [x] **فاز 1 / T1** (در `master`، `05abe85` و `8bf7d6a`): بازسازی Lazy State، حذف `RestoreState` و Annotation بی‌اثر `OrderStateRestoration`، Optimistic concurrency با `Version` + `AggregateVersionInterceptor`.
  Migration `AddOrderVersionConcurrencyToken` (`ADD "Version" bigint NOT NULL DEFAULT 0`) روی `Ordering_DB` اعمال شده است (2026-12-03). هر چهار Migration اعمال شده‌اند.
- [x] **Spec 002:** ردیف‌های خواندنی `OrderReadRow` و `OrderItemReadRow` (بدون Migration؛ `ReadRowModelTests` آن‌ها را با مدل نوشتن مقایسه می‌کند) و Migration `AddOrdersCustomerListIndex` (`CREATE INDEX CONCURRENTLY`، بیرون از تراکنش).
  این Migration روی `Ordering_DB` محلی اعمال شده است (2026-12-24).
- [x] **دلیل لغو و رد در سفارش** ([ADR-0011](adr/0011-order-lifecycle-state-pattern.md) Amendment 4، Backlog فاز 1): `Order.ClosureReason` فقط در گذار واقعی ثبت می‌شود؛
  Trim، «خالی یعنی null» و سقف 500 در Aggregate (برای `Reject` از Saga هم). Migration `AddOrderClosureReason`: ستون nullable `varchar(500)` و backfill با SQL از
  رویدادهای لغو و رد در Outbox، بدون تغییر `Version` و بی‌اثر در اجرای دوباره (`ClosureReasonBackfillTests` روی PostgreSQL). `GET /api/orders/{id}` فیلد `closureReason` دارد، فهرست نه.
  **روی `Ordering_DB` محلی اعمال نشده است.**

### Ordering — WebApi / زیرساخت توسعه
- [x] Host با Autofac، Health check PostgreSQL (`/health`)، OpenAPI، اجرای Migration در Development
- [x] **Spec 001 / T3** ([ADR-0017](adr/0017-api-error-contract-problem-details.md)): `POST /api/orders` با Minimal API (`Controllers/` حذف شد)، زنجیره `IExceptionHandler` با URNهای ثابت و `traceId` (400، 409، 413، 422، 500)، سقف بدنه 256 KB، `x-internal` در OpenAPI.
  `UnsupportedOrderStatusException` → 500 ([ADR-0011](adr/0011-order-lifecycle-state-pattern.md) Amendment 2).
- [x] تست‌ها پس از Spec 001: **261 تست**، همه سبز با Docker (Domain 60، Framework.Domain 12، Framework.Application 35، ApplicationService 29، DataAccess 9، WebApi 28، Architecture 13، Framework.Architecture 9، Integration 66).
  Integration شامل تست‌های HTTP برای Story 1 تا 6 و SC-001 تا SC-004 است، از جمله 10 درخواست واقعاً هم‌زمان با یک کلید و مسیر Conflict قطعی.
- [x] **Spec 002 / T5** ([ADR-0017](adr/0017-api-error-contract-problem-details.md) Amendment 2): `GET /api/orders/{id}` (با `ETag`)، `GET /api/orders?customerId=&page=&pageSize=`، `POST /api/orders/{id}/cancel` و `/confirm` (با `If-Match` اختیاری)، همه داخلی؛ 404 و 412 در زنجیره `IExceptionHandler`. مسیر نه‌مرحله‌ای در `Ordering.WebApi.http`.
- [x] تست‌ها پس از Spec 002: **520 تست**، همه سبز با Docker (Domain 63، Framework.Domain 12، Framework.Application 42، ApplicationService 75، DataAccess 14، WebApi 117، Architecture 16، Framework.Architecture 9، Integration 172).
  Integration شامل قرارداد خطای هر هفت دسته از HTTP (400، 404، 409، 412، 413، 422، 500) و لغو و تأیید واقعاً هم‌زمان (یکی 200، دیگری 409) است.
- [x] تست‌ها پس از دلیل لغو و رد: **547 تست**، همه سبز با Docker (Domain 82، Framework.Domain 12، Framework.Application 42، ApplicationService 76، DataAccess 15، WebApi 118، Architecture 16، Framework.Architecture 9، Integration 177).
- [x] **T6 Observability** ([ADR-0014](adr/0014-observability-opentelemetry-serilog.md)، [ADR-0017](adr/0017-api-error-contract-problem-details.md) Amendment 3): Trace و Metric با OpenTelemetry، Log با Serilog، `/health` بدون Span و لاگ، لاگ Error و `error.type` فقط برای 5xx، `traceId` خالص در ProblemDetails.
- [x] تست‌ها پس از T6: **586 تست**، همه سبز با Docker (Domain 82، Framework.Domain 12، Framework.Application 42، ApplicationService 76، DataAccess 15، WebApi 154، Architecture 16، Framework.Architecture 9، Integration 180).
- [x] Central Package Management، `Directory.Build.props`، `.editorconfig`، `global.json`، `nuget.config` (فقط nuget.org؛ `nuget-local/` با ادغام Framework حذف شد)
- [x] CI در GitHub Actions (restore / build / test + Coverage)، روی Ubuntu سبز (2026-12-03)؛ `dotnet-ef` به‌عنوان Local tool
- [x] تاریخچه git: کارها در ۴ Commit منطقی ثبت و Push شدند (`b3b56b0` build، `89fddd5` fix، `ab839a9` test، `28705cb` docs). هر Commit جداگانه build و تست شده است.
- [x] **فاز 1 / T2، زیرساخت تست** (در `master`): ۱۰۷ تست، همه همیشه اجرا می‌شوند (هیچ Skip):
  - Domain ۵۸، Validator ۷، WebApi ۳ (Composition root).
  - DataAccess ۵: DI و Outbox interceptor، به‌علاوه تست مدل EF که هر `IAggregateRoot` یک `Version` از نوع `long` با `IsConcurrencyToken` داشته باشد.
  - **Architecture ۱۰** (ArchUnitNET): جهت وابستگی لایه‌ها، Domain بدون EF، هیچ DTO در امضای عمومی Domain. هر قاعده یک Self-test دارد.
  - **Integration ۲۴** روی **Testcontainers** (`postgres:17-alpine`): یک Container برای کل اجرا، Migrationها یک بار از صفر، Respawn قبل از هر تست. شامل Round-trip، نسخه‌گذاری، Conflict هم‌زمان و بارگذاری از هر مسیر.
  - InMemory provider و `ORDERING_TEST_CONNECTION` حذف شدند. تست‌های Postgres به Docker نیاز دارند؛ بدون Docker با پیام صریح Fail می‌شوند (نه Skip).
  - CI روی `ubuntu-latest` همه را اجرا می‌کند (Docker موجود است). Workflow فقط `timeout-minutes` و گام تشخیصی `docker version` گرفت.
  - زمان کل `dotnet test` (گرم، پس از Build): قبل ۷.۶ ثانیه (۹۵ تست با DB خارجی) ← بعد حدود ۱۵ ثانیه (۱۰۷ تست با Container). اجرای اول برای Pull تصویر حدود ۲ دقیقه.
- [x] مستندات: ADR 0001 تا 0011، `ROADMAP.md`، `CLAUDE.md`، `README.md`، تکمیل همین فایل

---

## وضعیت فعلی و محدودیت‌های شناخته‌شده
- **Outbox منتشر نمی‌شود:** Worker انتشار وجود ندارد و ردیف‌ها جمع می‌شوند (فاز 2.4). Inbox هنوز استفاده نمی‌شود (فاز 2.5).
- **Stateهای Saga نداریم:** `StockReserved` / `AwaitingPayment` / `PaymentSuccess` / `PaymentFailed` / `StockFailed` کلاس State ندارند. سفارش با این وضعیت‌ها بارگذاری می‌شود، اما هر رفتاری روی آن خطا می‌دهد (فاز 4).
- **`SequenceNumber` (Framework):** ذخیره نمی‌شود و پس از بارگذاری از صفر شروع می‌شود. پیشنهاد: انتقال `Version` به `AggregateRoot` در Framework (حالا داخل همین ریپو) و تصمیم درباره `SequenceNumber` در همان تغییر.
- **Framework.Application به Autofac وابسته است** (`AutofacCommandBus`، `CqrsModule`). Follow-up در ADR-0012 و Backlog: جداکردن به `Framework.Autofac`.
- **`Ordering.DataAccess` به `Ordering.ApplicationService` وابسته است و باید بماند:** Query handlerها Queryها و DTOهای آن را می‌گیرند و برمی‌گردانند (ADR-0006). Self-test در `LayerDependencyTests` این وابستگی را می‌سنجد.
- **Observability:** فقط Backend محلی (`grafana/otel-lgtm`، برای Dev و Demo) داریم. نسبت Sampling همه سرویس‌ها باید تا فاز 4 یکی بماند، وگرنه سرویسی که نسبت بیشتری دارد Trace بی‌ریشه ثبت می‌کند (ADR-0014، پیامدها). در فهرست سفارش‌ها، شمارش اقلام برای ردیف‌هایی هم اجرا می‌شود که `OFFSET` رد می‌کند (Backlog فاز 1).
- **امنیت:** قیمت و نام کالا از Request می‌آیند و Endpoint تا ساخت Basket/Pricing «داخلی» است.
- **امنیت:** خواندن، فهرست، لغو و تأیید احراز هویت ندارند؛ هر فراخواننده‌ای هر سفارشی را می‌بیند یا تغییر می‌دهد و `customerId` از QueryString می‌آید (IDOR تا فاز 5). همه «داخلی» و با `x-internal` در OpenAPI.
- **امنیت:** پسورد قدیمی Postgres که در تاریخچه git ریپوی عمومی است، از 2026-12-03 بی‌اعتبار است (Rotate شد، فاز 0.2).

---

## فاز فعال و قدم بعدی
جزئیات کامل، DoD و فازهای بعدی: **[ROADMAP.md](ROADMAP.md)**

1. **فاز 0 (Housekeeping):** ✅ Commitهای منطقی، ✅ CI سبز، ✅ CHECKPOINT کامل و به‌روز. ✅ 0.2، Rotate پسورد Postgres (2026-12-03).
2. **فاز 1** ([plan](plans/phase-1.md)): ✅ T1 State + Concurrency ← ✅ T2 Testcontainers + Architecture tests ← ✅ ادغام Framework (بخش 1 و 2) ← ✅ Spec Kit + Constitution ← **✅ T3+T4 (Spec 001)** `POST /api/orders` + ProblemDetails + Idempotency (هر شش گروه ✅، Merge در `master`؛ [tasks](../specs/001-place-order-api/tasks.md)) ← **✅ T5 (Spec 002)** Query و Cancel/Confirm (هر نُه گروه ✅، Merge در `master`؛ [tasks](../specs/002-order-queries-lifecycle/tasks.md)) ← **✅ T6 Observability** (در انتظار Commit) ← خروجی Portfolio فاز 1 (بعدی).

---

## اسناد مرتبط
- [ROADMAP.md](ROADMAP.md): فازها، DoD و Track Portfolio
- [adr/](adr/README.md): دلیل تصمیم‌های معماری (0001 تا 0011) و فهرست ADRهای آینده
- [../CLAUDE.md](../CLAUDE.md): راهنمای کار در ریپو، دستورها، Gotchaها
- [../README.md](../README.md): راه‌اندازی پروژه
