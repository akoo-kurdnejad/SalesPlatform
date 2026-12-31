# ADR-0017: قرارداد خطای HTTP با ProblemDetails و Endpointها با Minimal API

**وضعیت:** Accepted — با **Amendment 1** (2026-12-11): سقف بدنه و `payload-too-large`، و **Amendment 2** (2026-12-17، Accepted توسط مالک): `not-found` و `precondition-failed`، و **Amendment 3** (2026-12-24، Accepted توسط مالک): `traceId` فقط Trace ID خالص (همه در انتهای همین سند).
**تاریخ:** 2026-12-04
**تصمیم‌گیرنده:** مالک پروژه

## زمینه (Context)

- اولین Endpoint HTTP سرویس Ordering (`POST /api/orders`، فاز 1، T3؛ [spec 001](../../specs/001-place-order-api/spec.md)) ساخته می‌شود.
  پوشه `Controllers/` خالی است و هیچ قراردادی برای شکل Endpoint و پاسخ خطا وجود ندارد.
- [ADR-0006](0006-cqrs-command-query-handlers.md) تصمیم گرفته که Endpoint فقط `ICommandBus` و `IQueryBus` را صدا بزند و
  Cross-cutting با Decorator باشد. در «اقدامات» نگاشت `ValidationException` به 400 و `DomainException` به «409/422» با
  ProblemDetails را پیش‌بینی کرده، ولی تصمیم دقیق را ثبت نکرده است. این ADR آن را تکمیل می‌کند و ADR-0006 را تغییر نمی‌دهد.
- امروز `ValidationException` و `DomainException` به‌صورت 500 بیرون می‌آیند. فراخواننده نمی‌تواند خطای ورودی، قاعده کسب‌وکار
  و خطای سرور را از هم تشخیص دهد.
- الزامات Spec:
  - همه خطاها ساختار ثابت و قابل‌پردازش ماشینی دارند و دسته‌ها از هم قابل‌تشخیص‌اند (FR-012، SC-003).
  - خطای غیرمنتظره هیچ جزئیات داخلی ندارد ولی شناسه پیگیری دارد (FR-013).
  - پیام‌های اعتبارسنجی فارسی و به ازای هر فیلد (SC-004).
- این قرارداد فقط مال Ordering نیست: Basket، Gateway و سرویس‌های بعدی به همین `type`ها تکیه می‌کنند. پس قرارداد بین سرویس‌هاست
  و طبق Constitution (اصل VI) ADR لازم دارد.

## تصمیم (Decision)

1. **شکل Endpoint**: Minimal API، با `MapGroup` برای هر منبع و `TypedResults` با نوع خروجی صریح (`Results<…>`).
   - Endpoint فقط Request را به Command یا Query تبدیل می‌کند، Bus را صدا می‌زند و Result را به Response تبدیل می‌کند (طبق ADR-0006).
   - `AddControllers` و `MapControllers` حذف می‌شوند.
2. **قالب خطا**: همه پاسخ‌های خطا `application/problem+json` طبق RFC 9457 هستند (`AddProblemDetails`).
   - نگاشت Exception با زنجیره `IExceptionHandler`، نه `try/catch` در Endpoint.
3. **`type` ثابت برای هر دسته**، به‌صورت URN مستقل از میزبان:

| Exception | Status | `type` |
|---|---|---|
| `FluentValidation.ValidationException` (شامل کلید مفقود یا بدقالب)، `BadHttpRequestException` (بدنه غیرقابل‌خواندن) | 400 | `urn:salesplatform:problem:validation` |
| `Framework.Domain.Exceptions.DomainException` (پایه؛ شامل `BusinessRuleValidationException` و `DomainException` هر سرویس) | 422 | `urn:salesplatform:problem:business-rule` |
| `IdempotencyKeyReusedException` ([ADR-0013](0013-idempotent-commands.md)) | 422 | `urn:salesplatform:problem:idempotency-key-reused` |
| `DbUpdateConcurrencyException` | 409 | `urn:salesplatform:problem:concurrency-conflict` |
| هر Exception دیگر، از جمله `UnsupportedOrderStatusException` ([ADR-0011](0011-order-lifecycle-state-pattern.md)، Amendment 2) | 500 | `urn:salesplatform:problem:internal-error` |

4. **محتوا**:
   - **400**: `ValidationProblemDetails` با `errors`؛ کلیدها مسیر فیلد به camelCase (`items[1].quantity`) و خطای کلید زیر `Idempotency-Key`؛ پیام‌ها فارسی.
   - **422**: پیام Exception در `detail` (انگلیسی، طبق قاعده `DomainException`).
   - **500**: فقط `title` عمومی؛ بدون `detail`، Stack trace، نام کلاس، جدول یا پیام دیتابیس. Exception کامل با همان `traceId` لاگ می‌شود.
5. **`traceId` در همه پاسخ‌های خطا**، از جمله 404 و 405 خودکار، با `CustomizeProblemDetails`.
   مقدار: `Activity.Current?.Id ?? HttpContext.TraceIdentifier`.
6. **پایداری**: URNها تغییر نمی‌کنند. دسته جدید یعنی URN جدید، که در این ADR (با Amendment) و در
   [contracts/problem-types.md](../../specs/001-place-order-api/contracts/problem-types.md) ثبت می‌شود.
   متن `title`، `detail` و پیام‌های `errors` بخشی از قرارداد ماشینی نیستند.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **A: Minimal API + `IExceptionHandler` + ProblemDetails با URN (انتخاب‌شده)** | کم | استاندارد RFC؛ پشتیبانی داخلی ASP.NET Core؛ نگاشت یک‌جا؛ OpenAPI دقیق با `TypedResults` | نگاشت بر اساس نوع Exception است (Exception برای جریان کنترل) |
| B: Controllers + `ExceptionFilter` | کم | آشنا؛ Convention و Filter زیاد | تشریفات بیشتر برای Endpointهای کم؛ Filter فقط خطاهای MVC را می‌گیرد |
| C: الگوی Result (`Result<T, Error>`) از Handler به Endpoint، بدون Exception | متوسط | خطای مورد انتظار صریح در امضا؛ بدون هزینه Exception | قرارداد `ICommandHandler` در Framework و Decorator اعتبارسنجی عوض می‌شود؛ Invariantهای Domain همچنان Exception می‌دهند، پس دو مسیر خطا داریم |
| D: قالب خطای اختصاصی (`{ code, message }`) | کم | آزادی کامل | غیراستاندارد؛ ابزار و کلاینت‌ها باید یاد بگیرند |
| `type` به‌صورت URL مستندات (به‌جای URN) | کم | قابل کلیک | به محل میزبانی مستندات وابسته است و با جابه‌جایی می‌شکند |

## تحلیل Trade-off

- A کمترین کد و بیشترین استاندارد را دارد و ساختار Handler، Decorator و Domain موجود را دست نمی‌زند.
  Exception همین امروز زبان خطای Domain و Validation است (ADR-0004، ADR-0006)، و A فقط آن را در یک نقطه به HTTP ترجمه می‌کند.
- **422 برای قاعده کسب‌وکار** (نه 409): درخواست از نظر شکل درست است ولی از نظر معنا پذیرفته نیست. 409 برای تعارض با وضعیت
  هم‌زمان منبع (Concurrency) نگه داشته می‌شود، تا فراخواننده بداند Retry پس از بارگذاری دوباره معنا دارد.
- **`UnsupportedOrderStatusException` → 500**: وضعیتی که کلاس State ندارد خطای داده یا برنامه است. کلاینت با تغییر درخواست
  نمی‌تواند آن را حل کند، پس نباید 422 بگیرد.
- آنچه از دست می‌دهیم: خطاهای مورد انتظار در امضای متدها دیده نمی‌شوند. اگر هزینه یا ابهام آن محسوس شد، گزینه C با ADR جدید بازبینی می‌شود.

## پیامدها (Consequences)

- **آسان‌تر می‌شود:**
  - هر Endpoint جدید بدون کد خطا، همان قرارداد را می‌گیرد.
  - فراخواننده دسته را فقط از `type` تشخیص می‌دهد.
  - هر خطای 500 با `traceId` در لاگ پیدا می‌شود.
- **سخت‌تر می‌شود:**
  - هر Exception جدیدی که باید غیر 500 باشد، یک Handler یا یک ردیف در این ADR (Amendment) می‌خواهد. وگرنه پیش‌فرض 500 است، که امن است.
  - Exceptionهای سرویس که از `DomainException` مشتق می‌شوند خودکار 422 می‌شوند. پس خطای برنامه **نباید** از `DomainException` مشتق شود.
- **باید بعداً بازبینی شود:**
  - **T5**: نگاشت NotFound به 404 (Exception یا Result)، با Amendment.
  - **T6 (Observability، ADR-0014)**: هماهنگی `traceId` با Tracing توزیع‌شده.
  - **فاز 5 (Identity)**: 401 و 403 با همین قالب.
  - **Gateway**: یکسانی `type`ها در همه سرویس‌ها. اگر سرویس دوم همین Handlerها را تکرار کرد، انتقال به Framework (پروژه Web جدا) بررسی شود.

## اقدامات (Action Items)

- [x] `AddProblemDetails` با `CustomizeProblemDetails` (`traceId`) و زنجیره `IExceptionHandler` در Ordering.WebApi
- [x] ثابت‌های URN در یک کلاس (`ProblemTypes`)
- [x] حذف `AddControllers`، `MapControllers` و پوشه خالی `Controllers/`؛ `MapGroup("/api/orders")`
- [x] تست Integration برای هر دسته (Status، `type`، `traceId`، نبودِ جزئیات داخلی در 500)
- [x] به‌روزرسانی `CLAUDE.md` (Open items: نگاشت خطا و 409) پس از پیاده‌سازی

## Amendment 1 (2026-12-11): سقف حجم بدنه درخواست و دسته `payload-too-large`

**وضعیت:** Accepted
**تصمیم‌گیرنده:** مالک پروژه
**مرجع:** Review گروه 1 و درخواست گروه 4 [spec 001](../../specs/001-place-order-api/spec.md)
**دامنه:** یک دسته خطای جدید و یک سقف روی Endpoint ثبت سفارش. Minimal API، `IExceptionHandler`، URNهای قبلی و `traceId` تغییری نمی‌کنند.

### زمینه
- Endpoint ثبت سفارش بدنه JSON را کامل می‌خواند و Bind می‌کند. FR-017 حداکثر 50 قلم را رد می‌کند، اما فقط **بعد از** خواندن و Parse کل بدنه.
  بدنه چند مگابایتی (مثلاً یک `productName` بسیار بلند) حافظه و CPU مصرف می‌کند و تا Validator می‌رسد.
- بزرگ‌ترین سفارش معتبر (50 قلم، همه فیلدهای متنی در سقف طول ستون) حدود 40 KB JSON است.
- قرارداد ADR-0017 دسته‌ای برای «بدنه بیش از حد بزرگ» ندارد. Status درست HTTP برای آن 413 است و نباید با 400 اعتبارسنجی یکی شود،
  چون فراخواننده با اصلاح یک فیلد مشخص آن را حل نمی‌کند.

### تصمیم
1. **سقف**: `POST /api/orders` بدنه‌ای بزرگ‌تر از **256 KB** (`OrdersEndpoints.MaxRequestBodyBytes`) را نمی‌پذیرد.
   سقف روی Endpoint با `RequestSizeLimitAttribute` (`IRequestSizeLimitMetadata`) اعلام می‌شود، نه سراسری.
2. **دسته جدید**:

| Exception | Status | `type` |
|---|---|---|
| `BadHttpRequestException` با `StatusCode == 413` | 413 | `urn:salesplatform:problem:payload-too-large` |

   - بدون `detail` و بدون `errors`؛ فقط `type`، `title`، `status` و `traceId`.
   - `BadHttpRequestException` با Status دیگر همچنان 400 `validation` است (بند 3 تصمیم اصلی).
3. **اجرای مستقل از سرور**: `RequestBodySizeLimitMiddleware` (بعد از Routing) سقف Metadata را خودش اجرا می‌کند:
   - اگر `Content-Length` بیشتر از سقف باشد، همان ابتدا رد می‌شود.
   - بدنه بدون طول (Chunked) حداکثر تا سقف به‌علاوه یک بایت خوانده می‌شود. حافظه به همان سقف محدود است.
   - در هر دو حالت `BadHttpRequestException(413)` به زنجیره `IExceptionHandler` می‌رسد.
   - علت: Kestrel همین سقف را اعمال می‌کند، ولی هر سروری نه (TestServer آن را نادیده می‌گیرد). خطایی هم که هنگام Bind بدنه در Minimal API رخ دهد
     به Exception handlerها نمی‌رسد.

### گزینه‌ها
| گزینه | مزایا | معایب |
|---|---|---|
| **413 با URN جدید + Middleware مستقل از سرور (انتخاب‌شده)** | Status درست؛ دسته قابل تشخیص؛ رفتار در تست و تولید یکسان | یک Middleware کوچک و یک URN جدید |
| فقط `RequestSizeLimit` و تکیه بر Kestrel | کد کمتر | در TestServer قابل اثبات نیست؛ پاسخ Kestrel، ProblemDetails این قرارداد نیست |
| 413 با `type` اعتبارسنجی | بدون URN جدید | `type` و Status ناهمخوان؛ فراخواننده دسته را درست تشخیص نمی‌دهد |
| سقف سراسری `MaxRequestBodySize` روی Kestrel | یک تنظیم | برای Endpointهای آینده با بدنه بزرگ‌تر مناسب نیست؛ همان مشکل تست |

### پیامدها
- **مثبت:** بدنه بزرگ قبل از Parse رد می‌شود. پاسخ همان قالب ADR-0017 را دارد و در تست Host (بدون Kestrel) قابل اثبات است.
- **منفی:** بدنه Chunked زیر سقف یک بار در حافظه بافر می‌شود (حداکثر 256 KB).
- **بازبینی:** Endpointهای بعدی سقف خودشان را با همین Metadata اعلام می‌کنند. اگر Gateway سقف یکسان اعمال کرد، این Middleware حذف نمی‌شود، چون دفاع در عمق است.

### اعتبارسنجی
- `ProblemDetailsMappingTests`: بدنه 300 KB با `Content-Length` و بدون آن (Chunked) → 413 با `payload-too-large`، `traceId` و بدون Dispatch.
- بزرگ‌ترین سفارش معتبر (50 قلم با نام 200 نویسه‌ای) → 201.
- بررسی دستی روی Kestrel (`dotnet run`): هر دو حالت 413 با همین بدنه.

## Amendment 2 (2026-12-17): دسته‌های `not-found` (404) و `precondition-failed` (412)

**وضعیت:** Accepted (2026-12-17، مالک)
**تصمیم‌گیرنده:** مالک پروژه
**مرجع:** [spec 002](../../specs/002-order-queries-lifecycle/spec.md) (FR-002، FR-017، FR-019)، [plan 002](../../specs/002-order-queries-lifecycle/plan.md)
**دامنه:** دو دسته خطای جدید. Minimal API، زنجیره `IExceptionHandler`، URNهای قبلی، `traceId` و معنای 409 تغییری نمی‌کنند.

### زمینه
- T5 اولین Endpointهایی را می‌سازد که یک سفارش موجود را هدف می‌گیرند. سفارش ممکن است وجود نداشته باشد، و این ADR نگاشت 404 را به T5 سپرده بود.
- جزئیات سفارش `ETag` دارد و فراخواننده می‌تواند آن را با `If-Match` همراه لغو یا تأیید بفرستد. برای «سفارش از نسخه‌ای که دیدی عوض شده»
  دسته‌ای وجود ندارد.

### تصمیم
1. **دسته‌های جدید**:

| Exception | Status | `type` |
|---|---|---|
| `OrderNotFoundException` | 404 | `urn:salesplatform:problem:not-found` |
| `OrderVersionMismatchException` | 412 | `urn:salesplatform:problem:precondition-failed` |

   - هر دو بدون `detail` و `errors`؛ فقط `type`، `title`، `status` و `traceId`.
   - هیچ‌کدام از `DomainException` مشتق نمی‌شوند، وگرنه 422 می‌شدند.
   - هر کدام یک `IExceptionHandler` دارد که قبل از `UnhandledExceptionHandler` ثبت می‌شود.
2. **404 منبع در برابر 404 مسیر**: `not-found` یعنی مسیر درست است ولی سفارش وجود ندارد. 404 خودکار برای مسیر ناشناخته همان `type` پیش‌فرض Framework را نگه می‌دارد.
3. **412 در برابر 409**:
   - **412**: فراخواننده نسخه‌ای را اعلام کرده، سفارش هنوز در وضعیت هدف **نیست**، و Handler **قبل از هر تغییر** می‌بیند نسخه فعلی فرق دارد. فقط با `If-Match` رخ می‌دهد.
     اگر سفارش از قبل در وضعیت هدف باشد، پاسخ موفقیت بی‌اثر است، حتی با نسخه قدیمی ([ADR-0011](0011-order-lifecycle-state-pattern.md)، Amendment 3 بند 7).
   - **409**: سفارش بین بارگذاری و ذخیره **همین درخواست** عوض شده است (`DbUpdateConcurrencyException`). با `If-Match` و بدون آن ممکن است.
4. **`If-Match` بدقالب** دسته جدید نیست: 400 `validation`، با خطا زیر کلید `If-Match`. تنها قالب پذیرفته‌شده یک برچسب قوی `"<version>"` است.
5. **عمداً سخت‌تر از RFC 9110**: `If-Match: *`، فهرست چند برچسب و برچسب ضعیف (`W/"1"`) در RFC قالب معتبر دارند، ولی اینجا 400 می‌گیرند. دلیل:
   - همه فراخواننده‌ها داخلی‌اند، پس سازگاری با کلاینت HTTP عمومی لازم نیست.
   - سرویس فقط ETag قوی صادر می‌کند. برچسب ضعیف یا فهرست هرگز از پاسخ ما نیامده است.
   - استفاده نادرست باید با خطای واضح شکست بخورد. با رفتار RFC، `*` بی‌صدا هیچ نسخه‌ای را نمی‌سنجید و برچسب ضعیف 412 گمراه‌کننده می‌گرفت.

### گزینه‌ها
| گزینه | مزایا | معایب |
|---|---|---|
| **Exception با URN جدا برای هر دسته (انتخاب‌شده)** | همان سازوکار موجود؛ خواندن و نوشتن یک مسیر خطا دارند؛ فراخواننده دسته را از `type` می‌شناسد | Exception برای جریان مورد انتظار |
| `TypedResults.NotFound()` در Endpoint | بدون Exception | `type` پیش‌فرض Framework؛ Commandها به مسیر جدا نیاز دارند |
| 409 برای نسخه قدیمی | بدون URN جدید | دو علت متفاوت با یک دسته؛ خلاف معنای `If-Match` در HTTP |
| 422 برای سفارش ناموجود | بدون URN جدید | سفارش ناموجود نقض قاعده کسب‌وکار نیست |

### پیامدها
- **مثبت:** فراخواننده از `type` می‌فهمد چه کند. کار لازم برای 409، 412 و 422 در [problem-types.md](../../specs/001-place-order-api/contracts/problem-types.md) آمده است.
- **منفی:** فراخواننده باید سه دسته نزدیک به هم (409، 412، 422) را بشناسد.
- **منفی:** کلاینت یا Proxy استانداردی که `*`، فهرست یا `W/` بفرستد 400 می‌گیرد. اگر روزی API عمومی شد، بند 5 بازبینی می‌شود.
- **بازبینی:** سرویس دوم همین دو دسته را لازم دارد. آن زمان Exception پایه و Handlerها با هم برای انتقال به Framework بررسی می‌شوند.

### اعتبارسنجی
- `ProblemDetailsMappingTests`: هر دو Exception → Status، `type` و `traceId` درست، بدون `detail`.
- Integration روی PostgreSQL: نسخه قدیمی روی سفارشی که در وضعیت هدف نیست → 412 بدون تغییر و بدون رویداد؛ `*`، فهرست و `W/` → 400؛ دو درخواست هم‌زمان با یک `If-Match` → یکی 200 و دیگری 409.

### اقدامات
- [x] پذیرش این Amendment توسط مالک پروژه (Proposed → Accepted، 2026-12-17)
- [x] به‌روزرسانی [problem-types.md](../../specs/001-place-order-api/contracts/problem-types.md) (با علامت Proposed)
- [x] دو ثابت در `ProblemTypes` و دو `IExceptionHandler`
- [x] افزودن `If-Match` به `ValidationExceptionHandler.HeaderFields`
- [x] به‌روزرسانی جدول خطا در `.claude/rules/api.md`

## Amendment 3 (2026-12-24): `traceId` فقط Trace ID خالص است

**وضعیت:** Accepted (2026-12-24، مالک)
**تصمیم‌گیرنده:** مالک پروژه
**مرجع:** [ADR-0014](0014-observability-opentelemetry-serilog.md)، ROADMAP 1.11، [plan فاز 1](../plans/phase-1.md) T6
**دامنه:** فقط **مقدار** `traceId` در بند 5 تصمیم اصلی و «Exception کامل با همان `traceId` لاگ می‌شود» در بند 4. این‌که هر پاسخ خطا `traceId` دارد، نام فیلد، URNها و بقیه قرارداد تغییری نمی‌کنند.

### زمینه
- بند 5 مقدار را `Activity.Current?.Id ?? HttpContext.TraceIdentifier` تعیین کرده است. `Activity.Id` در قالب W3C کل `traceparent` است: `00-<trace-id>-<span-id>-<flags>`.
- Tempo یک Trace را با Trace ID (32 نویسه hex) پیدا می‌کند و Loki آن را در `trace_id` نگه می‌دارد. با مقدار فعلی، پشتیبانی باید رشته را دستی ببرد. Span ID داخل آن هم شناسه Span سرور است و برای فراخواننده معنایی ندارد.
- با ADR-0014، لاگ خطای 500 را خود ASP.NET Core می‌نویسد و Trace ID روی رکورد لاگ است، نه در متن پیام.

### تصمیم
1. **مقدار**: اگر `Activity.Current` وجود دارد و قالب آن W3C است، `traceId` همان `Activity.TraceId.ToHexString()` است: دقیقاً 32 نویسه hex کوچک، بدون نسخه، Span ID یا Flags.
2. **بدون Activity** (یا قالب غیر W3C): همان `HttpContext.TraceIdentifier`، مثل قبل.
3. **لاگ خطای 500**: رکورد لاگ همان Trace ID را در فیلد Trace خود دارد (`trace_id` در Loki). پیام دیگر `traceId` را در متن تکرار نمی‌کند.
4. اگر فراخواننده `traceparent` بفرستد، `traceId` پاسخ همان Trace ID اوست، چون Activity درخواست فرزند همان Trace است.

### گزینه‌ها
| گزینه | مزایا | معایب |
|---|---|---|
| **Trace ID خالص، Fallback به `TraceIdentifier` (انتخاب‌شده)** | مستقیم در Tempo و Loki جستجو می‌شود؛ همان مقدار لاگ؛ قالب ثابت | فراخواننده Span ID سرور را نمی‌بیند (لازم هم ندارد) |
| نگه‌داشتن `Activity.Id` کامل | بدون تغییر | جستجو نیاز به بریدن دستی رشته دارد؛ مسئله ROADMAP 1.11 می‌ماند |
| دو فیلد: `traceId` خالص و `traceparent` کامل | همه اطلاعات | فیلد اضافه بدون مصرف‌کننده؛ قرارداد بزرگ‌تر |
| Fallback به مقدار ساختگی (Trace ID تصادفی) | قالب همیشه 32 hex | مقداری که در هیچ Trace یا لاگی پیدا نمی‌شود، گمراه‌کننده است |

### پیامدها
- **مثبت:** `traceId` پاسخ را می‌توان مستقیم در Grafana (Tempo: `/api/traces/<id>`، Loki: `| trace_id="<id>"`) جستجو کرد.
- **منفی:** قالب مقدار عوض می‌شود. هر کلاینتی که `traceId` را به‌عنوان `traceparent` پارس می‌کرد می‌شکند. فعلاً همه فراخواننده‌ها داخلی‌اند و چنین کلاینتی نیست.
- **منفی:** قالب `traceId` در دو حالت فرق دارد (32 hex یا `TraceIdentifier` مثل `0HN...:00000001`). فراخواننده نباید به قالب آن تکیه کند؛ فقط آن را گزارش دهد.
- **بازبینی:** وقتی Gateway آمد، باید `traceparent` را منتقل کند تا `traceId` همان Trace سرتاسری باشد.

### اعتبارسنجی
- `ObservabilityTests` (Ordering.WebApi.Tests): با `traceparent` ارسالی، `traceId` پاسخ‌های 400 و 500 همان Trace ID است. بدون آن، 32 hex است و با Trace ID Span سرور یکی است.
- لاگ Error درخواست 500 همان Trace ID را دارد (`LogEvent.TraceId`)، در تست WebApi و تست‌های Integration قرارداد خطا.

### اقدامات
- [x] `ProblemResponses.TraceId` با Trace ID خالص
- [x] به‌روزرسانی [problem-types.md](../../specs/001-place-order-api/contracts/problem-types.md) و `.claude/rules/api.md` (بخش `api.md` در 2026-12-31 تکمیل شد: لاگ 500 را Middleware می‌نویسد و `traceId` در فیلد Trace آن است، نه در متن پیام)
