# ADR-0017: قرارداد خطای HTTP با ProblemDetails و Endpointها با Minimal API

**وضعیت:** Accepted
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

- [ ] `AddProblemDetails` با `CustomizeProblemDetails` (`traceId`) و زنجیره `IExceptionHandler` در Ordering.WebApi
- [ ] ثابت‌های URN در یک کلاس (`ProblemTypes`)
- [ ] حذف `AddControllers`، `MapControllers` و پوشه خالی `Controllers/`؛ `MapGroup("/api/orders")`
- [ ] تست Integration برای هر دسته (Status، `type`، `traceId`، نبودِ جزئیات داخلی در 500)
- [ ] به‌روزرسانی `CLAUDE.md` (Open items: نگاشت خطا و 409) پس از پیاده‌سازی
