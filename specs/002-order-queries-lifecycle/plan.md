# Implementation Plan: خواندن سفارش‌ها و لغو و تأیید سفارش از طریق API

**Branch**: `feature/phase1-t5-order-queries-lifecycle` | **Date**: 2026-12-17 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/002-order-queries-lifecycle/spec.md` (Clarified 2026-12-17)

**Scope**: phase 1، T5، [docs/plans/phase-1.md](../../docs/plans/phase-1.md).

**ADRهای این Feature**:
- [ADR-0006](../../docs/adr/0006-cqrs-command-query-handlers.md) (Accepted): Query مستقیم از دیتابیس به DTO، بدون Aggregate
- [ADR-0011 Amendment 3](../../docs/adr/0011-order-lifecycle-state-pattern.md) (Accepted، 2026-12-17): تکرار گذار به وضعیت فعلی
- [ADR-0017 Amendment 2](../../docs/adr/0017-api-error-contract-problem-details.md) (Accepted، 2026-12-17): `not-found` (404) و `precondition-failed` (412)

## Summary

چهار Endpoint داخلی به سرویس Ordering اضافه می‌شود:

| Endpoint | از مسیر | موفق |
|---|---|---|
| `GET /api/orders/{id}` | `IQueryBus` → `GetOrderByIdQuery` | 200 + `ETag` |
| `GET /api/orders?customerId=&page=&pageSize=` | `IQueryBus` → `GetCustomerOrdersQuery` | 200 |
| `POST /api/orders/{id}/cancel` | `ICommandBus` → `CancelOrderCommand` | 200 + `ETag` جدید |
| `POST /api/orders/{id}/confirm` | `ICommandBus` → `ConfirmOrderCommand` | 200 + `ETag` جدید |

- **خواندن:** Query Handlerها در DataAccess، مستقیم با `OrderingDbContext`، با `AsNoTracking` و `Select` به DTO. منبع آن‌ها
  ردیف‌های خواندنی است، نه `DbSet<Order>` ([R2](research.md#r2-منبع-query-ردیف-خواندنی-نه-dbsetorder)).
- **نوشتن:** Handler سفارش را از Repository می‌گیرد، اگر در وضعیت هدف نیست نسخه اعلام‌شده را بررسی می‌کند، رفتار Aggregate را صدا می‌زند و Commit می‌کند.
- **تکرار:** لغو یا تأیید دوباره، موفقیت بی‌اثر است، حتی با `If-Match` قدیمی. `Idempotency-Key` لازم نیست.

جزئیات: [research.md](research.md)، [data-model.md](data-model.md)، [contracts/](contracts/)، [quickstart.md](quickstart.md).

## Technical Context

**Language/Version**: C# 14 / .NET 10

**Primary Dependencies**: ASP.NET Core 10 (Minimal API)، EF Core 10 + Npgsql، Autofac، FluentValidation. **بدون Package جدید.**

**Storage**: PostgreSQL 17، schema `Ordering`. بدون جدول یا ستون جدید. یک Index جدید روی `Orders`.

**Testing**: xUnit. رفتار دیتابیس فقط در Ordering.IntegrationTests (Testcontainers). قاعده SC-001 در Ordering.ArchitectureTests (ArchUnitNET).

**Target Platform**: Linux container / Windows dev

**Project Type**: Web service (Ordering) و کتابخانه Shared Kernel (`src/Framework`)

**Performance Goals**: هدف عددی در این فاز نیست (Spec، Assumptions). فهرست از Index ترکیبی استفاده می‌کند و اقلام بارگذاری نمی‌شوند.

**Constraints**:
- خواندن هیچ اثری ندارد (FR-006).
- تغییر وضعیت و رویداد آن اتمیک‌اند (FR-013).
- از دو تغییر هم‌زمان حداکثر یکی موفق است (FR-015).

**Scale/Scope**: 4 Endpoint، 2 Query، 2 Command، 1 Index، 2 نوع جدید در Framework.Application. حداکثر 100 ردیف در هر صفحه.

## پیش‌شرط (412) در برابر تعارض هم‌زمانی (409)

این دو یکی نیستند و هر دو لازم‌اند:

| | **412** `precondition-failed` | **409** `concurrency-conflict` |
|---|---|---|
| سؤال | آیا سفارش از زمانی که **فراخواننده آن را دید** عوض شده؟ | آیا سفارش از زمانی که **همین درخواست آن را بارگذاری کرد** عوض شده؟ |
| چه کسی می‌سنجد | Handler، قبل از هر تغییر | PostgreSQL، در `UPDATE ... WHERE "Version" = @original` |
| با چه چیزی | `ExpectedVersion` (از `If-Match`) با `order.Version` | Concurrency token در EF |
| کِی فعال است | فقط وقتی فراخواننده `If-Match` بفرستد و سفارش هنوز در وضعیت هدف نباشد | هر بار که چیزی ذخیره می‌شود |
| Exception | `OrderVersionMismatchException` (جدید) | `DbUpdateConcurrencyException` (موجود) |
| بازه پوشش | از خواندن فراخواننده تا بارگذاری در Handler؛ ثانیه یا ساعت | از بارگذاری در Handler تا Commit؛ میلی‌ثانیه |

**چرا 412 جای 409 را نمی‌گیرد:** دو درخواست هم‌زمان می‌توانند هر دو `If-Match: "1"` بفرستند و هر دو از بررسی Handler رد شوند،
چون هیچ‌کدام هنوز Commit نکرده است. فقط Concurrency token دومی را متوقف می‌کند، و پاسخ آن **409** است، حتی با `If-Match`.

**چرا 409 جای 412 را نمی‌گیرد:** اگر سفارش یک ساعت پیش عوض شده باشد، Handler نسخه جدید را بارگذاری می‌کند و EF تعارضی نمی‌بیند.

### ترتیب بررسی در لغو و تأیید

| # | بررسی | پاسخ |
|---|---|---|
| 1 | اندازه بدنه (فقط لغو) | 413 |
| 2 | بدنه خوانا، قالب شناسه و `If-Match`، طول دلیل | 400 |
| 3 | سفارش وجود دارد | 404 |
| 4 | سفارش از قبل در وضعیت هدف است؟ | 200 بی‌اثر؛ `ExpectedVersion` نادیده گرفته می‌شود |
| 5 | `ExpectedVersion` با `order.Version` نمی‌خواند | 412 |
| 6 | انتقال از وضعیت فعلی مجاز نیست | 422، یا 500 برای وضعیت بدون State |
| 7 | Commit | 200، یا 409 اگر نسخه در این فاصله عوض شده باشد |

- **چرا 4 قبل از 5 است:** لغو موفق خودش نسخه را زیاد می‌کند. اگر پاسخ گم شود و فراخواننده **همان** درخواست را با `If-Match: "1"`
  تکرار کند، نتیجه‌ای که می‌خواست حاصل شده است و 200 بی‌اثر می‌گیرد. RFC 9110 بخش 13.1.1 این را مجاز می‌داند. `ETag` پاسخ نسخه فعلی را نشان می‌دهد.
- **نسخه قدیمی و انتقال نامجاز با هم:** 412، چون 5 قبل از 6 است.
- **قالب نادرست `If-Match`:** همیشه 400، حتی اگر سفارش در وضعیت هدف باشد، چون قبل از بارگذاری سفارش بررسی می‌شود.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

مرجع: [constitution.md](../../.specify/memory/constitution.md) v1.0.0.

| # | اصل | قبل از Research | بعد از Design | شرح |
|---|---|---|---|---|
| I | جهت وابستگی | ✅ | ✅ | Query، DTO و Exceptionها در ApplicationService؛ Query Handler و ردیف‌ها در DataAccess؛ هدرها فقط در WebApi. `ExpectedVersion` یک `long?` است، پس Application از HTTP چیزی نمی‌داند. |
| II | DDD و مرز DTO | ✅ | ✅ | قاعده «تکرار بی‌اثر» داخل Stateهای Aggregate است، نه در Handler. DTO وارد Domain نمی‌شود. |
| III | CQRS | ⚠️ | ✅ | `context.Orders.Select(...)` به نوع `Order` وابسته می‌ماند و SC-001 را رد می‌کرد. با ردیف خواندنی حل شد (R2). |
| IV | DB جدا و Outbox | ✅ | ✅ | رویداد در همان `SaveChanges`. حالت بی‌اثر هیچ ردیفی نمی‌نویسد. |
| V | Framework کوچک | ✅ | ⚠️ با توجیه | دو نوع عام: `AutofacQueryBus` و `ValidationQueryHandlerDecorator`. بدون نام BC و بدون Package. → [Complexity Tracking](#complexity-tracking) |
| VI | ADR قبل از پیاده‌سازی | ✅ | ✅ | هر دو Amendment نوشته شده‌اند و مالک آن‌ها را Accepted کرده است (2026-12-17). |
| Q1 | هر رفتار با تست | ✅ | ✅ | نگاشت FR و SC به تست در [quickstart.md](quickstart.md). |
| Q2 | رفتار DB روی Postgres واقعی | ✅ | ✅ | Index، ترتیب، شمارش، Mapping ردیف‌ها و هم‌زمانی در IntegrationTests. |
| Q3 | Architecture tests | ✅ | ✅ | قاعده جدید SC-001 با Self-test. |
| S1 | Endpoint داخلی | ✅ | ✅ | هر چهار Endpoint با `x-internal` و توضیح FR-020. |
| S2 | Secret | ✅ | ✅ | تغییری نیست. |
| G | Git و زبان | ✅ | ✅ | بدون Commit؛ سندها فارسی، شناسه‌ها انگلیسی. |

**نتیجه Gate: Pass.** تخلف توجیه‌نشده‌ای نیست. پیش‌شرط شروع پیاده‌سازی برقرار است: هر دو Amendment در وضعیت Accepted هستند (2026-12-17).

### سازگاری تصمیم «بدون Idempotency-Key» با Spec و ADR-0013

تناقضی پیدا نشد:
- Spec FR-011 همین رفتار را می‌خواهد و صریح می‌گوید کلید لازم نیست.
- عنوان و دامنه ADR-0013 «Commandهای **ایجادکننده**» است. برای Commandهای تغییر وضعیت فقط می‌گوید آن مکانیزم کافی نیست و برای
  پوشش آن‌ها باید گسترش یابد. این Feature مکانیزم ADR-0013 را استفاده نمی‌کند، پس گسترشی لازم نیست: وضعیت فعلی سفارش تکرار را
  نشان می‌دهد. Amendment 3 این را ثبت می‌کند.

## Project Structure

### Documentation (this feature)

```text
specs/002-order-queries-lifecycle/
├── spec.md
├── plan.md                         # این فایل
├── research.md                     # تصمیم‌های R1 تا R12
├── data-model.md
├── quickstart.md
├── contracts/orders.openapi.yaml   # چهار Endpoint
├── checklists/requirements.md
└── tasks.md                        # /speckit-tasks

specs/001-place-order-api/contracts/problem-types.md   # + دو دسته (تنها مرجع URNها)
docs/adr/0011-...md                                    # + Amendment 3 (Accepted، 2026-12-17)
docs/adr/0017-...md                                    # + Amendment 2 (Accepted، 2026-12-17)
docs/adr/README.md                                     # ستون وضعیت
```

### Source Code (repository root)

```text
src/Framework/Framework.Application/
├── Autofac/AutofacQueryBus.cs                     # جدید؛ هم‌الگو با AutofacCommandBus
├── Autofac/CqrsModule.cs                          # ثبت IQueryBus و Decorator
└── Validation/ValidationQueryHandlerDecorator.cs  # جدید

src/Services/Ordering/
├── ApplicationCore/Ordering.Domain/Models/Orders/States/
│   ├── ConfirmedOrderState.cs                     # Confirm بی‌اثر
│   └── CancelledOrderState.cs                     # Cancel بی‌اثر
├── ApplicationCore/Ordering.ApplicationService/
│   ├── DTOs/Orders/                               # DTOهای خواندن و OrderLifecycleResultDTO
│   ├── Exceptions/                                # OrderNotFoundException، OrderVersionMismatchException
│   ├── Features/Orders/Commands/                  # Cancel و Confirm: Command، Handler، Validator
│   └── Features/Orders/Queries/                   # دو Query و Validator (بدون Handler)
├── Infrastructure/Ordering.DataAccess/
│   ├── Configuration/OrderConfiguration.cs        # Index ترکیبی
│   ├── IoC/OrderingPersistenceModule.cs           # Scan کردن Query Handlerها
│   ├── Queries/                                   # جدید: دو Handler، OrderReadRow، OrderItemReadRow
│   │   └── Configuration/                         # نگاشت ردیف‌های خواندنی، جدا از مدل نوشتن
│   └── Migrations/                                # بعداً با /add-migration AddOrdersCustomerListIndex (فقط Index، CONCURRENTLY)
└── EndPoints/Ordering.WebApi/
    ├── Endpoints/Orders/                          # چهار Endpoint، Request و Responseها
    ├── ErrorHandling/                             # دو URN، دو IExceptionHandler، If-Match در HeaderFields
    ├── Http/                                      # خواندن If-Match، نوشتن ETag، تبدیل شناسه و عدد
    ├── OpenApi/                                   # قالب پارامترها و هدرها
    └── Ordering.WebApi.http                       # مسیر ثبت ← خواندن ← تأیید ← لغو (SC-006)

tests/                                             # نگاشت در quickstart.md
```

**Structure Decision**: ساختار موجود حفظ می‌شود. تنها پوشه‌های جدید `DataAccess/Queries`، `ApplicationService/Features/Orders/Queries`
و `ApplicationService/Exceptions` هستند.

## ریسک‌ها

| ریسک | اثر | کاهش |
|---|---|---|
| ردیف‌های خواندنی نام و نوع ستون‌ها را دوباره تعریف می‌کنند | تغییر ستون در مدل نوشتن، خواندن را می‌شکند | تست ناهماهنگی دو لایه ([شرایط ردیف‌های خواندنی](#شرایط-ردیفهای-خواندنی)) |
| `CREATE INDEX CONCURRENTLY` بیرون از تراکنش اجرا می‌شود | اگر نیمه‌کاره شکست بخورد، یک Index نامعتبر (`INVALID`) می‌ماند و اجرای دوباره Migration به نام تکراری می‌خورد | Migration جدا که فقط همین Index را دارد. راه بازیابی: حذف Index نامعتبر و اجرای دوباره. اجرای واقعی با `MigrateAsync` در تست‌های Integration دیده می‌شود |
| Offset برای صفحه‌های دور کند است و ثبت سفارش بین دو درخواست صفحه‌ها را جابه‌جا می‌کند | تکرار یا جاافتادگی یک ردیف | محدودیت پذیرفته‌شده در Spec. Keyset وقتی حجم واقعاً زیاد شد. |
| `count` و صفحه دو Query جدا هستند | `totalCount` ممکن است یک لحظه با صفحه نخواند | پذیرفته‌شده؛ تراکنش Snapshot برای این کار لازم نیست. |
| تست فقط وجود و اعتبار Index را می‌سنجد، نه استفاده از آن را | اگر PostgreSQL از Index استفاده نکند، تست‌ها نشان نمی‌دهند | استفاده از Index با داده واقعی در T6 (Observability) سنجیده می‌شود. `EXPLAIN` با داده کم تست مفیدی نیست، چون Planner برای جدول کوچک معمولاً Sequential scan را انتخاب می‌کند. |
| لغو و تأیید بدون احراز هویت | هر فراخواننده داخلی هر سفارشی را تغییر می‌دهد | ریسک پذیرفته‌شده تا فاز 5؛ `x-internal` و توضیح صریح (FR-020). |

## سؤال‌های باز

1. **`sku`** در فهرست فیلدهای FR-001 نیست، پس در پاسخ جزئیات نیامده است، با این‌که ذخیره می‌شود. مانع `/speckit-tasks` نیست.

### بسته‌شده (مالک، 2026-12-17)

- **تکرار با `If-Match` قدیمی:** اگر سفارش در وضعیت هدف است، 2xx بی‌اثر و بدون رویداد. ثبت در ADR-0011 Amendment 3 بند 7 و [R5](research.md#r5-پیششرط-در-handler-و-exception-آن).
- **`If-Match: *`، فهرست چند برچسب و برچسب ضعیف:** 400، عمداً سخت‌تر از RFC 9110. ثبت در ADR-0017 Amendment 2 بند 5.

## Complexity Tracking

| مورد | چرا لازم است | گزینه ساده‌تر و دلیل رد |
|---|---|---|
| ردیف‌های خواندنی `OrderReadRow` و `OrderItemReadRow` در DataAccess | تنها راهی که هم `Select` مستقیم روی DbContext را نگه می‌دارد و هم وابستگی Handler به `Order` را واقعاً حذف می‌کند (SC-001) | `context.Orders.Select(...)`: Aggregate ساخته نمی‌شود، ولی نوع `Order` در امضای `DbSet` و عبارت Lambda هست و آزمون معماری را رد می‌کند. تضعیف آزمون، Constitution را نقض می‌کرد. |
| `ValidationQueryHandlerDecorator` در Framework | FR-018 برای Query هم خطای 400 به ازای هر فیلد می‌خواهد و Constitution III می‌گوید Cross-cutting فقط با Decorator | اعتبارسنجی در Endpoint یا Handler: Queryهای بعدی آن را فراموش می‌کنند و قاعده در دو جا پخش می‌شود. |

### شرایط ردیف‌های خواندنی

ردیف‌های خواندنی با این شرایط پذیرفته شده‌اند (مالک، 2026-12-17):

1. **پوشه جدا برای Configurationها:** `DataAccess/Queries/Configuration/`، جدا از `DataAccess/Configuration/` که مال مدل نوشتن است.
   `ApplyConfigurationsFromAssembly` هر دو را پیدا می‌کند.
2. **تست ناهماهنگی دو لایه:**
   - **Metadata** (Ordering.DataAccess.Tests، بدون دیتابیس): با `IDesignTimeModel`، هر ستون ردیف با ستون هم‌نام در جدول مدل نوشتن مقایسه می‌شود:
     وجود، نوع ستون و Nullability. ستون‌های **Owned Type** هم سنجیده می‌شوند: `Shipping_*`، `Billing_*`، `TotalAmount`، `Currency` و `UnitPrice_*`.
     پس Configuration ردیف باید نوع و طول ستون را صریح بنویسد؛ در آزمایش، بدون آن `Status` در ردیف `text` و در جدول `varchar(32)` بود.
   - **Integration** (PostgreSQL واقعی): سفارشی با مقدار متفاوت در هر فیلد از مسیر نوشتن ذخیره و از مسیر خواندن خوانده می‌شود. جابه‌جایی دو ستون هم‌نوع،
     مثل دو آدرس، فقط اینجا پیدا می‌شود.
3. **Index در Migration جدا:** `AddOrdersCustomerListIndex` فقط این Index را دارد، با `CREATE INDEX CONCURRENTLY` و `suppressTransaction: true`.
   در مدل با `IsCreatedConcurrently()` اعلام می‌شود. در آزمایش، Npgsql 10 همین دستور را با تراکنش غیرفعال ساخت؛ اجرای واقعی آن هنوز آزموده نشده است.
