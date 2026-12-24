# Quickstart: اعتبارسنجی خواندن، لغو و تأیید سفارش

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-17

قرارداد دقیق: [orders.openapi.yaml](contracts/orders.openapi.yaml) و [problem-types.md](../001-place-order-api/contracts/problem-types.md).

## پیش‌نیازها

- .NET 10 SDK و Docker در حال اجرا.
- هر دو Amendment (ADR-0011 شماره 3 و ADR-0017 شماره 2) Accepted شده باشند.

## 1. اعتبارسنجی خودکار

```powershell
dotnet build SalesPlatform.slnx
dotnet test  SalesPlatform.slnx
```

| سناریو | کجا | چه چیزی ثابت می‌شود |
|---|---|---|
| Story 1، FR-001 | IntegrationTests (HTTP) | سفارش دوقلمی با همه فیلدها خوانده می‌شود؛ `Location` ثبت سفارش همان را برمی‌گرداند؛ `ETag` برابر `"1"` |
| FR-002، FR-018 | IntegrationTests | شناسه ناموجود → 404 `not-found`؛ شناسه بدقالب → 400 زیر `id` |
| FR-008 | IntegrationTests | هر 11 مقدار `OrderStatus` خواندنی است |
| Story 2، SC-005 | IntegrationTests | 25 سفارش، چند تا با `CreatedAt` یکسان: با هر `pageSize` از 1 تا 100 همه بدون تکرار و به ترتیب |
| FR-004، FR-005 | IntegrationTests + ApplicationService.Tests | فهرست خالی؛ بعد از آخرین صفحه؛ `page=2147483647` → 200 خالی، نه 500؛ 0، منفی، 101 و `abc` → 400 |
| شمارش در SQL | IntegrationTests | SQL ثبت‌شده `count(*)` دارد و اقلام بارگذاری نمی‌شوند |
| SC-001 (بی‌اثر بودن) | IntegrationTests | 20 خواندن در همه وضعیت‌ها: نسخه، وضعیت و Outbox بدون تغییر |
| SC-001 (وابستگی) | ArchitectureTests | Query Handlerها به `Order` وابسته نیستند؛ با Self-test |
| Story 3 و 4، SC-002 | IntegrationTests | موفق: دقیقاً یک رویداد با دلیل درست. ناموفق: صفر رویداد و نسخه ثابت، برای هر هفت دسته FR-014، از جمله 413 |
| FR-011 | Domain.Tests + IntegrationTests | تکرار: 200، همان نسخه، بدون رویداد دوم؛ دلیل رویداد همان دلیل اول |
| FR-012 | ApplicationService.Tests + IntegrationTests | 500 قبول؛ 501 → 400؛ فقط فاصله → بدون دلیل؛ بدون بدنه → بدون دلیل |
| FR-016 | IntegrationTests | وضعیت بدون State → 500 بدون جزئیات |
| FR-017 | IntegrationTests | نسخه درست → 200؛ بدون هدر → عادی؛ `W/"1"`، `*`، `1`، `"abc"` و فهرست → 400 زیر `If-Match`، حتی وقتی سفارش در وضعیت هدف است |
| **وضعیت هدف با ETag کهنه** | IntegrationTests | سفارش لغوشده (نسخه 2)، لغو با `If-Match: "1"` → 200، `ETag: "2"`، بدون رویداد دوم. همین برای تأیید |
| **Version ناهماهنگ** | IntegrationTests | سفارش تأییدشده (نسخه 2)، لغو با `If-Match: "1"` → 412؛ وضعیت و نسخه ثابت، بدون رویداد |
| **انتقال نامجاز با ETag درست** | IntegrationTests | سفارش لغوشده (نسخه 2)، تأیید با `If-Match: "2"` → 422 `business-rule`، بدون رویداد |
| **412 در برابر 409** | IntegrationTests | دو درخواست هم‌زمان که هر دو `If-Match: "1"` دارند: یکی 200 و دیگری **409**، نه 412 |
| Story 5، SC-003 | IntegrationTests | 10 تکرار با `BlockingCommitInterceptor` و `LockWaits`: یکی 200، یکی 409، یک رویداد متناظر |
| SC-004 | WebApi.Tests + IntegrationTests | هر دسته: `type`، `title`، `status` و `traceId`، بدون جزئیات داخلی |
| Container | WebApi.Tests (CompositionRoot) | `IQueryBus` و دو Handler از Container ساخته می‌شوند؛ Decorator اعتبارسنجی دقیقاً یک بار؛ ترتیب Exception handlerها |
| Framework | Framework.Application.Tests | `AutofacQueryBus` و Decorator با Fake |
| ردیف‌های خواندنی، لایه Metadata | DataAccess.Tests | با `IDesignTimeModel`: هر ستون ردیف، از جمله ستون‌های Owned Type، در جدول مدل نوشتن با همان نوع و Nullability هست؛ ردیف‌ها به هیچ جدولی Map نشده‌اند |
| ردیف‌های خواندنی، لایه Integration | IntegrationTests | سفارشی با مقدار متفاوت در هر فیلد: هر فیلد از ستون درست خوانده می‌شود |
| FR-020 | WebApi.Tests | `x-internal`، توضیح، و هدرهای `ETag` و `If-Match` در OpenAPI |

### تست‌های موجود که عوض می‌شوند

به‌خاطر ADR-0011 Amendment 3:
- `OrderTests.Confirmed_order_cannot_be_confirmed_again`: نام و انتظار آن.
- جدول وضعیت × عملیات در `MaterializedOrderStateTests`: ردیف‌های `(Confirmed, Confirm)` و `(Cancelled, Cancel)`.
- `Order_loaded_by_any_path_behaves_according_to_its_persisted_status` در `OrderConcurrencyTests.cs`: ردیف `Cancelled`.

به‌خاطر ADR-0017 Amendment 2:
- `CompositionRootTests.Exception_handlers_resolve_in_order_with_the_catch_all_last`: دو Handler جدید.

## 2. Migration

با `/add-migration AddOrdersCustomerListIndex`. انتظار: یک Migration جدا که SQL آن فقط یک
`CREATE INDEX CONCURRENTLY` روی `Ordering.Orders` دارد و بیرون از تراکنش اجرا می‌شود (`suppressTransaction: true`).
هر `CREATE TABLE` یا `CREATE VIEW` یعنی نگاشت ردیف‌های خواندنی اشتباه است.

## 3. بررسی دستی (SC-006)

WebApi در Development هنگام شروع Migrationها را اجرا می‌کند. پس این بخش **فقط** روی یک PostgreSQL موقت اجرا می‌شود، نه دیتابیس محلی.
همه دستورها در **یک** Shell اجرا می‌شوند. رمز یک‌بارمصرف است و جایی ذخیره نمی‌شود؛ Container بدون Volume است و با توقف حذف می‌شود.

```powershell
$pw = [guid]::NewGuid().ToString('N')
docker run --rm -d --name ordering-quickstart -e POSTGRES_PASSWORD=$pw -e POSTGRES_DB=Ordering_DB -p 127.0.0.1:55432:5432 postgres:17-alpine
foreach ($i in 1..30) { docker exec ordering-quickstart pg_isready -h localhost -U postgres; if ($LASTEXITCODE -eq 0) { break }; Start-Sleep 1 }

$env:ConnectionStrings__OrderingDatabase = "Host=localhost;Port=55432;Database=Ordering_DB;Username=postgres;Password=$pw"
dotnet run --project src/Services/Ordering/EndPoints/Ordering.WebApi      # http://localhost:5278
```

Environment variable بر user-secrets مقدم است. اگر `docker run` خطا داد یا `pg_isready` در 30 تلاش موفق نشد، ادامه نده.

با [Ordering.WebApi.http](../../src/Services/Ordering/EndPoints/Ordering.WebApi/Ordering.WebApi.http)، که در پیاده‌سازی کامل می‌شود:

1. ثبت سفارش → 201 و `Location`.
2. خواندن `Location` → 200، `Pending`، `ETag: "1"`.
3. تأیید با `If-Match: "1"` → 200، `Confirmed`، `ETag: "2"`.
4. لغو با `If-Match: "1"` → 412.
5. لغو با `If-Match: "2"` و دلیل → 200، `Cancelled`، `ETag: "3"`.
6. لغو دوباره بدون `If-Match` → 200، `ETag: "3"` بدون تغییر.
7. لغو دوباره با `If-Match: "2"` (قدیمی) → 200، `ETag: "3"` بدون تغییر.
8. تأیید با `If-Match: "3"` → 422.
9. فهرست مشتری → سفارش با `itemCount` درست.

در پایان، `dotnet run` را با `Ctrl+C` متوقف کن و در همان Shell:

```powershell
docker stop ordering-quickstart
Remove-Item Env:ConnectionStrings__OrderingDatabase
```
