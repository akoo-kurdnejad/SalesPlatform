# ADR-0014: Observability پایه با OpenTelemetry (Trace و Metric) و Serilog (Log) روی یک مقصد OTLP

**وضعیت:** Accepted (2026-12-24، مالک)
**تاریخ:** 2026-12-24
**تصمیم‌گیرنده:** مالک پروژه

## زمینه (Context)

- سرویس Ordering پنج Endpoint دارد ولی هیچ Trace و Metricی ندارد. لاگ هم فقط Console پیش‌فرض ASP.NET Core است. یک خطای 500 فقط با `traceId` پاسخ و جستجو در Console پیدا می‌شود.
- فاز 2 Broker و Outbox publisher، و فاز 4 Saga بین چند سرویس را می‌آورد. بدون Trace توزیع‌شده، دنبال‌کردن یک سفارش بین سرویس‌ها عملاً ممکن نیست. ارزان‌ترین زمان افزودن آن قبل از سرویس دوم است (ROADMAP 1.7، [plan فاز 1](../plans/phase-1.md) T6).
- `traceId` در ProblemDetails امروز `Activity.Id` است، یعنی کل `traceparent`. این مقدار در Tempo و Loki مستقیم قابل جستجو نیست (ROADMAP 1.11). اصلاح آن [ADR-0017](0017-api-error-contract-problem-details.md) Amendment 3 است.
- در .NET 10 وقتی یک `IExceptionHandler` خطا را مدیریت کند (`TryHandleAsync` → `true`)، Middleware به‌طور پیش‌فرض لاگ آن، رویداد `HandledException` و Tag `error.type` روی `http.server.request.duration` را **حذف می‌کند** ([breaking change](https://learn.microsoft.com/en-us/dotnet/core/compatibility/aspnet-core/10/exception-handler-diagnostics-suppressed)). تمام خطاهای ما از همین مسیر می‌گذرند. پس بدون تصمیم صریح، 500ها در Metric خطا شمرده نمی‌شوند.
- مالک پروژه پیشاپیش تصمیم گرفته که لاگ با Serilog باشد ([plan فاز 1](../plans/phase-1.md) T6).
- محدودیت‌ها: تست‌ها و CI نباید به Collector وابسته باشند. قطع‌بودن Collector نباید درخواست را خراب کند. داده شخصی نباید به Backend Observability برسد. فعلاً یک سرویس داریم و استخراج به پروژه مشترک تا فاز 3 صبر می‌کند.

## تصمیم (Decision)

1. **Trace و Metric با OpenTelemetry .NET SDK** (`OpenTelemetry.Extensions.Hosting`)، فقط با پکیج‌های پایدار:
   - Trace: ASP.NET Core، HttpClient و Npgsql (`Npgsql.OpenTelemetry`، نسخه هم‌خوان با Npgsql). Instrumentation مخصوص EF Core نسخه پایدار ندارد. Span دیتابیس همان Span خود Npgsql است.
   - Metric: ASP.NET Core، HttpClient، Meter داخلی Runtime (`System.Runtime`، که در .NET 9+ خود Runtime منتشر می‌کند) و Meter `Npgsql`.
   - Resource: `service.name = ordering-api`، `service.version` از Assembly، و `deployment.environment.name` از Environment.
2. **Sampling**: `ParentBased(TraceIdRatioBased(ratio))`، با یک استثنا: برای والد **راه دور و Not sampled** (`traceparent` با پرچم `00`) هم همان `TraceIdRatioBased(ratio)` تصمیم می‌گیرد، نه پیش‌فرض `AlwaysOff`. نسبت از `Observability:TraceSamplingRatio` خوانده می‌شود: `1.0` در Development، `0.1` در بقیه محیط‌ها. مقدار بیرون از `[0, 1]`، و همچنین `NaN` (که عدد خوانده می‌شود ولی در هیچ مقایسه‌ای رد نمی‌شود)، اجرای برنامه را در Startup متوقف می‌کند.
   - **چرا (2026-12-25):** کلاینتی که Trace context می‌فرستد ولی خودش چیزی ثبت نمی‌کند، مثلاً کلاینت `.http` در Visual Studio، `traceparent` با پرچم `00` می‌فرستد. با پیش‌فرض ParentBased آن درخواست حتی با نسبت `1.0` هیچ Span نداشت و در Tempo پیدا نمی‌شد. حالا نسبت خود سرویس تصمیم می‌گیرد و Trace ID همان مقدار فراخواننده می‌ماند، پس `traceId` پاسخ و لاگ با Tempo یکی است.
   - **بقیه حالت‌ها پیش‌فرض می‌مانند:** والد راه دور Sampled همیشه دنبال می‌شود. والد محلی Sampled دنبال می‌شود و والد محلی Not sampled همیشه حذف می‌شود. این آخری عمداً عوض نمی‌شود: Spanهای دیتابیس `/health` فرزند محلی Span فیلترشده آن‌اند و فقط به همین دلیل حذف می‌شوند (بند 6).
   - تست: `SamplingTests` (هر حالت والد با نسبت 0 و 1، و نسبت 1 با پرچم `00` از Pipeline واقعی) و `TelemetryTests` (`/health` با پرچم `00` روی PostgreSQL واقعی هیچ Span، از جمله Span دیتابیس، ندارد).
3. **Log با Serilog** (`Serilog.AspNetCore`):
   - Serilog جای `ILoggerFactory` را می‌گیرد (`AddSerilog`). سطح‌ها از بخش `Serilog` در appsettings خوانده می‌شوند، نه از `Logging`.
   - Console در Development متن خوانا است و در بقیه محیط‌ها JSON (`RenderedCompactJsonFormatter`).
   - Bootstrap logger فقط خطای Startup را در Console می‌نویسد.
   - ارسال با `Serilog.Sinks.OpenTelemetry` به همان مقصد OTLP. `TraceId` و `SpanId` از `Activity.Current` روی هر رکورد می‌نشیند.
   - `builder.Logging.AddOpenTelemetry` فعال **نمی‌شود**؛ وگرنه هر لاگ دو بار ارسال می‌شود.
   - `UseSerilogRequestLogging` یک لاگ برای هر درخواست می‌نویسد، بدون Query string و بدنه، و جای لاگ‌های Hosting را می‌گیرد (`Microsoft.AspNetCore` روی Warning).
4. **Exporter فقط با Endpoint**: کلید `OTEL_EXPORTER_OTLP_ENDPOINT` (نام استاندارد OpenTelemetry؛ از appsettings یا متغیر محیطی) تنها کلید روشن‌کردن ارسال است.
   - بدون آن هیچ Exporter و هیچ Sink OTLP ثبت نمی‌شود. Instrumentation و Activityها می‌مانند، تا `traceId` و لاگ همچنان Trace ID داشته باشند.
   - پروتکل gRPC (پیش‌فرض هر دو کتابخانه) است. ارسال Batch و پس‌زمینه است؛ قطع‌بودن Collector فقط باعث ازدست‌رفتن Telemetry می‌شود، نه خطای درخواست.
5. **خطاها**: `ExceptionHandlerOptions.SuppressDiagnosticsCallback` تشخیص .NET را فقط برای پاسخ‌های **زیر 500** حذف می‌کند.
   - 5xx: لاگ Error خود ASP.NET Core همراه Exception، `error.type` روی `http.server.request.duration`، و Span با Status `Error`. `UnhandledExceptionHandler` دیگر خودش لاگ نمی‌نویسد تا لاگ تکراری نشود.
   - 4xx: لاگ Error و `error.type` ندارند. خطای فراخواننده است، نه خطای سرور.
6. **`/health`** نه Span دارد (Filter در Instrumentation ASP.NET Core؛ Spanهای فرزند آن والد محلی Not sampled دارند و با ParentBased حذف می‌شوند) و نه لاگ درخواست.
7. **داده شخصی**: آدرس، دلیل لغو، بدنه درخواست، مقدار پارامترهای SQL و Connection string نه لاگ می‌شوند و نه Tag:
   - `EnableSensitiveDataLogging` روشن نمی‌شود، پس EF و Npgsql مقدار پارامتر نمی‌نویسند.
   - `url.query` در Span به‌طور پیش‌فرض Redact می‌شود. `RecordException` خاموش می‌ماند.
   - هیچ DTO یا Command با Destructuring لاگ نمی‌شود.
8. **محل کد**: فعلاً در `Ordering.WebApi/Observability`. در فاز 3 با سرویس دوم به قالب مشترک منتقل می‌شود.
9. **Backend محلی**: `grafana/otel-lgtm` با نسخه Pin‌شده در `deploy/docker-compose.observability.yml`. فایل جداست، چون `docker-compose.yml` روی ماشین مالک تداخل پورت دارد. پورت‌ها فقط روی `127.0.0.1` باز می‌شوند. این Image برای Dev و Demo است، نه Production.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **A: OTel برای Trace/Metric + Serilog با Sink OTLP، یک مقصد (انتخاب‌شده)** | متوسط | تصمیم مالک؛ سه سیگنال به یک Collector می‌روند؛ Log↔Trace با Trace ID لینک می‌شود؛ تعویض Backend فقط Endpoint است | دو کتابخانه با دو پیکربندی؛ سطح لاگ دیگر از `Logging` خوانده نمی‌شود؛ Serilog جای `ILoggerFactory` را می‌گیرد |
| B: فقط OpenTelemetry، لاگ با `builder.Logging.AddOpenTelemetry` | کم | یک SDK و یک پیکربندی؛ همان مسیر MEL | خلاف تصمیم مالک؛ Console ساختاریافته و Enricherهای Serilog را ندارد |
| C: Serilog با Sink مستقیم Loki/Seq، بدون OTLP برای لاگ | کم | Sinkهای آشنا | مسیر دوم و Backend-specific؛ لینک Log↔Trace باید دستی ساخته شود |
| D: Aspire Dashboard به‌جای otel-lgtm | کم | سبک، یک Container | درون‌حافظه‌ای؛ Prometheus/Loki/Tempo و Query آن‌ها را ندارد، پس DoD («در Grafana») را نمی‌سنجد |
| E: نگه‌داشتن لاگ خود `UnhandledExceptionHandler` و افزودن دستی `error.type` با `IHttpMetricsTagsFeature` | کم | پیام لاگ همان قالب قبلی را با `traceId` دارد | رفتار Framework را دستی تکرار می‌کند؛ رویداد `HandledException` را ندارد؛ با هر Handler جدید 5xx باید تکرار شود |

## تحلیل Trade-off

- A تنها گزینه‌ای است که هم تصمیم Serilog مالک را نگه می‌دارد و هم یک مسیر OTLP برای هر سه سیگنال دارد. چون کد فقط OTLP می‌فرستد، Backend فاز 6 (Collector و Tempo/Loki/Prometheus جدا) تغییری در کد نمی‌خواهد.
- بند 5 در برابر E: یک تنظیم روی Framework، به‌جای تکرار دستی رفتار آن در هر Handler. چیزی که از دست می‌دهیم: پیام لاگ 500 دیگر `traceId` را در متن ندارد و پیام عمومی ASP.NET Core است. Trace ID در فیلد رکورد لاگ هست (در Loki: `trace_id`؛ در JSON: `@tr`).
- هزینه A: سطح لاگ در دو جا تعریف نمی‌شود، ولی هر کس به `Logging:LogLevel` عادت دارد باید بداند که اثری ندارد. تست‌ها هم دیگر با `ILoggerProvider` لاگ را نمی‌گیرند؛ با `ILogEventSink` در DI می‌گیرند (`ReadFrom.Services`).
- Sampling پیش‌فرض 0.1 بیرون از Development حدس است، نه سنجش. با بار واقعی بازبینی می‌شود.

## پیامدها (Consequences)

- **آسان‌تر می‌شود:**
  - یک درخواست در Grafana از Span HTTP تا Span دیتابیس دیده می‌شود، و لاگ‌های همان Trace ID در Loki.
  - `traceId` پاسخ خطا مستقیم در Tempo و Loki جستجو می‌شود (Amendment 3 ADR-0017).
  - نرخ 5xx از Prometheus خوانده می‌شود (`error.type`).
  - سرویس بعدی همین الگو را می‌گیرد و Outbox publisher در فاز 2 می‌تواند Trace را در پیام ادامه دهد.
- **سخت‌تر می‌شود:**
  - **منفی:** دو کتابخانه Telemetry با چرخه نسخه جدا (OTel و Serilog)، و Npgsql.OpenTelemetry باید با Npgsql هم‌نسخه بماند.
  - **منفی:** تنظیم سطح لاگ از `Logging` به `Serilog:MinimumLevel` منتقل می‌شود. `Logging:LogLevel` بی‌اثر است.
  - **منفی:** وقتی Collector قطع است، Telemetry همان بازه بی‌صدا از دست می‌رود (فقط Self-log و EventSource). هیچ بافر پایداری نیست.
  - **منفی:** با نسبت 0.1 در محیط غیر Development، بیشتر درخواست‌ها Trace ذخیره‌شده ندارند، هرچند `traceId` پاسخ و لاگ را دارند.
  - **منفی (بند 2، والد راه دور Not sampled):** تصمیم فراخواننده دیگر قطعی نیست. وقتی سرویسی که `00` فرستاده عمداً Trace را نگه نداشته، این سرویس ممکن است آن را ثبت کند. نتیجه یک **Trace ناقص** است: Span ریشه فراخواننده در Tempo نیست و فقط تکه این سرویس (و سرویس‌های بعد از آن، که حالا `01` می‌گیرند) دیده می‌شود.
  - **منفی:** وقتی نسبت سرویس‌ها فرق کند، Trace ناقص عادی می‌شود. `TraceIdRatioBased` روی Trace ID قطعی است: با نسبت یکسان، سرویسی که `00` گرفته همان تصمیم فراخواننده را می‌گیرد و Trace ناقص پیش نمی‌آید. با نسبت بیشتر از فراخواننده، بخشی از Traceهایی را که فراخواننده کنار گذاشته ثبت می‌کند، بدون ریشه. (والد `01` همیشه دنبال می‌شود، پس نسبت کمتر Trace ثبت‌شده را قطع نمی‌کند.) تا فاز 4 (چند سرویس) نسبت همه سرویس‌ها باید یکی بماند؛ در فاز 6 با Tail sampling در Collector بازبینی می‌شود.
  - **منفی:** هر Endpoint یا Log جدید باید قاعده بند 7 (داده شخصی) را رعایت کند. تست فقط نمونه‌های فعلی را می‌سنجد.
  - **منفی:** `otel-lgtm` همه‌چیز را در یک Container و بدون Retention مطمئن نگه می‌دارد؛ برای Production مناسب نیست.
- **باید بعداً بازبینی شود:**
  - فاز 2: ادامه Trace از HTTP به پیام Outbox (`traceparent` در Header پیام).
  - فاز 3: انتقال پیکربندی به قالب مشترک سرویس‌ها.
  - فاز 6: Collector، Tempo، Loki و Prometheus جدا با Retention، Dashboard RED و Alert؛ و نسبت Sampling با بار واقعی (یا Tail sampling در Collector).
  - اگر Instrumentation EF Core پایدار شد، افزودن آن برای Span در سطح `SaveChanges` بررسی شود.

## اقدامات (Action Items)

- [x] پکیج‌های پایدار در `Directory.Packages.props`
- [x] `AddOrderingObservability()` و Request logging در `Ordering.WebApi/Observability`
- [x] `SuppressDiagnosticsCallback` برای 5xx و حذف لاگ تکراری از `UnhandledExceptionHandler`
- [x] تست‌ها: Trace ID پاسخ با Activity درخواست، Span دیتابیس فرزند Span HTTP، `/health` بدون Span و لاگ، لاگ Error و `error.type` برای 5xx و نه 4xx، نبود داده شخصی، کار بدون Endpoint و با Collector قطع
- [x] `deploy/docker-compose.observability.yml` با `grafana/otel-lgtm` Pin‌شده
- [x] بررسی واقعی در Grafana (Tempo، Loki، Prometheus) و ثبت شواهد در [plan فاز 1](../plans/phase-1.md) (2026-12-31، بخش «شواهد DoD»)
- [x] Sampler: والد راه دور Not sampled با همان نسبت (بند 2)، با `SamplingTests` و تست `/health` در `TelemetryTests`
- [x] رد `NaN` برای `Observability:TraceSamplingRatio` (`ExportTests.Invalid_settings_stop_the_startup`)
