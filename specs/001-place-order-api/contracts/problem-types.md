# Problem types: دسته‌های خطای Ordering API

**Feature**: [../spec.md](../spec.md) | **OpenAPI**: [place-order.openapi.yaml](place-order.openapi.yaml) | **Date**: 2026-12-04

همه پاسخ‌های خطا `application/problem+json` (RFC 9457) هستند. فراخواننده **دسته** را فقط از `type` تشخیص می‌دهد
(FR-012، SC-003). `title` و `detail` برای انسان‌اند و ممکن است تغییر کنند.

## فیلدهای مشترک

| فیلد | همیشه | توضیح |
|---|---|---|
| `type` | بله | یکی از URNهای جدول پایین؛ ثابت و بخشی از قرارداد |
| `title` | بله | خلاصه ثابت دسته |
| `status` | بله | همان Status HTTP |
| `traceId` | بله | شناسه پیگیری؛ همان Trace ID که روی لاگ سرور و در Tempo/Loki هست (FR-013). 32 نویسه hex؛ بدون Activity همان `HttpContext.TraceIdentifier` ([ADR-0017](../../../docs/adr/0017-api-error-contract-problem-details.md) Amendment 3) |
| `detail` | خیر | فقط برای 422؛ هرگز در 500 |
| `errors` | فقط 400 اعتبارسنجی | `{ "<field path>": ["پیام فارسی", …] }` |

## دسته‌ها

| `type` | Status | دسته Spec (FR-012) | چه وقت |
|---|---|---|---|
| `urn:salesplatform:problem:validation` | 400 | ورودی نامعتبر | خطای Validator (فیلدها، کلید مفقود یا بدقالب، سقف اقلام، قلم تکراری) یا بدنه غیرقابل‌خواندن |
| `urn:salesplatform:problem:business-rule` | 422 | نقض قاعده کسب‌وکار | `DomainException` یا `BusinessRuleValidationException` (مثلاً اقلام با ارزهای مختلف) |
| `urn:salesplatform:problem:idempotency-key-reused` | 422 | استفاده نادرست از کلید | همان کلید و همان مشتری، با محتوای متفاوت (FR-007) |
| `urn:salesplatform:problem:payload-too-large` | 413 | — (ADR-0017 Amendment 1) | بدنه بزرگ‌تر از سقف Endpoint. سقف برای هر Endpoint جداست: ثبت سفارش 256 KB و لغو 16 KB؛ بدون `detail` و `errors` |
| `urn:salesplatform:problem:concurrency-conflict` | 409 | — (خارج از دسته‌های Spec) | `DbUpdateConcurrencyException`؛ در ثبت سفارش رخ نمی‌دهد، برای Endpointهای تغییر وضعیت (T5) |
| `urn:salesplatform:problem:not-found` | 404 | یافت نشد ([spec 002](../../002-order-queries-lifecycle/spec.md)) | `OrderNotFoundException`: سفارشی با این شناسه نیست؛ بدون `detail` (ADR-0017 Amendment 2) |
| `urn:salesplatform:problem:precondition-failed` | 412 | پیش‌شرط برقرار نیست (spec 002) | `OrderVersionMismatchException`: سفارش از نسخه `If-Match` تغییر کرده و هنوز در وضعیت هدف نیست؛ بدون اثر و بدون `detail` (ADR-0017 Amendment 2) |
| `urn:salesplatform:problem:internal-error` | 500 | خطای غیرمنتظره | هر خطای دیگر، از جمله `UnsupportedOrderStatusException`؛ بدون `detail`، Stack trace یا نام کلاس و جدول |

### نام فیلدها در `errors`

- مسیر فیلد به **camelCase**، مثل بدنه JSON: `customerId`، `shippingAddress.city`، `items[1].quantity`.
- خطای کلید زیر نام هدر می‌آید: `Idempotency-Key`. خطای قالب `If-Match` هم زیر `If-Match` (ADR-0017 Amendment 2، Accepted در 2026-12-17).
- خطای «قلم تکراری» (FR-018) روی قلمی ثبت می‌شود که تکرار قلم قبلی است، مثلاً `items[2]`.
- خطای «بیش از 50 قلم» (FR-017) روی `items` ثبت می‌شود.

### 409، 412 یا 422؟

| دسته | یعنی | کار فراخواننده |
|---|---|---|
| `concurrency-conflict` (409) | در همین لحظه درخواست دیگری سفارش را تغییر داد | دوباره بخوان و اگر هنوز لازم است تکرار کن |
| `precondition-failed` (412) | سفارش از نسخه‌ای که در `If-Match` فرستادی عوض شده و در وضعیتی که خواستی نیست | دوباره بخوان و تصمیم بگیر |
| `business-rule` (422) | درخواست یا وضعیت فعلی سفارش با قواعد کسب‌وکار نمی‌خواند | همان درخواست را تکرار نکن |

## نمونه‌ها

**400: ورودی نامعتبر**

```json
{
  "type": "urn:salesplatform:problem:validation",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "Idempotency-Key": ["کلید یکتای درخواست الزامی است."],
    "items[0].quantity": ["تعداد باید بزرگ‌تر از صفر باشد."]
  },
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736"
}
```

**422: استفاده نادرست از کلید**

```json
{
  "type": "urn:salesplatform:problem:idempotency-key-reused",
  "title": "Idempotency key was already used with a different request.",
  "status": 422,
  "detail": "The idempotency key was already used for a different request by this customer.",
  "traceId": "4bf92f35…"
}
```

**500: خطای غیرمنتظره**

```json
{
  "type": "urn:salesplatform:problem:internal-error",
  "title": "An unexpected error occurred.",
  "status": 500,
  "traceId": "4bf92f35…"
}
```

## پایداری قرارداد

- URNها تغییر نمی‌کنند. دسته جدید یعنی URN جدید، و تغییر معنای یک URN ممنوع است.
- متن پیام‌های فارسی `errors` و `title` بخشی از قرارداد ماشینی نیستند.
- پاسخ‌های 404 و 405 خودکار ASP.NET Core (مسیر یا متد ناشناخته، نه سفارش ناموجود) هم `traceId` دارند، ولی `type` آن‌ها پیش‌فرض Framework است و در این Feature تعریف نمی‌شود.
