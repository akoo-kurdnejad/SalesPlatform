# Quickstart: اعتبارسنجی ثبت سفارش و Idempotency

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-04

راهنمای اجرای سناریوهایی که نشان می‌دهند Feature کار می‌کند. قرارداد دقیق در
[contracts/place-order.openapi.yaml](contracts/place-order.openapi.yaml) و
[contracts/problem-types.md](contracts/problem-types.md) است و جداول داده در [data-model.md](data-model.md).

## پیش‌نیازها

- .NET 10 SDK و Docker در حال اجرا (برای Testcontainers).
- `dotnet tool restore` (یک بار برای هر Clone، برای `dotnet-ef`).
- برای اجرای دستی: Postgres محلی روی 5433 با `Ordering_DB` و رمز در user-secrets (CLAUDE.md، بخش Commands).

## 1. اعتبارسنجی خودکار (معیار پذیرش اصلی)

```powershell
dotnet build SalesPlatform.slnx
dotnet test  SalesPlatform.slnx                     # کل Solution، با Docker
dotnet test  SalesPlatform.slnx --filter "FullyQualifiedName~Ordering.IntegrationTests.PlaceOrderApi"
```

انتظار: همه سبز. نگاشت سناریوها به کلاس‌های تست (نام‌ها در tasks.md نهایی می‌شوند):

| سناریو | کجا | چه چیزی ثابت می‌شود |
|---|---|---|
| Story 1 | IntegrationTests (HTTP) | 201 و `Location`؛ 1 سفارش، 1 Outbox `OrderPlacedDomainEvent` و 1 سابقه کلید |
| Story 2 و SC-001 (پشت‌سرهم) | IntegrationTests | 20 تکرار: همه 201 با یک `orderId`، از دومی به بعد `Idempotent-Replayed: true`؛ در DB 1، 1، 1 |
| Story 6 و SC-001 (هم‌زمان) | IntegrationTests | 10 درخواست هم‌زمان: همه 201 با یک `orderId`؛ در DB 1، 1، 1 |
| Story 6.3 | IntegrationTests + Interceptor تستی | اولی شکست می‌خورد و دومیِ هم‌زمان سفارش را می‌سازد |
| Story 3 و SC-004 | IntegrationTests + ApplicationService.Tests | 400 با همه خطاهای فیلد در یک پاسخ و پیام‌های فارسی؛ کلید مفقود و بدقالب؛ 51 قلم؛ تعداد 0 و 1001؛ قلم تکراری |
| Story 4 | IntegrationTests | ارزهای مختلف: 422 `business-rule`، متمایز از 400 |
| Story 5 | IntegrationTests | همان کلید با محتوای دیگر: 422 `idempotency-key-reused`؛ سفارش اول دست‌نخورده |
| FR-005 | IntegrationTests | دو مشتری با یک کلید: دو سفارش |
| SC-002 | IntegrationTests + Interceptor تستی | شکست ذخیره: 500 و 0 سفارش، 0 Outbox، 0 کلید؛ تلاش بعدی با همان کلید 201 |
| SC-003 | IntegrationTests | هر دسته: `type`، `title`، `status`، `traceId`؛ بدون Stack trace و نام جدول یا کلاس |
| FR-014 | IntegrationTests یا WebApi.Tests | `/openapi/v1.json` شامل `x-internal: true` و هدر `Idempotency-Key` |
| FR-018 Invariant | Domain.Tests | `Order.Create` با قلم تکراری `DomainException` می‌دهد؛ `AddItem` همچنان جمع می‌زند |
| Unsupported status | Domain.Tests + IntegrationTests | `UnsupportedOrderStatusException` (نه `DomainException`)؛ نگاشت به 500 |
| زنجیره Decorator | WebApi.Tests (CompositionRoot) | `Validation → Idempotency → Handler` برای `PlaceOrderCommand`؛ هر Decorator دقیقاً یک بار |
| Fingerprint | Framework.Application.Tests | ترتیب ثابت؛ `1.5` برابر `1.50`؛ تغییر ترتیب اقلام یعنی Fingerprint متفاوت؛ کلید در هش نیست |
| Architecture | Ordering/Framework ArchitectureTests | Application به EF یا Npgsql وابسته نیست؛ Framework نام BC ندارد |

## 2. Migration

```powershell
dotnet ef migrations has-pending-model-changes -p src/Services/Ordering/Infrastructure/Ordering.DataAccess -s src/Services/Ordering/EndPoints/Ordering.WebApi
dotnet ef migrations script 20261120134743_initial AddIdempotencyRecords -p src/Services/Ordering/Infrastructure/Ordering.DataAccess -s src/Services/Ordering/EndPoints/Ordering.WebApi
```

انتظار:
- قبل از Migration: «pending changes». بعد از آن: بدون تغییر.
- SQL فقط شامل `CREATE TABLE "Ordering"."IdempotencyRecords"`، PK روی `("CustomerId", "Key")`، FK به `Orders` با
  `ON DELETE CASCADE` و Index روی `ResultId` است. هیچ `ALTER` یا `DROP` روی جدول موجود نیست.

## 3. بررسی دستی (اختیاری)

```powershell
dotnet run --project src/Services/Ordering/EndPoints/Ordering.WebApi      # http://localhost:5278
```

با [Ordering.WebApi.http](../../src/Services/Ordering/EndPoints/Ordering.WebApi/Ordering.WebApi.http)، که در پیاده‌سازی نمونه
`POST /api/orders` می‌گیرد:

1. ارسال با `Idempotency-Key: demo-1`: انتظار 201 و `Location`.
2. همان درخواست دوباره: انتظار 201، همان `orderId` و `Idempotent-Replayed: true`.
3. همان کلید با `quantity` دیگر: انتظار 422 و `type` برابر `urn:salesplatform:problem:idempotency-key-reused`.
4. بدون هدر کلید: انتظار 400 و خطا زیر `Idempotency-Key`.
5. `GET /openapi/v1.json`: عمل `PlaceOrder` با `x-internal: true`.

پس از بررسی دستی، داده آزمایشی در `Ordering_DB` می‌ماند. این دیتابیس توسعه است، نه تست.

## 4. خارج از این Quickstart

- **SC-005** (زمان پاسخ): Deferred به فاز 6 (Load test با k6). اینجا اندازه‌گیری نمی‌شود.
- `GET /api/orders/{id}` (مقصد `Location`) در T5 می‌آید.
