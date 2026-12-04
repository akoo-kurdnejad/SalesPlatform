# Data Model: ثبت سفارش از طریق API با محافظت در برابر ثبت تکراری

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Research**: [research.md](research.md) | **Date**: 2026-12-04

این سند مدل داده و قواعد اعتبارسنجی Feature را مشخص می‌کند. مدل موجود `Order` (اقلام، آدرس‌ها، Money، Outbox)
تغییر ساختاری نمی‌کند؛ فقط یک Invariant به `Order.Create` اضافه می‌شود و یک جدول جدید (`IdempotencyRecords`) می‌آید.

---

## 1. ورودی HTTP: `PlaceOrderRequest` (WebApi)

DTO مخصوص API در `Ordering.WebApi`. با `PlaceOrderCommand` یکی نیست (ADR-0007): نسخه‌بندی API و Command مستقل می‌ماند.

| فیلد | نوع | الزامی | منبع | قاعده (FR) |
|---|---|---|---|---|
| هدر `Idempotency-Key` | string | بله | Header | 1 تا 64 نویسه از `[A-Za-z0-9_-]` (FR-004، FR-016) |
| `customerId` | uuid | بله | Body | غیر تهی (`Guid.Empty` نامعتبر) |
| `shippingAddress` | Address | بله | Body | جدول آدرس پایین |
| `billingAddress` | Address | خیر | Body | اگر نباشد، کپی آدرس ارسال (رفتار فعلی `Order.Create`) |
| `items` | OrderItem[] | بله | Body | 1 تا 50 قلم (FR-017)؛ `(productId, productVariantId)` تکراری ممنوع (FR-018) |

**Address**

| فیلد | الزامی | حداکثر طول |
|---|---|---|
| `country` | بله | 100 |
| `province` | خیر | 100 |
| `city` | بله | 100 |
| `street` | بله | 250 |
| `postalCode` | بله | 20 |

**OrderItem**

| فیلد | نوع | الزامی | قاعده |
|---|---|---|---|
| `productId` | uuid | بله | غیر تهی |
| `productVariantId` | uuid | بله | غیر تهی |
| `productName` | string | بله | حداکثر 200 |
| `sku` | string | بله | حداکثر 100 |
| `quantity` | int | بله | 1 تا 1000 (FR-017) |
| `unitPriceAmount` | decimal | بله | ≥ 0 (صفر مجاز، Assumptions)؛ ستون `numeric(18,2)` |
| `currency` | string | بله | دقیقاً سه نویسه؛ همه اقلام یک ارز (قاعده کسب‌وکار در Domain، 422) |

شکل اقلام و آدرس عمداً همان `PlaceOrderItemDTO` و `PlaceOrderAddressDTO` فعلی است، تا Mapping در Endpoint یک‌به‌یک بماند.

> طول‌ها و قواعد قیمت و ارز همان Validator فعلی است. Spec ورودی پذیرفته‌شده را بی‌صدا تغییر نمی‌دهد
> (یادداشت‌های [checklists/requirements.md](checklists/requirements.md)). فقط FR-016، FR-017 و FR-018 قاعده **جدید** هستند.

## 2. Command: `PlaceOrderCommand` (Ordering.ApplicationService)

```text
PlaceOrderCommand(
    string IdempotencyKey,          // جدید؛ از هدر
    Guid CustomerId,
    PlaceOrderAddressDTO ShippingAddress,
    PlaceOrderAddressDTO? BillingAddress,
    IReadOnlyList<PlaceOrderItemDTO> Items)
  : ICommand<Guid>, IIdempotentCommand
```

- `IIdempotentCommand.IdempotencyScope` همان `CustomerId` است (پیاده‌سازی صریح Interface). FR-005: کلید در محدوده مشتری.
- **ترتیب پارامترها قرارداد Fingerprint است** (R4). جابه‌جایی آن‌ها بدون تغییر پیشوند نسخه (`v1:`) ممنوع است.
- Validator (`PlaceOrderCommandValidator`)، با پیام‌های فارسی:
  - قواعد موجود.
  - **جدید**: قالب کلید، روی نام فیلد `Idempotency-Key` (FR-016).
  - **جدید**: حداکثر 50 قلم و `Quantity` بین 1 و 1000 (FR-017).
  - **جدید**: یکتایی `(ProductId, ProductVariantId)` (FR-018).

## 3. Domain: Invariant جدید و Exception جدید (Ordering.Domain)

### 3.1. Invariant FR-018 در `Order.Create`

- **قاعده**: یک سفارش برای هر `(ProductId, ProductVariantId)` حداکثر یک ردیف دارد.
- `Order.Create` اگر در `items` دو ورودی با همان جفت ببیند، `DomainException` (انگلیسی) پرتاب می‌کند.
  نمونه پیام: `"Order cannot contain the same product variant more than once."`
- این Invariant پشتیبان Validator است (دفاع در عمق). از مسیر HTTP به آن نمی‌رسیم، چون Validator اول اجرا می‌شود و 400 می‌دهد.

**ناسازگاری فعلی Create و AddItem، و حل آن**

| مسیر | امروز | پس از این Feature |
|---|---|---|
| `Order.Create(items)` | تکراری‌ها **دو ردیف جدا** می‌شوند | تکراری **رد** می‌شود (`DomainException`) |
| `Order.AddItem(item)` روی سفارش موجود | با ردیف موجود **جمع** می‌شود (`IncreaseQuantity`) | بدون تغییر: جمع |

- هر دو مسیر Invariant «یک ردیف برای هر محصول و تنوع» را حفظ می‌کنند. تفاوت فقط در **سیاست ورودی** است:
  - تکرار در **یک** درخواست ساخت، نشانه خطای فراخواننده است.
  - اضافه‌کردن قلم به سفارش موجود، عمل مشروع «افزایش تعداد» است.
- تست Domain هر دو را صریح نشان می‌دهد.

### 3.2. `UnsupportedOrderStatusException`

- نوع جدید در `Ordering.Domain/Models/Orders/Exception/`. **از `DomainException` مشتق نمی‌شود** (مستقیم از `Exception`).
  به همین دلیل Handler خطای 422 آن را نمی‌گیرد و پاسخ 500 است.
- `OrderState.From(status)` برای Statusهای بدون کلاس State (`StockReserved`، `AwaitingPayment`، `PaymentSuccess`،
  `PaymentFailed`، `StockFailed`) آن را پرتاب می‌کند.
  پیام انگلیسی: `"Unsupported order status '{status}'."`
- تست‌های موجود که این حالت را بررسی می‌کنند، به نوع جدید تغییر می‌کنند:
  - `Ordering.Domain.Tests/Orders/OrderTests.cs`
  - `Ordering.IntegrationTests/OrderConcurrencyTests.cs`

## 4. Persistence: `IdempotencyRecord` (Ordering.DataAccess)

موجودیت Persistence است، **نه** Aggregate Domain. مفهوم Idempotency به تحویل درخواست مربوط است، نه به قواعد سفارش.

**جدول `"Ordering"."IdempotencyRecords"`**

| ستون | نوع PostgreSQL | Null | توضیح |
|---|---|---|---|
| `CustomerId` | `uuid` | NOT NULL | Scope کلید (FR-005) |
| `Key` | `varchar(64)` | NOT NULL | کلید فراخواننده، همان‌طور که رسیده (حساس به حروف) |
| `Fingerprint` | `varchar(80)` | NOT NULL | `v1:` و 64 نویسه Hex از SHA-256 (R4) |
| `ResultId` | `uuid` | NOT NULL | شناسه سفارش ساخته‌شده |
| `CreatedAt` | `timestamp with time zone` | NOT NULL | از `TimeProvider` |

- **کلید اصلی** `PK_IdempotencyRecords` روی `(CustomerId, Key)`. همین، Unique index درخواستی است.
  نام Constraint برای ترجمه `23505` در `UnitOfWork` لازم است و ثابت می‌ماند.
- **کلید خارجی** `FK_IdempotencyRecords_Orders_ResultId` به `Orders(Id)` با `ON DELETE CASCADE`.
  - FR-015 («تا وقتی سفارش هست») را در خود Schema پیاده می‌کند: نه Job پاک‌سازی لازم است، نه کلید یتیم می‌ماند.
  - Index روی `ResultId` (EF برای FK می‌سازد).
- **Migration**: `AddIdempotencyRecords`. فقط `CREATE TABLE` روی جدول جدید است، بدون Lock روی جدول‌های موجود و بدون
  از دست رفتن داده. SQL قبل از اعمال با `dotnet ef migrations script` بازبینی می‌شود (CLAUDE.md).

**چرخه عمر**

```text
(وجود ندارد) ──[SaveChanges موفق سفارش + سابقه، یک تراکنش]──► ذخیره‌شده ──[حذف سفارش، Cascade]──► (وجود ندارد)
      ▲                                                            │
      └──────[SaveChanges شکست / Rollback: هیچ ردیفی نمی‌ماند]────┘ (تغییر نمی‌کند؛ Update ندارد)
```

- سابقه هرگز Update نمی‌شود. حالت «در حال پردازش» وجود ندارد (R6): تا Commit نشده، برای تراکنش‌های دیگر دیده نمی‌شود.

## 5. Framework.Application: انواع جدید (`Framework.Application.Idempotency`)

بدون دانش از هیچ Bounded Context (ADR-0012). بدون Package جدید: `System.Text.Json` و `System.Security.Cryptography` بخشی از BCL هستند.

| نوع | نقش |
|---|---|
| `IIdempotentCommand` | `string IdempotencyKey`، `Guid IdempotencyScope` |
| `IdempotencyFingerprint` | `static string Compute(object command)`: JSON کانونی بدون کلید، سپس SHA-256 و پیشوند `v1:` |
| `IdempotencyContext` (Scoped) | `Pending` (Scope، Key، Fingerprint) برای UnitOfWork؛ `WasReplayed` برای Endpoint |
| `IIdempotencyStore` | `FindAsync(scope, key)` در DbContext جاری؛ `FindCommittedAsync(scope, key)` در Scope تازه؛ خروجی `IdempotencyEntry(Fingerprint, ResultId)` یا `null` |
| `IdempotentCommandHandlerDecorator<TCommand, TResult>` | قید `where TCommand : ICommand<TResult>, IIdempotentCommand`؛ فقط `TResult = Guid` |
| `IdempotencyKeyConflictException` | DataAccess هنگام `23505` روی PK سابقه پرتاب می‌کند؛ Decorator آن را می‌گیرد و بیرون نمی‌رود |
| `IdempotencyKeyReusedException` | همان کلید با Fingerprint متفاوت؛ نگاشت 422 |

**رفتار Decorator**

1. Fingerprint را حساب می‌کند.
2. `FindAsync` را صدا می‌زند:
   - سابقه پیدا شد و Fingerprint برابر است: `WasReplayed = true` و `ResultId` برمی‌گردد. Handler اجرا **نمی‌شود**.
   - سابقه پیدا شد و Fingerprint نابرابر است: `IdempotencyKeyReusedException`.
   - سابقه پیدا نشد: `Pending` را ثبت می‌کند و Handler را صدا می‌زند.
3. اگر `IdempotencyKeyConflictException` رخ داد، `FindCommittedAsync` را صدا می‌زند و مثل بند 2 تصمیم می‌گیرد.
   اگر باز هم چیزی پیدا نشد (حالت غیرممکن)، Exception اصلی دوباره پرتاب می‌شود و پاسخ 500 است.

## 6. رویداد `OrderPlacedDomainEvent`

- بدون تغییر. در اولین ثبت، یک ردیف در `OutboxMessages` در همان تراکنش ذخیره می‌شود (FR-003).
- در Replay هیچ ردیف جدیدی ساخته نمی‌شود، چون Handler اجرا نمی‌شود (Story 2).

## 7. پاسخ HTTP

| نتیجه | Status | هدرها | بدنه |
|---|---|---|---|
| ثبت جدید | 201 | `Location: /api/orders/{orderId}` | `{ "orderId": "…" }` |
| Replay | 201 | همان `Location` و `Idempotent-Replayed: true` | همان |
| خطا | 400، 409، 422، 500 | `Content-Type: application/problem+json` | ProblemDetails با `type` و `traceId` ([contracts/problem-types.md](contracts/problem-types.md)) |

`Location` به `GET /api/orders/{id}` اشاره می‌کند که در T5 ساخته می‌شود. تا آن زمان این آدرس 404 می‌دهد، و این در OpenAPI ذکر شده است.
