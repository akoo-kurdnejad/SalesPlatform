# فاز 1 — Vertical Slice سرویس Ordering: تقسیم به Task

> مرجع: [ROADMAP.md](../ROADMAP.md) فاز 1. هر Task یک واحد کار در Claude Code است: کوچک، با تست، و با Commit مستقل.
> ترتیب عمداً «اول درستی مدل و زیرساخت تست، بعد Endpoint» است: Endpointها روی مدلی ساخته می‌شوند که Concurrency و State آن درست است و از روز اول تست Integration واقعی دارند.
> وضعیت تصمیم‌ها: **پیشنهادی** تا وقتی مالک پروژه تأیید کند؛ تصمیم‌های معماری قبل از پیاده‌سازی ADR می‌گیرند.

| Task | آیتم‌های Roadmap | خروجی | ADR |
|---|---|---|---|
| T1 | 1.9، 1.4 | بازسازی State بدون وابستگی به Repository + Optimistic concurrency | — |
| T2 | 1.8، 1.10 | Testcontainers Postgres + Architecture tests | — |
| T3 | 1.1، 1.2 | `POST /api/orders` + CommandBus + ProblemDetails | ADR-0017 |
| T4 | 1.3 | Idempotency-Key برای ثبت سفارش | ADR-0013 |
| T5 | 1.5، 1.6 | Query side (Get/List) + Cancel/Confirm (Spec 002، Spec Kit) | [ADR-0018](../adr/0018-spec-driven-development-with-spec-kit.md) (روال) |
| T6 | 1.7 | Observability پایه (OpenTelemetry) | ADR-0014 |

> شماره ADRها ترتیبی‌اند. ADR-0012 به ادغام Framework در Monorepo رسید؛ ADR Broker در فاز 2 شماره 0015 و Integration Event شماره 0016 را می‌گیرد (ROADMAP).

## آزمایش Spec Kit (Spec-Driven Development) — تصمیم 2026-12-03

> **نتیجه (2026-12-11):** ادامه برای فیچرهای رفتاری، به‌عنوان روال دائمی: [ADR-0018](../adr/0018-spec-driven-development-with-spec-kit.md). قواعد پایین دائمی شدند؛ اصلاحات (سند سبک‌تر، اصلاح سندها هم‌زمان با تغییر طراحی) در ADR است. T5 با Spec Kit (Spec 002) انجام می‌شود؛ T6 زیرساختی است و با روش معمول.

- **دامنه:** T3 و T4 (ثبت سفارش از HTTP + Idempotency) با [GitHub Spec Kit](https://github.github.com/spec-kit/) انجام می‌شوند. T1 و T2 و T5 و T6 با روش فعلی.
- **چرا این دو:** رفتار بیزنسی و معیار پذیرش روشن دارند؛ Taskهای زیرساختی (T2، T6) برای SDD فقط تشریفات‌اند.
- **قواعد:**
  - `constitution` کوتاه است و به `CLAUDE.md` و ADRها **ارجاع** می‌دهد، محتوای آن‌ها را تکرار نمی‌کند (یک منبع حقیقت).
  - `spec.md` فقط «چه» و «چرا» (رفتار و معیار پذیرش)؛ «چطور» در `plan.md` و ADR.
  - Spec و Plan قبل از `tasks` در چت برنامه‌ریزی Review می‌شوند؛ `analyze` قبل از `implement` اجرا می‌شود.
  - `implement` گروه‌به‌گروه اجرا می‌شود، نه یکجا، تا Diff قابل Review بماند. Git workflow پروژه (Branch برای هر Task، بدون Commit) برقرار است.
  - نسخه Spec Kit Pin می‌شود.
- **ارزیابی بعد از T4:** اگر کیفیت یا سرعت بهتر شد، برای فاز 3 (Catalog/Inventory) ادامه و تصمیم در یک ADR ثبت می‌شود؛ وگرنه کنار گذاشته می‌شود.

### یادداشت ارزیابی بعد از T4 (2026-12-11) — برای تصمیم مالک

> فقط مشاهده است؛ تصمیم ادامه یا کنار گذاشتن با مالک است و در صورت ادامه ADR می‌گیرد.

- **چه کمک کرد:**
  - `clarify` سه تصمیم رفتاری را **قبل از کد** بست: انتظار به‌جای 409 در درخواست هم‌زمان، نگهداری کلید به اندازه عمر سفارش، و قالب کلید. هیچ‌کدام بعداً عوض نشد.
  - Spec با معیار پذیرش عددی (SC-001 تا SC-004) مستقیم به تست تبدیل شد: گروه 5 تقریباً یک‌به‌یک از Story و SC نوشته شد و هیچ باگ تولیدی پیدا نکرد.
  - `contracts/` (OpenAPI و `problem-types.md`) مرجع ثابت تست‌های HTTP و Review بود.
  - `implement` گروه‌به‌گروه Diff را قابل Review نگه داشت (شش گروه، هر کدام با Checkpoint و Commit جدا).
- **چه تشریفات بود یا هزینه داشت:**
  - حجم سند زیاد است: Spec، Plan، Research، Data model، Contracts، Quickstart و Tasks برای دو Task فاز 1. بخشی از آن تکرار ADR-0013 و ADR-0017 است.
  - سندها از کد عقب می‌مانند: قاعده Fingerprint در گروه 2 عوض شد (مرتب‌سازی ordinal نام‌ها به‌جای ترتیب اعلام)، ولی متن قدیمی در `data-model.md` §2، `research.md` R4، `quickstart.md` و T016/T029/T069 ماند. هر تغییر طراحی باید در چند فایل اصلاح شود.
  - کشف‌های حین پیاده‌سازی خارج از Spec ماندند و ADR جدا یا Amendment گرفتند: سقف بدنه 413 (ADR-0017 Amendment 1)، `ConfigureTestContainer` در Minimal hosting، و نادیده‌گرفتن سقف بدنه در TestServer.
  - `checklists/requirements.md` و Constitution Check برای این ابعاد ارزش کمی اضافه کردند؛ CLAUDE.md و ADRها همان کار را می‌کردند.
- **جمع‌بندی پیشنهادی (برای تصمیم):** برای Featureهای رفتاری با معیار پذیرش روشن (مثل Checkout در Basket یا رزرو در Inventory) Spec و `clarify` ارزش داشتند. برای بقیه سبک‌تر: Spec و Tasks، بدون Research/Data model جدا وقتی ADR هست.
- **راه‌اندازی (بعد از Merge شدن T2):** نصب CLI، `specify init` روی ریپوی موجود طبق راهنمای «Adopting Spec Kit in an Existing Project»، سپس `constitution`.

---

## T1 — درستی مدل: State و Concurrency

**بازسازی State (1.9)**
- گزینه‌ها: (الف) مشتق‌کردن Lazy از `Status` داخل خود Aggregate؛ (ب) `IMaterializationInterceptor` در EF؛ (ج) نگه‌داشتن وضع فعلی.
- **پیشنهاد: (الف).** `_state` فیلد غیرمپ‌شده و nullable می‌شود و یک Property خصوصی `State => _state ??= OrderState.From(Status)`. همه رفتارها از آن استفاده می‌کنند. `RestoreState` عمومی و Annotation بی‌اثر `OrderStateRestoration` حذف می‌شوند و Repository دیگر مسئول آن نیست.
- چرا: صفر وابستگی به زیرساخت، هر مسیر بارگذاری (Query، Include، Tracking) درست کار می‌کند، و Domain خودکفا می‌ماند. (ب) کار می‌کند ولی قانون Domain را به EF گره می‌زند.
- `OrderState.From` برای Statusهای بدون کلاس (`StockReserved` و ...) همچنان `DomainException` می‌دهد تا فاز 4.

**Optimistic concurrency (1.4)**
- گزینه‌ها: (الف) `xmin` در Postgres؛ (ب) `Version` خود Aggregate (از Framework) به‌عنوان Concurrency token که در Interceptor افزایش می‌یابد.
- **پیشنهاد: (ب).** `Version` در Domain معنا دارد: بعداً برای `ETag`/`If-Match` در API و برای ترتیب Integration eventها استفاده می‌شود. `xmin` ساده‌تر است ولی Postgres-specific و برای API نامرئی است.
- نکته حیاتی: اگر فقط یک `OrderItem` تغییر کند، EF خود `Order` را Modified نمی‌بیند. Interceptor باید با تغییر هر Entity داخل Aggregate، `Version` ریشه را افزایش دهد؛ وگرنه دو تغییر هم‌زمان روی آیتم‌ها Conflict نمی‌گیرند.
- قبل از پیاده‌سازی بررسی شود `AggregateRoot.Version` در Framework چطور Set می‌شود (Setter، افزایش داخلی یا هیچ).
- `DbUpdateConcurrencyException` در T3 به 409 نگاشت می‌شود.

**DoD:** تست Domain برای بارگذاری با هر Status؛ تست Integration که دو `DbContext` هم‌زمان یک سفارش را تغییر می‌دهند و دومی Concurrency exception می‌گیرد (حالت تغییر فقط آیتم هم پوشش داده شود)؛ Migration بازبینی‌شده.

---

## T2 — زیرساخت تست

- `Testcontainers.PostgreSql` با یک Fixture مشترک (`ICollectionFixture`) — یک Container برای کل Collection، دیتابیس تمیز بین تست‌ها (Respawn یا Transaction rollback).
- `WebApplicationFactory<Program>` که Connection string را از Container می‌گیرد؛ وابستگی به `ORDERING_TEST_CONNECTION` حذف می‌شود.
- CI: Runnerهای Ubuntu در GitHub Actions Docker دارند؛ تست‌های Integration در CI هم اجرا شوند.
- Architecture tests (ArchUnitNET یا NetArchTest): Domain به هیچ لایه بیرونی و به EF وابسته نیست؛ ApplicationService به DataAccess و WebApi وابسته نیست؛ هیچ نوع در فضای نام `DTOs` در امضای متدهای Domain نمی‌آید.
- InMemory provider فقط برای تست‌های DI باقی بماند؛ Round-trip واقعی روی Postgres انجام شود (InMemory رفتار Owned type، Concurrency و Constraintها را درست شبیه‌سازی نمی‌کند).

**DoD:** `dotnet test` محلی و در CI بدون تنظیم دستی، تست‌های Postgres را اجرا می‌کند.

---

## T3 — Endpoint و نگاشت خطا (ADR-0017)

> **تصمیم نهایی (2026-12-04):** Minimal API و قرارداد خطا در [ADR-0017](../adr/0017-api-error-contract-problem-details.md) ثبت شد:
> URNهای `urn:salesplatform:problem:*`، `traceId` در همه پاسخ‌ها، و `UnsupportedOrderStatusException` → 500 (ADR-0011 Amendment 2).
> جزئیات اجرا: [plan spec 001](../../specs/001-place-order-api/plan.md). متن پایین پیشنهاد اولیه است.

- **Controllers یا Minimal API؟** پوشه `Controllers` وجود دارد ولی خالی است. Minimal API با `MapGroup` و `TypedResults` در .NET 10 کم‌تشریفات‌تر است و OpenAPI دقیق‌تری می‌سازد؛ Controllers برای تیم‌هایی که Filter و Convention زیاد دارند آشناتر است. **پیشنهاد: Minimal API** (هر سرویس Endpointهای کمی دارد). هر دو قابل‌دفاع‌اند؛ فقط یکی انتخاب و در CLAUDE.md ثبت شود.
- `ICommandBus`/`IQueryBus` در Autofac ثبت شوند؛ Endpoint فقط Request → Command و Result → Response.
- `IExceptionHandler` + `AddProblemDetails`:

| Exception | Status |
|---|---|
| `ValidationException` (FluentValidation) | 400 با `ValidationProblemDetails` و دیکشنری `errors` |
| `DomainException` / `BusinessRuleValidationException` | 422 |
| NotFound (Exception یا Result اختصاصی) | 404 |
| `DbUpdateConcurrencyException` | 409 |
| بقیه | 500 بدون جزئیات داخلی؛ `traceId` در پاسخ |

- `POST /api/orders` → `201 Created` + هدر `Location`.
- قیمت از کلاینت: Endpoint طبق ROADMAP «داخلی» است؛ در OpenAPI توضیح داده شود.

**DoD:** تست‌های Endpoint روی Testcontainers برای 201، 400، 422 و 500.
✅ انجام شد (Spec 001، گروه 4 و 5): به‌علاوه 409، 413 و `traceId` در همه پاسخ‌ها.

---

## T4 — Idempotency (ADR-0013)

- **کجا اجرا شود؟** (الف) Middleware/Filter در HTTP با Cache؛ (ب) Decorator در Application که رکورد Idempotency را در **همان تراکنش** سفارش ذخیره می‌کند.
- **پیشنهاد: (ب).** فقط این گزینه اتمیک است: یا هم سفارش و هم رکورد ثبت می‌شوند یا هیچ‌کدام. (الف) بین «سفارش ثبت شد» و «پاسخ Cache شد» پنجره خطا دارد.
- طراحی: هدر `Idempotency-Key` برای `POST /api/orders` اجباری؛ جدول `IdempotencyRecords(CustomerId, Key, Fingerprint, ResultId, CreatedAt)` با کلید اصلی (Unique) روی `(CustomerId, Key)`؛ Command با `IIdempotentCommand` علامت می‌خورد.
- رفتارها (طبق Spec 001 پس از Clarification، 2026-12-04):
  - کلید تکراری + Body یکسان → همان پاسخ (201 با همان Id و همان `Location`) + هدر `Idempotent-Replayed: true`.
  - کلید تکراری + Body متفاوت → 422 (`urn:salesplatform:problem:idempotency-key-reused`، [ADR-0017](../adr/0017-api-error-contract-problem-details.md)).
  - دو درخواست هم‌زمان با یک کلید → درخواست دوم روی Unique index **منتظر** Commit اولی می‌ماند و **همان نتیجه** را می‌گیرد (نه 409). اگر اولی Rollback شود، دومی عادی ثبت می‌شود.
- `Scope` فعلاً `CustomerId` است؛ بعد از Identity (فاز 5) از Token گرفته می‌شود.
- **نگهداری:** کلید به اندازه عمر سفارش نگه داشته می‌شود (FK به `Orders` با `ON DELETE CASCADE`). پاک‌سازی زمانی (مثلاً ۲۴ ساعت) **ندارد**.
- تصمیم نهایی و گزینه‌ها: [ADR-0013](../adr/0013-idempotent-commands.md) (Accepted).

**DoD:** تست ارسال تکراری، Body متفاوت، 10 درخواست واقعاً هم‌زمان، و شکست ذخیره (کلید ثبت نمی‌شود).
✅ انجام شد (Spec 001، گروه 3 و 5)، به‌علاوه مسیر Conflict قطعی (درخواست دوم منتظر Commit اولی).

---

## T5 — Query side و Cancel/Confirm

> با Spec Kit طبق [ADR-0018](../adr/0018-spec-driven-development-with-spec-kit.md): Spec 002 در `specs/002-*`، روی Branch `feature/phase1-t5-order-queries-lifecycle`. متن پایین پیشنهاد اولیه و ورودی Plan است.

- Query handlerها در **DataAccess** پیاده‌سازی می‌شوند (Interface در Application)، با `AsNoTracking` و Projection مستقیم به DTO؛ از Repository عبور نمی‌کنند. این CQRS عمل‌گرایانه با یک دیتابیس است؛ Read model جدا (Mongo) فعلاً Overengineering است.
- `GET /api/orders/{id}` و `GET /api/orders?customerId=&page=&pageSize=` با سقف `pageSize`. Offset pagination فعلاً کافی است؛ Keyset وقتی حجم واقعاً بزرگ شد.
- ⚠️ IDOR: فیلتر `customerId` از QueryString تا Identity (فاز 5) ناامن است. فعلاً داخلی؛ در فاز 5 از Claim گرفته می‌شود.
- `POST /api/orders/{id}/cancel` و `/confirm`: Confirm در عمل کار Saga است؛ اینجا فقط برای تست State pattern از بیرون و به‌عنوان Endpoint داخلی/ادمین.
- اختیاری: `ETag` از `Version` و `If-Match` روی Cancel.

**DoD:** ثبت → خواندن → لغو با `.http`؛ لغو سفارش لغوشده → موفقیت بی‌اثر (2xx، بدون رویداد دوم).
✅ انجام شد (Spec 002، نُه گروه؛ [tasks](../../specs/002-order-queries-lifecycle/tasks.md)):
- Query handlerها در DataAccess روی ردیف‌های خواندنی (`ToView` روی همان جدول‌ها)، نه Aggregate؛ Architecture test این را می‌سنجد.
- Offset pagination با Index ترکیبی `IX_Orders_CustomerId_CreatedAt_Id` که `CONCURRENTLY` ساخته می‌شود.
- `ETag` و `If-Match` هر دو انجام شد، روی لغو و تأیید ([ADR-0017](../adr/0017-api-error-contract-problem-details.md) Amendment 2: 404 و 412).
- تکرار لغو و تأیید بی‌اثر است، حتی با `If-Match` قدیمی ([ADR-0011](../adr/0011-order-lifecycle-state-pattern.md) Amendment 3).
- مسیر نه‌مرحله‌ای DoD در `Ordering.WebApi.http`، با بررسی دستی روی PostgreSQL موقت.

---

## T6 — Observability پایه (ADR-0014)

- **Trace و Metric:** OpenTelemetry SDK (ASP.NET Core، HttpClient، EF Core/Npgsql) با Exporter OTLP.
- **Log — Serilog (تصمیم مالک پروژه):**
  - `Serilog.AspNetCore` با Bootstrap logger (لاگ خطاهای Startup) و پیکربندی از `appsettings` (`Serilog.Settings.Configuration`).
  - ارسال به Loki از طریق **`Serilog.Sinks.OpenTelemetry`** به همان OTel Collector — نه Sink مستقیم Loki. یک مسیر واحد برای هر سه سیگنال، و `TraceId`/`SpanId` از `Activity.Current` خودکار روی لاگ می‌نشیند تا Log↔Trace در Grafana لینک شود.
  - Console sink برای Dev (خوانا) و JSON ساختاریافته در Container.
  - `UseSerilogRequestLogging` به‌جای لاگ‌های پرحجم پیش‌فرض ASP.NET Core؛ Enricherهای `FromLogContext`، نام سرویس و Environment.
  - ⚠️ `builder.Logging.AddOpenTelemetry` فعال نشود؛ وگرنه هر لاگ دو بار به Loki می‌رسد.
  - هیچ داده حساس (آدرس کامل، Connection string، Token) در Destructuring لاگ نشود.
  - در فاز 3 پیکربندی Serilog + OTel به قالب مشترک سرویس‌ها (Framework یا `BuildingBlocks`) منتقل می‌شود تا تکرار نشود.
- **Backend محلی:** `grafana/otel-lgtm` — یک Container شامل OTel Collector، Prometheus (Metric)، Loki (Log)، Tempo (Trace) و Grafana. Image برای Dev/Demo/Test است، نه Production.
  - جایگزین سبک‌تر: Aspire Dashboard (درون‌حافظه‌ای، بدون Dashboard سفارشی و Alert).
  - چون کد فقط OTLP می‌فرستد، تعویض Backend فقط تغییر Endpoint است، نه کد.
- **فاز 6:** جداکردن Collector، Prometheus، Loki و Tempo به Containerهای مستقل با Retention، Dashboardهای سفارشی (RED metrics هر سرویس) و Alert — نزدیک به چیدمان Production.
- Correlation: `traceId` استاندارد W3C؛ همان مقدار در ProblemDetails (T3). Log و Trace در Grafana با `traceId` به هم لینک می‌شوند.
- ✅ سنجش استفاده از `IX_Orders_CustomerId_CreatedAt_Id` با داده زیاد (Spec 002، ریسک‌های [plan](../../specs/002-order-queries-lifecycle/plan.md#ریسکها))؛ نتیجه در «سنجش `IX_Orders_CustomerId_CreatedAt_Id`» پایین‌تر.

**DoD:** یک درخواست ثبت سفارش در Grafana: Trace در Tempo با Span مربوط به EF، لاگ‌های همان `traceId` در Loki، و Metric درخواست‌ها در Prometheus.

✅ انجام شد ([ADR-0014](../adr/0014-observability-opentelemetry-serilog.md)، [ADR-0017](../adr/0017-api-error-contract-problem-details.md) Amendment 3). Span «EF» همان Span خود Npgsql است، چون Instrumentation پایدار EF Core وجود ندارد (ADR-0014 بند 1).

### شواهد DoD (2026-12-31)

Backend: `grafana/otel-lgtm:0.44.0` از `deploy/docker-compose.observability.yml` (Grafana 13.4.0). WebApi با پروفایل `http-otlp` روی یک PostgreSQL موقت (`127.0.0.1:55432`، بدون Volume، رمز یک‌بارمصرف) اجرا شد، نه روی دیتابیس محلی. پرس‌وجوها از Proxy datasource در Grafana اجرا شدند (`/api/datasources/proxy/uid/<tempo|loki|prometheus>/...`).

| درخواست | `traceparent` ارسالی | پاسخ |
|---|---|---|
| ثبت سفارش `POST /api/orders` | `00-245880557b5cb23bfce3fae7a41db0e1-…-01` | 201 |
| خواندن `GET /api/orders/{id}` | `00-00cbf2e207842fc9a3c62deaa22e8d9b-…-00` (Not sampled، مثل کلاینت `.http` در Visual Studio) | 200 |
| شناسه بدقالب `GET /api/orders/not-a-guid` | `00-e7b5249536a537914aa7158e57f11e3e-…-01` | 400 با `traceId: e7b5249536a537914aa7158e57f11e3e` |

- **Tempo**، `GET /api/traces/245880557b5cb23bfce3fae7a41db0e1`: سه Span از `service.name = ordering-api`:
  - `Microsoft.AspNetCore` | `POST /api/orders/` | Server (فرزند Span راه دور فراخواننده)
  - `Npgsql` | `postgresql` | Client، دو بار، هر دو فرزند همان Trace
- **Tempo**، `GET /api/traces/00cbf2e207842fc9a3c62deaa22e8d9b`: یک Span Server با `GET /api/orders/{id}` و یک Span `Npgsql`. یعنی درخواست با پرچم `00` و نسبت `1.0` ثبت شد و Trace ID فراخواننده ماند (اصلاح Sampler، ADR-0014 بند 2).
- **Loki**، `{service_name="ordering-api"} | trace_id="245880557b5cb23bfce3fae7a41db0e1"`: سه رکورد Information:
  - `HTTP POST /api/orders responded 201 in 672.6486 ms`
  - دو `Executed DbCommand` (INSERT سفارش و SELECT سابقه Idempotency) با `Parameters=[@p0='?' …]`، یعنی بدون مقدار پارامتر (بند 7)
- **Loki**، `{service_name="ordering-api"} | trace_id="e7b5249536a537914aa7158e57f11e3e"`: فقط `HTTP GET /api/orders/not-a-guid responded 400 in 13.6479 ms` در سطح Information، بدون لاگ Error (بند 5). `traceId` پاسخ با `trace_id` در Loki یکی است (Amendment 3).
- **Prometheus**، `sum by (http_request_method, http_route, http_response_status_code, error_type) (http_server_request_duration_seconds_count{job="ordering-api"})` (Export Metric هر 60 ثانیه است):

  | Method | Route | Status | `error_type` | تعداد |
  |---|---|---|---|---|
  | POST | `/api/orders/` | 201 | — | 1 |
  | GET | `/api/orders/{id}` | 200 | — | 1 |
  | GET | `/api/orders/{id}` | 400 | — | 1 |
  | GET | `/health` | 200 | — | 1 |

  `/health` در Metric هست، ولی Span و لاگ درخواست ندارد. بند 6 فقط Span و لاگ را حذف می‌کند.

### سنجش `IX_Orders_CustomerId_CreatedAt_Id` (2026-12-31)

روی PostgreSQL موقت (`postgres:17-alpine`). Migrationها با اجرای WebApi روی همان دیتابیس اعمال شدند. SQL دو دستور `GetCustomerOrdersQueryHandler` از لاگ EF گرفته شد و به‌صورت Prepared statement با همان نوع پارامترها اجرا شد. هر `EXPLAIN (ANALYZE, BUFFERS)` دو بار اجرا شد و دومی (Cache گرم) گزارش شده است.

- **داده:** 1,005,000 سفارش (178 MB) و 2,010,000 قلم، بعد از `VACUUM ANALYZE`. ده هزار مشتری عادی هر کدام 100 سفارش دارند و یک مشتری پرسفارش 5,000 سفارش، با زمان تکراری در هر ده سفارش. اندازه Index برابر 79 MB است.
- **دستور صفحه:**
  ```sql
  SELECT o."Id", o."Status", o."TotalAmount", o."Currency",
         (SELECT count(*)::int FROM "Ordering"."OrderItems" AS o0 WHERE o."Id" = o0."OrderId"), o."CreatedAt"
  FROM "Ordering"."Orders" AS o
  WHERE o."CustomerId" = $1
  ORDER BY o."CreatedAt" DESC, o."Id" DESC
  LIMIT $2 OFFSET $3
  ```

| حالت | Plan | Buffers (shared hit) | Execution |
|---|---|---|---|
| مشتری عادی، صفحه 1 از 20 | `Index Scan using IX_Orders_CustomerId_CreatedAt_Id`، بدون Sort | 125 | 0.231 ms |
| مشتری عادی، `count(*)` | `Index Only Scan`، Heap Fetches: 0 | 5 | 0.064 ms |
| مشتری پرسفارش، صفحه 1 | `Index Scan`، بدون Sort | 105 | 0.114 ms |
| مشتری پرسفارش، صفحه آخر (Offset 4980) | `Index Scan`، 5,000 ردیف خوانده می‌شود | 25,152 | 17.615 ms |
| مشتری پرسفارش، `count(*)` | `Index Only Scan`، Heap Fetches: 0 | 40 | 0.583 ms |
| Generic plan (`plan_cache_mode = force_generic_plan`)، صفحه 1 | همان `Index Scan` با `$1` | 105 | 0.230 ms |
| **بدون Index** (در تراکنش Drop و Rollback شد)، مشتری عادی، صفحه 1 | `Parallel Seq Scan` + `Sort`، 1,004,900 ردیف حذف‌شده با Filter | 1,170 hit + 21,860 read | 43.219 ms |
| **بدون Index**، مشتری عادی، `count(*)` | `Parallel Seq Scan` | 1,075 hit + 21,764 read | 33.206 ms |

نتیجه:
- Index در همه حالت‌ها استفاده می‌شود، در Custom plan و Generic plan هر دو. ترتیب `CreatedAt DESC, Id DESC` مستقیم از Index می‌آید و Plan هیچ Sort ندارد.
- شمارش Index Only است و به Heap سر نمی‌زند.
- بدون Index، هر درخواست کل جدول را می‌خواند (حدود 22 هزار صفحه).

**یافته:** هزینه صفحه‌های عمیق خطی است، و Subquery تعداد اقلام آن را حدود پنج برابر می‌کند. در Offset 4980، Subquery برای **همه** 5,000 ردیف اجرا می‌شود (`SubPlan loops=5000`، 25,001 از 25,152 Buffer)، نه فقط برای 20 ردیف صفحه. علت این است که `OFFSET` ردیف‌ها را بعد از محاسبه فهرست ستون‌ها کنار می‌گذارد. با حجم فعلی (17.6 ms برای 5,000 سفارش یک مشتری) مسئله نیست. در Backlog ثبت شد.

---

## Backlog
> مواردی که در Review یا پیاده‌سازی Taskها پیدا شده‌اند و در Task مشخص‌شده انجام می‌شوند. اینجا فقط ثبت شده‌اند و هنوز پیاده‌سازی نشده‌اند.

| مقصد | مورد | چرا | منشأ |
|---|---|---|---|
| ✅ T2 | تست مدل EF: هر Entity type که `IAggregateRoot` است، یک Property `Version` از نوع `long` با `IsConcurrencyToken()` داشته باشد. تست با پیمایش `DbContext.Model` نوشته شود، تا Aggregate جدید هم خودکار پوشش داده شود. | `AggregateVersionInterceptor` ریشه‌ای را که این Property را ندارد **بی‌صدا نادیده می‌گیرد**. Aggregate جدید بدون `Version` هیچ محافظت هم‌زمانی ندارد و هیچ تستی شکست نمی‌خورد. | Review T1 |
| ✅ T3 | نوع Exception جدا برای «Unsupported order status» (مثلاً `UnsupportedOrderStatusException`)، که در نگاشت ProblemDetails به **500** برسد، نه 422. | `OrderState.From` الان `DomainException` می‌دهد که در T3 به 422 نگاشت می‌شود. اما وضعیتی که کلاس State ندارد **خطای برنامه یا داده** است، نه نقض قانون کسب‌وکار توسط کلاینت؛ کلاینت با ارسال دوباره درخواست نمی‌تواند آن را حل کند. | Review T1 |
| فاز 3 | انتقال `AggregateVersionInterceptor` به `BuildingBlocks` یا Framework (همراه قالب مشترک سرویس‌ها). | با سرویس دوم (Catalog یا Inventory) همین منطق لازم می‌شود و نباید کپی شود. اگر `Version` به `AggregateRoot` در Framework منتقل شود (Framework 1.1.0)، Interceptor کنار آن قرار می‌گیرد. | Review T1 |
| فاز 3 | ساخت Dictionary «(Entity type، مقدار کلید) → Entry» یک بار در هر `SaveChanges`، به‌جای جستجوی خطی در `FindTrackedPrincipal`. | الان برای هر Entry تغییرکرده کل Entryهای ردیابی‌شده پیمایش می‌شود: O(n²). برای Aggregateهای کوچک فعلی بی‌اثر است، اما در Batch یا Saga که چندین Aggregate در یک `DbContext` ردیابی می‌شوند گران می‌شود. | Review T1 |
| فاز 1 (بعد از T3) | جداکردن `AutofacCommandBus` و `CqrsModule` به پروژه جدید **`Framework.Autofac`**. Framework.Application فقط Abstractionها (`ICommandBus`، Handlerها، Decorator، `IUnitOfWork`) را نگه دارد. | الان Framework.Application به Autofac وابسته است، پس هر مصرف‌کننده Abstractionها مجبور به Autofac است. با جداسازی، Architecture test «Framework.Application به Autofac وابسته نیست» ممکن می‌شود. Follow-up در [ADR-0012](../adr/0012-framework-monorepo-project-reference.md). | ادغام Framework، بخش 2 |
| ✅ بعد از T5، قبل از پاک‌سازی Outbox (فاز 2.4) | ذخیره دلیل لغو و رد در خود `Order` (ستون nullable، مثلاً `CancellationReason`)، همراه Migration و ADR-0011 Amendment. سفارش‌های قبلی از Payload رویداد لغو در Outbox پر می‌شوند. **انجام شد (2026-12-24):** یک ستون مشترک `ClosureReason` (`varchar(500)`)، [ADR-0011](../adr/0011-order-lifecycle-state-pattern.md) Amendment 4، Migration `AddOrderClosureReason` با backfill از رویدادهای لغو و رد، و `closureReason` در `GET /api/orders/{id}`. | دلیل الان فقط در Payload رویداد است. Outbox صف موقت تحویل است و با پاک‌سازی آن دلیل برای همیشه گم می‌شود. | Review گروه 6 (Spec 002)؛ تصمیم مالک، 2026-12-24 |
| قبل از فاز 4 | انتقال نام هدرهای HTTP (`If-Match` و `Idempotency-Key`) از Validatorهای Application به WebApi. الان `PlaceOrderCommandValidator.IdempotencyKeyField` و `CancelOrderCommandValidator.ExpectedVersionField` نام هدر هستند و `OrdersEndpoints`، `OrderETag` و `ValidationExceptionHandler.HeaderFields` از آن‌ها می‌خوانند. Validator با نام Property خطا بدهد و WebApi آن را به نام هدر ترجمه کند. | نام هدر جزء قرارداد HTTP است و Application نباید آن را بشناسد. وقتی در فاز 4 همین Commandها از Saga یا Message فرستاده شوند، کلید خطای آن‌ها نباید نام یک هدر HTTP باشد. | تصمیم مالک، 2026-12-24 (گروه 9 Spec 002) |
| وقتی صفحه‌های عمیق واقعاً استفاده شوند (یا Keyset pagination) | در فهرست سفارش‌های مشتری، تعداد اقلام را فقط برای ردیف‌های همان صفحه بشمار: اول شناسه‌های صفحه را با Index بگیر، بعد Subquery را روی همان‌ها اجرا کن. یا با Keyset pagination `OFFSET` را کنار بگذار. | در `EXPLAIN (ANALYZE, BUFFERS)` با Offset 4980، Subquery تعداد اقلام برای همه 5,000 ردیف قبل از صفحه هم اجرا شد: 25,001 از 25,152 Buffer و 17.6 ms. با حجم فعلی مسئله نیست، ولی با رشد سفارش‌های یک مشتری خطی بالا می‌رود. | سنجش Index در T6 (2026-12-31) |
| بعد از Stop gate، قبل از فاز 2 | بررسی خاموش‌شدن WebApi با Collector از کار افتاده: Collector که اتصال را می‌پذیرد ولی جواب نمی‌دهد، و Collector قطع. اگر خاموشی کند است، سقف زمانی برای Flush نهایی Trace، Metric و Serilog بگذار. بعد دو تست کند `ExportTests` را اصلاح کن و به gate برگردان. | دو تست `ExportTests` گاهی 6 تا 34 ثانیه مکث می‌کنند. **فرض (بررسی‌نشده):** exporterهای OTLP هنگام بسته‌شدن host تا timeout صبر می‌کنند. اگر درست باشد، Deploy و Restart سرویس هم با Collector خراب کند می‌شود. | اندازه‌گیری Stop gate، Task 1 (2027-01-01) |
| بعد از Stop gate، قبل از فاز 2 | تست `ObservabilityTests.Request_duration_metric_marks_server_errors_with_error_type_and_client_errors_without` را به زمان‌بندی غیرحساس کن: تا رسیدن هر دو نقطه metric با مهلت صبر کند، مثل `Traces.ServerSpanAsync`. | در هر 6 اجرای سه‌پردازشی موازی شکست خورد و پشت‌سرهم همیشه سبز بود. **علت محتمل:** metric بعد از رسیدن پاسخ به کلاینت ثبت می‌شود، ولی تست فوری `FlushMetrics` می‌زند. در CI هم می‌تواند قرمز کاذب بدهد. | اندازه‌گیری Stop gate، Task 1 (2027-01-01) |

---

## خروجی Portfolio پایان فاز 1
README با دیاگرام C4 (Context و Container)، Badgeهای CI و Coverage، و بخش «در ۵ دقیقه اجرا کنید».
