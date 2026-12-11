# SalesPlatform — Development Checkpoint

> **AI Continuation Instructions:** Read this file as the single source of truth for project vision, architectural boundaries, custom Framework contracts, completed milestones, and active implementation phase. Do not restart from scratch or re-litigate settled design choices (reasoning: [adr/](adr/README.md)). Resume directly from the active phase and next step in [ROADMAP.md](ROADMAP.md). Respond in Persian.

- **Last Updated:** 2026-12-10
- **Active Bounded Context:** `Ordering`
- **Current Phase:** فاز 1، Vertical Slice سرویس Ordering ([plan](plans/phase-1.md)).
  - ✅ T1 (State + Concurrency)، ✅ T2 (زیرساخت تست)، ✅ ادغام Framework در Monorepo (بخش 1 و 2، [ADR-0012](adr/0012-framework-monorepo-project-reference.md))، ✅ راه‌اندازی Spec Kit 1.4.7 و Constitution v1.0.0: همه در `master`.
  - **فعال: Spec 001** (T3+T4، ثبت سفارش از HTTP با Idempotency) با Spec Kit، روی Branch `feature/phase1-t3-place-order-api`.
    - Spec، Plan و Tasks آماده‌اند: [`specs/001-place-order-api/`](../specs/001-place-order-api/) (74 Task در شش گروه).
    - [ADR-0013](adr/0013-idempotent-commands.md) (Idempotency) و [ADR-0017](adr/0017-api-error-contract-problem-details.md) (قرارداد خطای HTTP و Minimal API): Accepted.
    - [ADR-0011](adr/0011-order-lifecycle-state-pattern.md) Amendment 2: `UnsupportedOrderStatusException` → 500.
    - **پیاده‌سازی:** ✅ T001 و گروه 1 (Domain و قواعد ورودی؛ Commit `fc2698e`). ✅ گروه 2 (T012–T022، Framework Idempotency: `IIdempotentCommand`، Fingerprint، `IdempotencyContext`، `IIdempotencyStore`، Decorator و ثبت در `CqrsModule` با زنجیره Validation → Idempotency → Handler؛ Commit `08c9f52`). ✅ گروه 3 (T023–T039: `PlaceOrderCommand` Idempotent با قاعده `Idempotency-Key`، جدول `IdempotencyRecords` و Migration `AddIdempotencyRecords`، `IdempotencyStore`، `UnitOfWork` با ذخیره اتمیک سابقه و ترجمه `23505`) روی Branch انجام شده؛ Build و Test کل Solution با Docker سبز (209 تست)؛ منتظر Review در چت برنامه‌ریزی و Commit مالک.
  - **قدم بعدی دقیق:** Review گروه 3 در چت برنامه‌ریزی و Commit آن؛ سپس `/speckit-implement` گروه 4 (T040–T056: WebApi، Minimal API، ProblemDetails و OpenAPI داخلی) روی همین Branch.
    - بعد از هر گروه: Review و Commit جدا (Build و Test کل Solution با Docker سبز).
    - گروه‌های 2 (Framework Idempotency) و 3 (DataAccess، Migration، UnitOfWork) قبل از Commit در چت برنامه‌ریزی Review شوند.
  - Follow-up: `Framework.Autofac` (Backlog phase-1).
  - فاز 0 کامل است.
- **CI:** سبز روی `master` ([GitHub Actions](https://github.com/akoo-kurdnejad/SalesPlatform/actions))
- **Tech Stack:** .NET 10، EF Core 10 (`Npgsql`)، PostgreSQL 15 (Docker Desktop)، Autofac، FluentValidation، xUnit — DDD / Clean Architecture / CQRS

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
- `IQueryBus`
- `IDomainEventHandler`
- `IDomainEventDispatcher`
- `ValidationCommandHandlerDecorator<>` / `<,>` (FluentValidation)
- `IUnitOfWork` (`CommitAsync`)
- `CqrsModule` (Autofac: ثبت `ICommandBus`، Handlerها، Validatorها و Decorator اعتبارسنجی برای یک Assembly؛ نام قبلی `OrderingApplicationModule`)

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
Infrastructure/<Ctx>.DataAccess           EF Core، Configurationها، Repository، UnitOfWork، Outbox interceptor، Migration
ApplicationCore/<Ctx>.ApplicationService  Command/Query، Handler، Validator، DTO، Autofac module (CqrsModule فریم‌ورک)
ApplicationCore/<Ctx>.Domain              Aggregate، Entity، ValueObject، DomainEvent، State، IRepository
```
`WebApi → DataAccess → ApplicationService → Domain`. Domain فقط به `Framework.Domain` وابسته است.

### قراردادهای کلیدی
- **Aggregate:** سازنده `private` + Factory `Create(...)` با چک Invariantها؛ شناسه‌های قوی (`OrderId : Id<Guid>`)؛ نقض Invariant ← `DomainException` با پیام انگلیسی ([ADR-0004](adr/0004-ddd-tactical-patterns.md)).
- **CQRS:** Command ← `ICommandBus` ← Handler ← Repository/Aggregate ← `IUnitOfWork.CommitAsync` (همه از Framework). اعتبارسنجی با Decorator عمومی Autofac فریم‌ورک (FluentValidation، پیام فارسی) ([ADR-0006](adr/0006-cqrs-command-query-handlers.md)، [ADR-0010](adr/0010-autofac-di-container.md)).
- **چرخه عمر سفارش:** State Pattern ([ADR-0011](adr/0011-order-lifecycle-state-pattern.md) + Amendment 1). فقط `Status` ذخیره می‌شود. شیء State داخل `Order` به‌صورت Lazy از آن ساخته می‌شود (`State => _state ??= OrderState.From(Status)`)، پس هر مسیر بارگذاری بدون کمک Repository درست کار می‌کند.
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

### Ordering — DataAccess
- [x] `OrderingDbContext`، Configurationها، `OrderRepository`، `UnitOfWork`
- [x] Outbox/Inbox: جدول‌ها و `OutboxDomainEventInterceptor` (ثبت‌شده در DI)
- [x] Migrationها: `initial`، `add_outbox_inbox`، `RequiredOwnedColumnsAndProvince` — هر سه روی `Ordering_DB` اعمال شده‌اند
- [x] **فاز 1 / T1** (در `master`، `05abe85` و `8bf7d6a`): بازسازی Lazy State، حذف `RestoreState` و Annotation بی‌اثر `OrderStateRestoration`، Optimistic concurrency با `Version` + `AggregateVersionInterceptor`.
  Migration `AddOrderVersionConcurrencyToken` (`ADD "Version" bigint NOT NULL DEFAULT 0`) روی `Ordering_DB` اعمال شده است (2026-12-03). هر چهار Migration اعمال شده‌اند.

### Ordering — WebApi / زیرساخت توسعه
- [x] Host با Autofac، Health check PostgreSQL (`/health`)، OpenAPI، اجرای Migration در Development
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
- **Endpoint نداریم:** `Controllers/` خالی است. `ICommandBus` ثبت شده، اما هنوز چیزی از طریق آن Dispatch نمی‌شود (فاز 1 / T3).
- **خطا به ProblemDetails نگاشت نمی‌شود:** `ValidationException` و `DomainException` الان 500 برمی‌گردانند (فاز 1.2).
- **Outbox منتشر نمی‌شود:** Worker انتشار وجود ندارد و ردیف‌ها جمع می‌شوند (فاز 2.4). Inbox هنوز استفاده نمی‌شود (فاز 2.5).
- **Stateهای Saga نداریم:** `StockReserved` / `AwaitingPayment` / `PaymentSuccess` / `PaymentFailed` / `StockFailed` کلاس State ندارند. سفارش با این وضعیت‌ها بارگذاری می‌شود، اما هر رفتاری روی آن خطا می‌دهد (فاز 4).
- **Conflict هنوز به 409 نگاشت نمی‌شود:** `DbUpdateConcurrencyException` فعلاً 500 است (فاز 1 / T3).
- **`SequenceNumber` (Framework):** ذخیره نمی‌شود و پس از بارگذاری از صفر شروع می‌شود. پیشنهاد: انتقال `Version` به `AggregateRoot` در Framework (حالا داخل همین ریپو) و تصمیم درباره `SequenceNumber` در همان تغییر.
- **Framework.Application به Autofac وابسته است** (`AutofacCommandBus`، `CqrsModule`). Follow-up در ADR-0012 و Backlog: جداکردن به `Framework.Autofac`.
- **`Ordering.DataAccess` هنوز `ProjectReference` به `Ordering.ApplicationService` دارد،** اما از وقتی `UnitOfWork` به `IUnitOfWork` فریم‌ورک تکیه دارد، هیچ نوعی از آن استفاده نمی‌کند. می‌شود در یک تغییر جدا حذفش کرد.
- **امنیت:** قیمت و نام کالا از Request می‌آیند و Endpoint تا ساخت Basket/Pricing «داخلی» است.
- **امنیت:** پسورد قدیمی Postgres که در تاریخچه git ریپوی عمومی است، از 2026-12-03 بی‌اعتبار است (Rotate شد، فاز 0.2).

---

## فاز فعال و قدم بعدی
جزئیات کامل، DoD و فازهای بعدی: **[ROADMAP.md](ROADMAP.md)**

1. **فاز 0 (Housekeeping):** ✅ Commitهای منطقی، ✅ CI سبز، ✅ CHECKPOINT کامل و به‌روز. ✅ 0.2، Rotate پسورد Postgres (2026-12-03).
2. **فاز 1** ([plan](plans/phase-1.md)): ✅ T1 State + Concurrency ← ✅ T2 Testcontainers + Architecture tests ← ✅ ادغام Framework (بخش 1 و 2) ← ✅ Spec Kit + Constitution ← **T3+T4 (Spec 001)** `POST /api/orders` + ProblemDetails + Idempotency: Spec/Plan/Tasks آماده، پیاده‌سازی گروه‌به‌گروه (گروه 1، 2 و 3 ✅، گروه 4 بعدی) ([tasks](../specs/001-place-order-api/tasks.md)) ← T5 Query و Cancel/Confirm ← T6 Observability.

---

## اسناد مرتبط
- [ROADMAP.md](ROADMAP.md): فازها، DoD و Track Portfolio
- [adr/](adr/README.md): دلیل تصمیم‌های معماری (0001 تا 0011) و فهرست ADRهای آینده
- [../CLAUDE.md](../CLAUDE.md): راهنمای کار در ریپو، دستورها، Gotchaها
- [../README.md](../README.md): راه‌اندازی پروژه
