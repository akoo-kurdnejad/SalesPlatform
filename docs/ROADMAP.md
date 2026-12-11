# SalesPlatform — Roadmap

> نقشه راه مرحله‌به‌مرحله. وضعیت جاری و جزئیات فاز فعال در [CHECKPOINT.md](CHECKPOINT.md)؛ دلیل تصمیم‌ها در [adr/](adr/README.md).
> هر فاز یک **Definition of Done** دارد؛ فاز بعدی فقط وقتی شروع می‌شود که DoD فاز قبل برقرار باشد.
> هر تصمیم معماری جدید = یک ADR قبل از پیاده‌سازی.

- **تاریخ تدوین:** 2026-12-03
- **فرض پایه:** پروژه یادگیری بلندمدت (ADR-0002). اگر هدف به محصول تجاری تغییر کند، این Roadmap بازنویسی می‌شود.

---

## فاز 0 — Housekeeping (۱ تا ۲ روز) — ✅ انجام شد

| # | کار | چرا | وضعیت |
|---|---|---|---|
| 0.1 | Commit کارهای Commit‌نشده (۴۵ فایل: تست‌ها، ADRها، CLAUDE.md، Directory.*.props، Migration جدید) در چند Commit منطقی | الان فقط ۳ Commit در تاریخچه است؛ بخش بزرگی از کار فقط روی دیسک است | ✅ 2026-12-03 — ۴ Commit: build، fix، test، docs |
| 0.2 | Rotate کردن پسورد قدیمی Postgres که در تاریخچه git است + به‌روزرسانی user-secrets | Secret لو رفته را باید بی‌اعتبار کرد؛ پاک‌کردن تاریخچه کافی نیست | ✅ 2026-12-03 — همراه ارتقای Postgres محلی به 17؛ پسورد Postgres و pgAdmin عوض شد و از فایل Compose به `.env` منتقل شد |
| 0.3 | به‌روزرسانی CHECKPOINT.md (آخرین به‌روزرسانی 2026-11-20 است) و لینک به این Roadmap | منبع حقیقت باید جاری باشد | ✅ 2026-12-03 |
| 0.4 | سبز بودن CI روی GitHub | پایه همه فازهای بعد | ✅ [Run 47115439129](https://github.com/akoo-kurdnejad/SalesPlatform/actions/runs/47115439129) |
| 0.5 | تکمیل `CHECKPOINT.md` — فایل وسط بلوک کد «جریان داده و DTOها» قطع شده است | سند ناقص، Session بعدی را گمراه می‌کند | ✅ 2026-12-03 |

**DoD:** `git status` تمیز ✅، CI سبز ✅، Secret قدیمی بی‌اعتبار ✅.

---

## فاز 1 — تکمیل Vertical Slice سرویس Ordering (۱ تا ۲ هفته)

هدف: یک سفارش از HTTP تا دیتابیس و Outbox، با رفتار خطای درست.

| # | کار | نکته طراحی |
|---|---|---|
| 1.1 | ثبت `ICommandBus`/`IQueryBus` در Autofac + Minimal API با `POST /api/orders` | Endpoint فقط Request → Command؛ Response = `201 Created` + Location. ✅ `ICommandBus` با `CqrsModule` فریم‌ورک ثبت شده (ادغام Framework، [ADR-0012](adr/0012-framework-monorepo-project-reference.md)). ✅ Endpoint با Minimal API (Spec 001، [ADR-0017](adr/0017-api-error-contract-problem-details.md)). `IQueryBus` باقی است (T5) |
| 1.2 | Exception → ProblemDetails (`IExceptionHandler`): Validation → 400، Domain/BusinessRule → 422، NotFound → 404، Concurrency → 409 | ✅ با URNهای ثابت و `traceId` ([ADR-0017](adr/0017-api-error-contract-problem-details.md))، به‌علاوه 413 و 500 بدون جزئیات داخلی. NotFound → 404 با اولین Query در T5 |
| 1.3 | **Idempotency** برای PlaceOrder (هدر `Idempotency-Key` + جدول/Unique index) | Retry کلاینت یا Gateway نباید دو سفارش بسازد. ✅ Decorator در Application و ذخیره اتمیک با سفارش ([ADR-0013](adr/0013-idempotent-commands.md))؛ تست 10 درخواست هم‌زمان |
| 1.4 | Optimistic concurrency روی `Version` aggregate (بررسی Mapping فعلی) | لازم برای وقتی Saga و API هم‌زمان روی یک سفارش کار می‌کنند |
| 1.5 | سمت Query: `GET /api/orders/{id}` و `GET /api/orders?customerId=` با Pagination | Read side با EF `AsNoTracking` + Projection مستقیم به DTO (نه Repository). Dapper/Mongo فعلاً Overengineering است |
| 1.6 | Commandهای Cancel / Confirm (برای تست State pattern از بیرون) | |
| 1.7 | Observability پایه: Serilog structured logging + OpenTelemetry (traces/metrics) + Correlation Id | ارزان‌ترین زمان اضافه‌کردنش الان است، قبل از سرویس دوم |
| 1.8 | تست‌های WebApi واقعی (WebApplicationFactory + Testcontainers Postgres) | جایگزین وابستگی به متغیر `ORDERING_TEST_CONNECTION` |
| 1.9 | اصلاح بازسازی State: حذف `RestoreState` عمومی و Annotation بی‌اثر `OrderStateRestoration`؛ مشتق‌کردن `_state` از `Status` (Lazy) | الان فقط `GetByIdAsync` State را بازسازی می‌کند؛ هر مسیر بارگذاری دیگر Order با State غلط می‌دهد |
| 1.10 | Architecture tests (ArchUnitNET یا NetArchTest) برای جهت وابستگی لایه‌ها و قانون «DTO وارد Domain نمی‌شود» | ADRهای 0003 و 0007 را از سند به قانون اجراشدنی در CI تبدیل می‌کند |

**ریسک مهم (Security/Business):** الان `UnitPriceAmount` و `ProductName` از Request می‌آیند. در سیستم واقعی قیمت هرگز از کلاینت پذیرفته نمی‌شود.
تا ساخت Basket/Pricing، این Endpoint را «داخلی» در نظر بگیرید؛ در فاز 4 ورودی Ordering به رویداد/درخواست Checkout از Basket تبدیل می‌شود که قیمت را از Pricing گرفته است.

**DoD:** با `.http` یا Scalar یک سفارش ثبت، خوانده و لغو می‌شود؛ خطاها ProblemDetails درست دارند؛ ارسال دوباره با همان Idempotency-Key سفارش دوم نمی‌سازد؛ ردیف Outbox ثبت می‌شود.

---

## فاز 2 — Messaging (۲ هفته)

| # | کار |
|---|---|
| 2.1 | **ADR-0015: Message broker و کتابخانه** (گزینه‌ها پایین) |
| 2.2 | **ADR-0016: Integration Event در برابر Domain Event** — پروژه `Ordering.Contracts` با Integration eventهای نسخه‌دار؛ Domain eventها مستقیم منتشر نمی‌شوند |
| 2.3 | RabbitMQ در docker-compose |
| 2.4 | Outbox Publisher (`BackgroundService`): Batch + `FOR UPDATE SKIP LOCKED` + Retry با Backoff + `RetryCount/Error` + سیاست پاک‌سازی |
| 2.5 | Inbox در اولین Consumer (حذف تکرار روی `MessageId` در همان تراکنش پردازش) |
| 2.6 | Dead-letter queue و Poison message handling |

**گزینه‌های Broker library (پیش‌نویس ADR-0015):**

| گزینه | مزایا | معایب |
|---|---|---|
| RabbitMQ.Client خام پشت `Framework.Messaging.Abstractions` | بیشترین یادگیری؛ بدون وابستگی تجاری؛ با Outbox/Inbox اختصاصی (ADR-0009) هم‌خوان | Topology، Retry، Serialization را خودتان می‌سازید |
| MassTransit v8 | بالغ، Saga و Retry آماده | v8 فقط تا پایان 2026 Patch امنیتی می‌گیرد؛ v9 لایسنس تجاری دارد → شروع پروژه جدید روی v8 در دسامبر 2026 بدهی فنی است |
| Wolverine | OSS، Outbox داخلی | تداخل با Outbox اختصاصی و CommandBus خودتان؛ دو چارچوب موازی |

**پیشنهاد:** RabbitMQ.Client خام داخل Framework.Messaging (Publisher/Consumer پایه + Inbox) — با هدف یادگیری و ADR-0009 سازگارتر است و قفل لایسنس ندارد.

**DoD:** ثبت سفارش → رویداد `OrderPlaced` در RabbitMQ؛ قطع Broker در حین کار باعث گم‌شدن رویداد نمی‌شود (تست شده).

---

## فاز 3 — سرویس‌های Catalog و Inventory (۳ تا ۴ هفته)

- **Catalog:** ساده و CRUD-محور (عمداً DDD سبک) — محصول، Variant، SKU. انتشار `ProductCreated/Updated`.
- **Inventory:** Aggregate `StockItem`، رزرو/آزادسازی موجودی با Concurrency درست؛ Consumer روی `OrderPlaced`.
- استخراج قالب سرویس (Template یا `dotnet new` template) از Ordering تا سرویس‌های بعدی سریع ساخته شوند.
- **ADR:** ارتباط همزمان (REST یا gRPC) — پیشنهاد: gRPC برای سرویس‌به‌سرویس داخلی، REST برای بیرون.
- **ADR:** Local orchestration — docker-compose یا .NET Aspire AppHost (با ۳+ سرویس، Aspire برای Dev ارزش دارد).

---

## فاز 4 — Payment و Saga سفارش (۳ هفته)

- **ADR: Saga — Orchestration یا Choreography.** پیشنهاد: Orchestration داخل Ordering (Process Manager)؛ Enum فعلی (`StockReserved`, `AwaitingPayment`, ...) عملاً همین را فرض کرده است.
- Stateهای جدید برای `StockReserved/AwaitingPayment/PaymentSuccess/PaymentFailed/StockFailed` (الان `RestoreState` برایشان Exception می‌دهد).
- Payment با Gateway جعلی (Fake PSP) + Webhook ساختگی.
- Compensation: شکست پرداخت → آزادسازی موجودی → Reject سفارش. Timeout برای پرداخت.

**DoD:** سناریوهای Happy path، کمبود موجودی، شکست پرداخت و Timeout در تست End-to-End پاس می‌شوند.

---

## فاز 5 — Basket، Pricing، Gateway، Identity (۴ هفته)

- **Basket** روی Redis؛ Checkout → قیمت از Pricing (gRPC) → درخواست ثبت سفارش.
- **Pricing**: قیمت‌گذاری و تخفیف (یا ادغام در Catalog — بازبینی طبق ADR-0002).
- **API Gateway**: Ocelot (هدف یادگیری) یا YARP (پروژه Microsoft و فعال‌تر) — ADR.
- **Identity**: Keycloak به‌صورت Container (ساختن Identity Server اختصاصی Overengineering است) + JWT در Gateway و سرویس‌ها؛ Authorization بر اساس مالکیت (مشتری فقط سفارش خودش را می‌بیند — جلوگیری از IDOR).

---

## فاز 6 — Resilience و Observability کامل (۲ هفته)

- `Microsoft.Extensions.Http.Resilience` (Retry، Circuit breaker، Timeout) برای HTTP/gRPC.
- Distributed tracing سرتاسری (Gateway → سرویس‌ها → RabbitMQ) با OpenTelemetry؛ Dashboard: Aspire Dashboard یا Jaeger + Prometheus/Grafana.
- Health check واقعی (Readiness/Liveness)، Chaos test ساده (قطع Broker/DB).

---

## فاز 7 — بقیه Bounded Contextها و Deploy

Notification، Fulfillment، Customer؛ Read model با MongoDB فقط جایی که Query واقعاً پیچیده است؛ Kubernetes اختیاری.

---

## روال کار هر مرحله
1. خواندن کد و CHECKPOINT → 2. طراحی کوتاه (+ADR اگر تصمیم معماری است) → 3. پیاده‌سازی با تست → 4. `dotnet build` / `dotnet test` → 5. Commit → 6. به‌روزرسانی CHECKPOINT و تیک‌زدن این فایل.

---

## Track موازی — نمایش حرفه‌ای (Portfolio)

هدف دوم پروژه ارتقای رزومه است. ارزش رزومه از **عمق و کامل‌بودن** می‌آید، نه تعداد تکنولوژی. هر فاز این خروجی‌های نمایشی را هم دارد:

| بعد از فاز | خروجی |
|---|---|
| 1 | README ویترینی: دیاگرام C4 (Context/Container با Mermaid)، Badgeهای CI و Coverage، «چطور در ۵ دقیقه اجرا کنم» |
| 2 | Sequence diagram جریان Outbox → RabbitMQ؛ تست «قطع Broker، بدون گم‌شدن رویداد» به‌عنوان Demo |
| 4 | Demo script سناریوهای Saga (موفق، کمبود موجودی، شکست پرداخت، Timeout) + تصویر Trace سرتاسری |
| 6 | Load test با k6 و عدد واقعی (Throughput، p95) در README |
| هر فاز | یک یادداشت فنی کوتاه (LinkedIn/وبلاگ) درباره یک تصمیم ADR و Trade-off آن |

پیش‌نیاز عمومی‌کردن Repo: Rotate پسورد لو رفته (0.2) — تاریخچه git عمومی می‌شود.

---

## روش کار ترکیبی
- **چت Project «SalesPlatform» در Claude:** برنامه‌ریزی، طراحی، پیش‌نویس ADR، Review کد و پیشرفت.
- **Claude Code داخل Repo:** پیاده‌سازی، Build، تست، Migration، Commit.
- **Git workflow:** هر Task در یک Branch جدید از `master` (`feature/phase<N>-t<M>-<slug>`). Claude Code تغییرات را **Commit نمی‌کند**؛ مالک پروژه Code review، Commit و Merge را انجام می‌دهد.
- **منبع حقیقت مشترک:** همین فایل + `CHECKPOINT.md` + git log. هر Task در Claude Code با به‌روزرسانی CHECKPOINT و Commit تمام می‌شود تا چت برنامه‌ریزی از همان نقطه ادامه دهد.

