# SalesPlatform — Roadmap

> نقشه راه مرحله‌به‌مرحله. قدم بعدی و محدودیت‌های شناخته‌شده در [CHECKPOINT.md](CHECKPOINT.md)؛ دلیل تصمیم‌ها در [adr/](adr/README.md).
> هر فاز یک **Definition of Done** دارد؛ فاز بعدی فقط وقتی شروع می‌شود که DoD فاز قبل برقرار باشد.
> هر تصمیم معماری جدید = یک ADR قبل از پیاده‌سازی.

- **تاریخ تدوین:** 2026-12-03
- **آخرین بازبینی:** 2026-12-24 — پیش‌نیازهای قرارداد رویداد (2.0)، Inventory حداقلی در فاز 2، فاز 4.5 (Kafka) و مسیر یادگیری. شماره فازهای قبلی عوض نشد، چون ADRها و Specها به آن‌ها ارجاع می‌دهند.
- **فرض پایه:** پروژه یادگیری بلندمدت (ADR-0002). اگر هدف به محصول تجاری تغییر کند، این Roadmap بازنویسی می‌شود.

## هدف پروژه
پروژه تمرینی بلندمدت برای یادگیری و پیاده‌سازی؛ هدف دوم، نمونه‌کار حرفه‌ای (Track Portfolio، پایین همین سند). Bounded Contextها در [ADR-0002](adr/0002-microservices-by-bounded-context.md).

- **طراحی:** DDD (Bounded Context، Aggregate Root، Entity، Value Object)، Clean Architecture، CQRS، Microservices
- **ارتباط و سازگاری داده:** REST، gRPC، RabbitMQ، Outbox / Inbox، Saga، Eventual Consistency
- **داده و زیرساخت:** PostgreSQL، MongoDB، Redis، Ocelot، Docker / Docker Compose
- **عملیات:** Observability، Resilience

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
| 1.1 | ثبت `ICommandBus`/`IQueryBus` در Autofac + Minimal API با `POST /api/orders` | Endpoint فقط Request → Command؛ Response = `201 Created` + Location. ✅ `ICommandBus` با `CqrsModule` فریم‌ورک ثبت شده (ادغام Framework، [ADR-0012](adr/0012-framework-monorepo-project-reference.md)). ✅ Endpoint با Minimal API (Spec 001، [ADR-0017](adr/0017-api-error-contract-problem-details.md)). ✅ `IQueryBus` (`AutofacQueryBus`) در T5 (Spec 002) |
| 1.2 | Exception → ProblemDetails (`IExceptionHandler`): Validation → 400، Domain/BusinessRule → 422، NotFound → 404، Concurrency → 409 | ✅ با URNهای ثابت و `traceId` ([ADR-0017](adr/0017-api-error-contract-problem-details.md))، به‌علاوه 413 و 500 بدون جزئیات داخلی. ✅ NotFound → 404 و `If-Match` ناهماهنگ → 412 در T5 (ADR-0017 Amendment 2) |
| 1.3 | **Idempotency** برای PlaceOrder (هدر `Idempotency-Key` + جدول/Unique index) | Retry کلاینت یا Gateway نباید دو سفارش بسازد. ✅ Decorator در Application و ذخیره اتمیک با سفارش ([ADR-0013](adr/0013-idempotent-commands.md))؛ تست 10 درخواست هم‌زمان |
| 1.4 | Optimistic concurrency روی `Version` aggregate (بررسی Mapping فعلی) | لازم برای وقتی Saga و API هم‌زمان روی یک سفارش کار می‌کنند |
| 1.5 | سمت Query: `GET /api/orders/{id}` و `GET /api/orders?customerId=` با Pagination | Read side با EF `AsNoTracking` + Projection مستقیم به DTO (نه Repository). Dapper/Mongo فعلاً Overengineering است. ✅ Spec 002: Query handler در DataAccess روی ردیف‌های خواندنی، `ETag` از `Version`، Offset pagination با Index `IX_Orders_CustomerId_CreatedAt_Id`. `customerId` تا فاز 5 ناامن است (داخلی) |
| 1.6 | Commandهای Cancel / Confirm (برای تست State pattern از بیرون) | ✅ Spec 002: تکرار هر دو بی‌اثر است (ADR-0011 Amendment 3)، `If-Match` اختیاری (412)، تغییر هم‌زمان 409 |
| 1.7 | Observability پایه: Serilog structured logging + OpenTelemetry (traces/metrics) + Correlation Id | ارزان‌ترین زمان اضافه‌کردنش الان است، قبل از سرویس دوم. ✅ T6 ([ADR-0014](adr/0014-observability-opentelemetry-serilog.md)): OpenTelemetry (ASP.NET Core، HttpClient، Npgsql) و Serilog روی یک مقصد OTLP؛ Correlation همان W3C Trace ID است (`traceparent`، `trace_id` در Loki)، بدون هدر جدا. DoD با `grafana/otel-lgtm` بررسی شد (2026-12-31، [plan فاز 1](plans/phase-1.md)) |
| 1.8 | تست‌های WebApi واقعی (WebApplicationFactory + Testcontainers Postgres) | جایگزین وابستگی به متغیر `ORDERING_TEST_CONNECTION` |
| 1.9 | اصلاح بازسازی State: حذف `RestoreState` عمومی و Annotation بی‌اثر `OrderStateRestoration`؛ مشتق‌کردن `_state` از `Status` (Lazy) | الان فقط `GetByIdAsync` State را بازسازی می‌کند؛ هر مسیر بارگذاری دیگر Order با State غلط می‌دهد |
| 1.10 | Architecture tests (ArchUnitNET یا NetArchTest) برای جهت وابستگی لایه‌ها و قانون «DTO وارد Domain نمی‌شود» | ADRهای 0003 و 0007 را از سند به قانون اجراشدنی در CI تبدیل می‌کند |
| 1.11 | `traceId` در ProblemDetails: `Activity.Id` کل traceparent است (`00-<trace>-<span>-<flags>`)؛ برای جستجوی مستقیم در Tempo/Loki خود Trace ID لازم است (همراه T6) | قرارداد ADR-0017 است؛ تغییر آن Amendment می‌خواهد. ✅ ADR-0017 Amendment 3: `traceId` خود Trace ID (32 نویسه Hex) است، در T6 |

**ریسک مهم (Security/Business):** الان `UnitPriceAmount` و `ProductName` از Request می‌آیند. در سیستم واقعی قیمت هرگز از کلاینت پذیرفته نمی‌شود.
تا ساخت Basket/Pricing، این Endpoint را «داخلی» در نظر بگیرید؛ در فاز 4 ورودی Ordering به رویداد/درخواست Checkout از Basket تبدیل می‌شود که قیمت را از Pricing گرفته است.

**DoD:** با `.http` یا Scalar یک سفارش ثبت، خوانده و لغو می‌شود؛ خطاها ProblemDetails درست دارند؛ ارسال دوباره با همان Idempotency-Key سفارش دوم نمی‌سازد؛ ردیف Outbox ثبت می‌شود.

---

## فاز 2 — Messaging (۲ هفته)

**2.0 — پیش‌نیازهای قرارداد رویداد (قبل از Publisher؛ تصمیم‌ها در ADR-0016):**

| # | مشکل فعلی | چرا مهم است |
|---|---|---|
| 2.0.1 | `OrderPlacedDomainEvent` اقلام سفارش را ندارد | Inventory نمی‌داند چه چیزی را رزرو کند |
| 2.0.2 | Domain event مستقیم سریالایز می‌شود و `EventType` همان `FullName` کلاس است | تغییر نام یا Namespace قرارداد بین سرویس‌ها را می‌شکند |
| 2.0.3 | Outbox شناسه و نسخه Aggregate را ندارد و `CorrelationId` هیچ‌وقت پر نمی‌شود | لازم برای ترتیب، Partition key (فاز 4.5) و Trace سرتاسری |
| 2.0.4 | `OutboxDomainEventInterceptor` قبل از `AggregateVersionInterceptor` ثبت شده | اگر نسخه به پیام اضافه شود، مقدار قبل از افزایش ثبت می‌شود |
| 2.0.5 | `DomainEvent` زمان را از `DateTimeOffset.UtcNow` می‌گیرد | خلاف قاعده `TimeProvider`؛ زمان رویداد با `CreatedAt` سفارش یکی نیست |

| # | کار |
|---|---|
| 2.1 | **ADR-0015: Message broker و کتابخانه** (گزینه‌ها پایین) |
| 2.2 | **ADR-0016: Integration Event در برابر Domain Event** — پروژه `Ordering.Contracts` با Integration eventهای نسخه‌دار؛ Domain eventها مستقیم منتشر نمی‌شوند |
| 2.3 | RabbitMQ در docker-compose |
| 2.4 | Outbox Publisher (`BackgroundService`): Batch + `FOR UPDATE SKIP LOCKED` + Retry با Backoff + `RetryCount/Error` + سیاست پاک‌سازی |
| 2.5 | Inbox در اولین Consumer (حذف تکرار روی `MessageId` در همان تراکنش پردازش) |
| 2.6 | Dead-letter queue و Poison message handling |
| 2.7 | **Inventory حداقلی** (Walking skeleton): فقط مصرف `OrderPlaced` و ثبت رزرو، به‌عنوان اولین Consumer واقعی برای 2.5 و 2.6. مدل کامل در فاز 3 |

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
- **Inventory (تکمیل نسخه حداقلی فاز 2):** Aggregate `StockItem`، رزرو/آزادسازی موجودی با Concurrency درست؛ Consumer روی `OrderPlaced`.
- استخراج قالب سرویس (Template یا `dotnet new` template) از Ordering تا سرویس‌های بعدی سریع ساخته شوند.
- **ADR:** ارتباط همزمان (REST یا gRPC) — پیشنهاد: gRPC برای سرویس‌به‌سرویس داخلی، REST برای بیرون.
- **ADR:** Local orchestration — docker-compose یا .NET Aspire AppHost (با ۳+ سرویس، Aspire برای Dev ارزش دارد).

---

## فاز 4 — Payment و Saga سفارش (۳ هفته)

- **ADR: Saga — Orchestration یا Choreography.** پیشنهاد: Orchestration داخل Ordering (Process Manager)؛ Enum فعلی (`StockReserved`, `AwaitingPayment`, ...) عملاً همین را فرض کرده است.
- **در همان ADR:** وضعیت Saga جدا از `Order.Status` یا داخل آن؟ پیشنهاد: موجودیت جدا (Process Manager با جدول خودش)، تا `Order` به جزئیات پرداخت و انبار وابسته نشود. در این صورت بند بعدی بازنویسی می‌شود.
- Stateهای جدید برای `StockReserved/AwaitingPayment/PaymentSuccess/PaymentFailed/StockFailed` (الان `RestoreState` برایشان Exception می‌دهد).
- Payment با Gateway جعلی (Fake PSP) + Webhook ساختگی.
- Compensation: شکست پرداخت → آزادسازی موجودی → Reject سفارش. Timeout برای پرداخت.

**DoD:** سناریوهای Happy path، کمبود موجودی، شکست پرداخت و Timeout در تست End-to-End پاس می‌شوند.

---

## فاز 4.5 — Event streaming با Kafka

> برای محصولی در این اندازه، دو Broker **Overengineering** است؛ اینجا فقط هدف یادگیری آن را توجیه می‌کند. RabbitMQ برای گردش کار سفارش می‌ماند؛ Kafka برای تاریخچه رویدادها و Replay.

- **ADR (پیش از شروع):** نقش Kafka کنار RabbitMQ؛ و Outbox polling یا CDC با Debezium.
- Topic رویدادهای سفارش با Partition key = `OrderId`؛ Consumer group، Offset، Retention و Compaction.
- Read model و گزارش فروش که از صفر با Replay بازسازی می‌شود.
- تکامل Schema (سازگاری رو به عقب) با Schema registry یا قرارداد نسخه‌دار.

**DoD:** Read model حذف و با Replay کامل بازسازی می‌شود و نتیجه یکی است؛ ترتیب رویدادهای هر سفارش با چند Consumer حفظ می‌شود (تست شده).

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
1. خواندن CHECKPOINT و کد مربوط → 2. طراحی کوتاه (+ADR اگر تصمیم معماری است) → 3. پیاده‌سازی با تست → 4. `dotnet build` / `dotnet test` → 5. جایگزین‌کردن متن CHECKPOINT ([قواعد](#روش-کار-ترکیبی)) و تیک‌زدن این فایل → 6. Commit.

---

## مسیر یادگیری

| فاز | مفاهیم | ابزار |
|---|---|---|
| 1 | CQRS، ETag، هم‌زمانی، Tracing | Postgres (MVCC، `EXPLAIN`)، OpenTelemetry، Grafana |
| 2 | At-least-once، Inbox، DLQ، نسخه‌بندی قرارداد | RabbitMQ، `SKIP LOCKED`، Partial index |
| 3 | مرز Context، رزرو موجودی، Contract test | gRPC، Aspire |
| 4 | Orchestration، Compensation، Timeout | RabbitMQ |
| 4.5 | Partition، Consumer group، Replay، CDC | Kafka، Debezium |
| 5 | OIDC، جلوگیری از IDOR، Cache | Redis، YARP یا Ocelot، Keycloak |
| 6 و 7 | SLO، Circuit breaker، Backpressure، Load test | k6، Kubernetes (اختیاری) |

**تقسیم کار (تصمیم مالک، 2026-12-24):**
- **مالک خودش می‌نویسد:** بخش‌های اصلی هر فاز، مثل Outbox publisher، Inbox، Saga و Consumer کافکا؛ و سناریوهای شکستی که باید تست شوند. ابزار فقط راهنمایی و Review می‌کند.
- **ابزار می‌نویسد:** کد همه تست‌ها و کار تکراری، مثل DTO، پیکربندی، Migration و Endpoint؛ مالک Review می‌کند.

**روال هر جلسه:** مفهوم و Trade-off روی کد خود پروژه → تصمیم و ADR → پیاده‌سازی → خراب‌کردن عمدی (مثلاً قطع Broker وسط انتشار) → Review و چند سؤال در سطح مصاحبه معماری.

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
- **Claude Code داخل Repo:** پیاده‌سازی طبق [تقسیم کار](#مسیر-یادگیری)، Build، تست، Migration.
- **Git workflow:** هر Task در یک Branch جدید از `master` (`feature/phase<N>-t<M>-<slug>`). Claude Code تغییرات را **Commit نمی‌کند**؛ مالک پروژه Code review، Commit و Merge را انجام می‌دهد.
- **منبع حقیقت مشترک:** همین فایل (هدف و فازها) + `CHECKPOINT.md` (قدم بعدی) + `git status` و `git log` (وضعیت کار). هر Task با به‌روزرسانی CHECKPOINT تمام می‌شود تا چت برنامه‌ریزی از همان نقطه ادامه دهد.
- **قواعد نگهداری `CHECKPOINT.md`** (حداکثر 40 خط؛ فقط چیزی که از git معلوم نیست):
  - متن با هر Task **جایگزین** می‌شود، نه اضافه. Task تمام‌شده از فایل حذف می‌شود.
  - نام Branch، شماره Commit و وضعیت Commit، Review یا Merge در آن نمی‌آید.
  - «قدم بعدی» طوری نوشته می‌شود که **بعد از Merge** همان Branch درست باشد.

