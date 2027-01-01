# SalesPlatform — Checkpoint

> فقط چیزی که از git معلوم نیست. وضعیت کار: `git status` و `git log`. قواعد نگهداری: [ROADMAP، روش کار ترکیبی](ROADMAP.md#روش-کار-ترکیبی).

- **تاریخ:** 2027-01-01
- **فاز فعال:** فاز 1، Vertical Slice سرویس Ordering ([plan](plans/phase-1.md)). Taskهای T1 تا T6 تمام شده‌اند؛ دو مورد تست Observability و خروجی Portfolio مانده‌اند.

## قدم بعدی
1. Permissions (Harness): قاعده `ask` برای `dotnet ef database update` و خاموش کردن `ApplyMigrationsOnStartup` در Development.
2. دو مورد تست Observability (`ExportTests` و تست metric) در [Backlog فاز 1](plans/phase-1.md#backlog).
3. [خروجی Portfolio پایان فاز 1](plans/phase-1.md#خروجی-portfolio-پایان-فاز-1).

## تصمیم‌های باز مالک
- Message broker و کتابخانه آن (ADR-0015) و Integration Event در برابر Domain Event (ADR-0016)؛ پیش‌نویس گزینه‌ها در ROADMAP، فاز 2.
- انتقال `Version` به `AggregateRoot` در Framework و سرنوشت `SequenceNumber`، در یک تغییر.

## محدودیت‌ها و خطرهای شناخته‌شده
- **Outbox منتشر نمی‌شود:** Worker و Broker نداریم و ردیف‌ها جمع می‌شوند (2.4). Inbox هنوز استفاده نمی‌شود (2.5).
- **Stateهای Saga نداریم:** سفارش با `StockReserved`، `AwaitingPayment`، `PaymentSuccess`، `PaymentFailed` یا `StockFailed` خوانده می‌شود، ولی هر رفتاری روی آن 500 می‌دهد. قبل از نوشتن این وضعیت‌ها در Saga، State آن‌ها ساخته شود (فاز 4).
- **امنیت، بدون احراز هویت:** هر فراخواننده‌ای هر سفارشی را می‌بیند یا تغییر می‌دهد و `customerId` از QueryString می‌آید (IDOR تا فاز 5). همه Endpointها داخلی‌اند.
- **امنیت، قیمت:** قیمت و نام کالا از Request می‌آیند (تا ساخت Basket و Pricing).
- **`SequenceNumber`** ذخیره نمی‌شود و پس از بارگذاری از صفر شروع می‌شود.
- **Framework.Application به Autofac وابسته است؛** جداکردن `Framework.Autofac` در [Backlog](plans/phase-1.md#backlog).
- **Sampling:** نسبت همه سرویس‌ها تا فاز 4 باید یکی بماند ([ADR-0014](adr/0014-observability-opentelemetry-serilog.md)). Backend فقط محلی است.
- **فهرست سفارش‌ها:** هزینه صفحه‌های عمیق خطی بالا می‌رود ([Backlog](plans/phase-1.md#backlog)).

## اسناد
[ROADMAP](ROADMAP.md) · [plan فاز 1](plans/phase-1.md) · [ADRها](adr/README.md)
