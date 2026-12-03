# SalesPlatform — Development Checkpoint

> **AI Continuation Instructions:** Read this file as the single source of truth for project vision, architectural boundaries, custom Framework contracts, completed milestones, and active implementation phase. Do not restart from scratch or re-litigate settled design choices (reasoning: [adr/](adr/README.md)). Resume directly from the active phase and next step in [ROADMAP.md](ROADMAP.md). Respond in Persian.

- **Last Updated:** 2026-12-03
- **Active Bounded Context:** `Ordering`
- **Current Phase:** فاز 0 (Housekeeping) انجام شده، به‌جز 0.2 (Rotate پسورد) ← **قدم بعدی: فاز 1، تکمیل Vertical Slice سرویس Ordering** ([ROADMAP](ROADMAP.md))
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

در `SalesPlatform` از Framework شخصی استفاده می‌شود و مفاهیم پایه آن دوباره ساخته نمی‌شوند ([ADR-0005](adr/0005-in-house-framework-as-shared-kernel.md)).
- **سورس:** `D:\Framework\Framework` (ریپوی جدا: `github.com/akoo-kurdnejad/Framework`)
- **مصرف:** پکیج NuGet نسخه `1.0.0` از پوشه `nuget-local/` همین ریپو (`nuget.config`).
- **هشدار:** هر تغییر در Framework نیاز به **نسخه جدید** دارد؛ با همان `1.0.0`، Cache محلی NuGet نسخه قدیمی را نگه می‌دارد.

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

### سایر بخش‌های Framework
- `Framework.Core` *(فعلاً خالی)*
- `Framework.Messaging.Abstractions` *(فعلاً خالی — محل Publisher/Consumer در فاز 2)*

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
ApplicationCore/<Ctx>.ApplicationService  Command/Query، Handler، Validator، DTO، IUnitOfWork
ApplicationCore/<Ctx>.Domain              Aggregate، Entity، ValueObject، DomainEvent، State، IRepository
```
`WebApi → DataAccess → ApplicationService → Domain`. Domain فقط به `Framework.Domain` وابسته است.

### قراردادهای کلیدی
- **Aggregate:** سازنده `private` + Factory `Create(...)` با چک Invariantها؛ شناسه‌های قوی (`OrderId : Id<Guid>`)؛ نقض Invariant ← `DomainException` با پیام انگلیسی ([ADR-0004](adr/0004-ddd-tactical-patterns.md)).
- **CQRS:** Command ← Handler ← Repository/Aggregate ← `IUnitOfWork`. اعتبارسنجی با Decorator عمومی Autofac (FluentValidation، پیام فارسی) ([ADR-0006](adr/0006-cqrs-command-query-handlers.md)، [ADR-0010](adr/0010-autofac-di-container.md)).
- **چرخه عمر سفارش:** State Pattern. `Status` ذخیره و `_state` با `RestoreState` بازسازی می‌شود ([ADR-0011](adr/0011-order-lifecycle-state-pattern.md)).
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
- [x] `ValidationCommandHandlerDecorator` + `OrderingApplicationModule` (Autofac)

### Ordering — DataAccess
- [x] `OrderingDbContext`، Configurationها، `OrderRepository`، `UnitOfWork`
- [x] Outbox/Inbox: جدول‌ها و `OutboxDomainEventInterceptor` (ثبت‌شده در DI)
- [x] Migrationها: `initial`، `add_outbox_inbox`، `RequiredOwnedColumnsAndProvince` — هر سه روی `Ordering_DB` اعمال شده‌اند

### Ordering — WebApi / زیرساخت توسعه
- [x] Host با Autofac، Health check PostgreSQL (`/health`)، OpenAPI، اجرای Migration در Development
- [x] Central Package Management، `Directory.Build.props`، `.editorconfig`، `global.json`، `nuget.config` + `nuget-local/`
- [x] CI در GitHub Actions (restore / build / test + Coverage)، روی Ubuntu سبز (2026-12-03)؛ `dotnet-ef` به‌عنوان Local tool
- [x] تاریخچه git: کارها در ۴ Commit منطقی ثبت و Push شدند (`ea353fd` build، `b329fa1` fix، `c232e09` test، `2e0683d` docs). هر Commit جداگانه build و تست شده است.
- [x] تست‌ها: ۴۵ تست (Domain، Validator، EF round-trip، Composition root، Integration روی Postgres واقعی — اختیاری با `ORDERING_TEST_CONNECTION`)
- [x] مستندات: ADR 0001 تا 0011، `ROADMAP.md`، `CLAUDE.md`، `README.md`، تکمیل همین فایل

---

## وضعیت فعلی و محدودیت‌های شناخته‌شده
- **Endpoint نداریم:** `Controllers/` خالی است و `ICommandBus` ثبت نشده (فاز 1.1).
- **خطا به ProblemDetails نگاشت نمی‌شود:** `ValidationException` و `DomainException` الان 500 برمی‌گردانند (فاز 1.2).
- **Outbox منتشر نمی‌شود:** Worker انتشار وجود ندارد و ردیف‌ها جمع می‌شوند (فاز 2.4). Inbox هنوز استفاده نمی‌شود (فاز 2.5).
- **Stateهای Saga نداریم:** `StockReserved` / `AwaitingPayment` / `PaymentSuccess` / `PaymentFailed` / `StockFailed` کلاس State ندارند و `RestoreState` برایشان خطا می‌دهد (فاز 4).
- **بازسازی State:** فقط `OrderRepository.GetByIdAsync` آن را انجام می‌دهد (فاز 1.9).
- **`SequenceNumber` و `Version`:** Aggregate ذخیره نمی‌شوند. Concurrency هم نداریم (فاز 1.4).
- **امنیت:** قیمت و نام کالا از Request می‌آیند و Endpoint تا ساخت Basket/Pricing «داخلی» است.
- **امنیت:** پسورد قدیمی Postgres در تاریخچه git ریپوی **عمومی** است و باید Rotate شود (فاز 0.2).

---

## فاز فعال و قدم بعدی
جزئیات کامل، DoD و فازهای بعدی: **[ROADMAP.md](ROADMAP.md)**

1. **فاز 0 (Housekeeping):** ✅ Commitهای منطقی، ✅ CI سبز، ✅ CHECKPOINT کامل و به‌روز. ⏳ **باقی‌مانده: 0.2، Rotate پسورد Postgres** (کار مالک پروژه؛ ریپو عمومی است).
2. **فاز 1 (قدم بعدی):** `POST /api/orders` با `ICommandBus`، ProblemDetails، Idempotency-Key، Query side، Cancel/Confirm، Observability پایه، Testcontainers، Architecture tests.

---

## اسناد مرتبط
- [ROADMAP.md](ROADMAP.md): فازها، DoD و Track Portfolio
- [adr/](adr/README.md): دلیل تصمیم‌های معماری (0001 تا 0011) و فهرست ADRهای آینده
- [../CLAUDE.md](../CLAUDE.md): راهنمای کار در ریپو، دستورها، Gotchaها
- [../README.md](../README.md): راه‌اندازی پروژه
