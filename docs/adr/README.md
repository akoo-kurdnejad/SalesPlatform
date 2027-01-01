# Architecture Decision Records (ADR)

این پوشه تصمیم‌های معماری SalesPlatform را ثبت می‌کند: **چه چیزی** تصمیم گرفته شد، **چرا**، و **چه پیامدی** دارد.
منبع اولیه: نسخه 2026-11 از `docs/CHECKPOINT.md` (تصمیم‌های اعلام‌شده؛ در تاریخچه git، در ستون «منبع»: Checkpoint) + کد موجود (تصمیم‌هایی که عملاً پیاده‌سازی شده‌اند).

## فهرست

| # | عنوان | وضعیت | منبع |
|---|---|---|---|
| [0001](0001-record-architecture-decisions.md) | ثبت تصمیم‌های معماری با ADR | Accepted | — |
| [0002](0002-microservices-by-bounded-context.md) | معماری Microservices بر اساس Bounded Context | Accepted | Checkpoint |
| [0003](0003-clean-architecture-layering.md) | لایه‌بندی Clean Architecture در هر سرویس | Accepted | Checkpoint + کد |
| [0004](0004-ddd-tactical-patterns.md) | الگوهای تاکتیکی DDD در لایه Domain | Accepted | Checkpoint + کد |
| [0005](0005-in-house-framework-as-shared-kernel.md) | Framework اختصاصی به‌عنوان Shared Kernel (NuGet) | Superseded by [ADR-0012](0012-framework-monorepo-project-reference.md) | Checkpoint + کد |
| [0006](0006-cqrs-command-query-handlers.md) | CQRS با Command/Query Handler و Bus | Accepted | Checkpoint + کد |
| [0007](0007-dtos-never-enter-domain.md) | DTOها وارد Domain نمی‌شوند | Accepted | Checkpoint |
| [0008](0008-postgresql-efcore-database-per-service.md) | PostgreSQL + EF Core، دیتابیس جدا برای هر سرویس | Accepted + Amendment 1 (2027-01-01: اجرای Migration در Development فقط با دستور مالک) | Checkpoint + کد |
| [0009](0009-transactional-outbox-inbox.md) | Transactional Outbox / Inbox برای رویدادها | Accepted (Outbox نوشتن) / Proposed (انتشار، Inbox) | Checkpoint + کد |
| [0010](0010-autofac-di-container.md) | Autofac به‌عنوان DI Container | Accepted | کد |
| [0011](0011-order-lifecycle-state-pattern.md) | مدل‌سازی چرخه عمر سفارش با State Pattern | Accepted + Amendment 1 (2026-12-03: بازسازی Lazy State) + Amendment 2 (2026-12-04: `UnsupportedOrderStatusException`) + Amendment 3 (2026-12-17: تکرار گذار بی‌اثر) + Amendment 4 (2026-12-24: دلیل لغو و رد در سفارش) | کد |
| [0012](0012-framework-monorepo-project-reference.md) | ادغام Framework در Monorepo با ProjectReference | Accepted (جایگزین 0005) | کد + ادغام Framework |
| [0013](0013-idempotent-commands.md) | Idempotency برای Commandهای ایجادکننده با Decorator و سابقه در همان تراکنش | Accepted | Spec 001 + phase-1 (T4) |
| [0014](0014-observability-opentelemetry-serilog.md) | Observability پایه با OpenTelemetry (Trace و Metric) و Serilog (Log) روی یک مقصد OTLP | Accepted | phase-1 (T6) |
| [0017](0017-api-error-contract-problem-details.md) | قرارداد خطای HTTP با ProblemDetails و Endpointها با Minimal API | Accepted + Amendment 1 (2026-12-11: سقف بدنه و `payload-too-large`) + Amendment 2 (2026-12-17: `not-found` و `precondition-failed`) + Amendment 3 (2026-12-24: `traceId` فقط Trace ID خالص) | Spec 001 + phase-1 (T3) |
| [0018](0018-spec-driven-development-with-spec-kit.md) | ادامه Spec-Driven Development با Spec Kit برای فیچرهای رفتاری | Accepted | ارزیابی بعد از T4 (phase-1) |

## ADRهای آینده (هنوز تصمیم‌گیری نشده)
در [ROADMAP](../ROADMAP.md#هدف-پروژه) به‌عنوان **هدف یادگیری** آمده‌اند، اما هنوز تصمیم مشخصی درباره‌شان گرفته نشده است. هر کدام هنگام شروع پیاده‌سازی یک ADR می‌گیرد.
شماره‌های رزروشده در [plan فاز 1](../plans/phase-1.md) و [ROADMAP](../ROADMAP.md): **0015** Message broker، **0016** Integration Event در برابر Domain Event.

- Message broker و قرارداد پیام‌ها بین سرویس‌ها (RabbitMQ — و انتخاب کتابخانه: خام / MassTransit)
- هماهنگی فرایند سفارش بین سرویس‌ها (Saga: Orchestration یا Choreography)
- ارتباط همزمان بین سرویس‌ها (REST یا gRPC، و کجا کدام)
- API Gateway (Ocelot)
- Cache (Redis) و Read model (MongoDB) — کدام سرویس‌ها و چرا
- Resilience (Retry، Circuit breaker، Timeout)؛ Observability پایه در [ADR-0014](0014-observability-opentelemetry-serilog.md) تصمیم گرفته شد
- Identity / احراز هویت و مجوزدهی

## قواعد
- شماره‌ها ترتیبی و تغییرناپذیرند. ADR پذیرفته‌شده ویرایش محتوایی نمی‌شود؛ برای تغییر تصمیم، ADR جدید بنویسید و قبلی را `Superseded by ADR-XXXX` کنید.
- **Amendment** فقط وقتی کافی است که **تصمیم اصلی برقرار بماند** و فقط جزئیات پیاده‌سازی یا یکی از بندهای آن عوض شود (مثال: ADR-0011، که State Pattern ماند و مکانیزم بازسازی State عوض شد).
  - متن اصلی دست نمی‌خورد. یک بخش `## Amendment N (تاریخ): عنوان` به انتهای سند اضافه می‌شود، با زمینه، تصمیم جایگزین، گزینه‌ها، پیامدها و اعتبارسنجی.
  - خط «وضعیت» به آن اشاره می‌کند و ستون وضعیت این فهرست هم به‌روز می‌شود.
  - اگر خودِ تصمیم عوض شود، ADR جدید لازم است، نه Amendment.
- قالب: [`0000-template.md`](0000-template.md).
- وضعیت‌ها: `Proposed` → `Accepted` → (`Deprecated` | `Superseded`).
