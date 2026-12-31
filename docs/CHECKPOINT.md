# SalesPlatform — Checkpoint

> فقط چیزی که از git معلوم نیست. وضعیت کار: `git status` و `git log`. قواعد نگهداری: [ROADMAP، روش کار ترکیبی](ROADMAP.md#روش-کار-ترکیبی).

- **تاریخ:** 2026-12-31
- **فاز فعال:** فاز 1، Vertical Slice سرویس Ordering ([plan](plans/phase-1.md)). Taskهای T1 تا T6 تمام شده‌اند؛ خروجی Portfolio مانده است.

## قدم بعدی
1. Stop gate (Harness): [طراحی](harness/01-stop-gate-design.md)، [پلن](harness/01-stop-gate-plan.md) از Task 1.
2. [خروجی Portfolio پایان فاز 1](plans/phase-1.md#خروجی-portfolio-پایان-فاز-1).
3. فاز 2: پیش‌نیازهای قرارداد رویداد، بند 2.0 در [ROADMAP](ROADMAP.md#فاز-2--messaging-۲-هفته).

## تصمیم‌های باز مالک
- Message broker و کتابخانه آن (ADR-0015) و Integration Event در برابر Domain Event (ADR-0016)؛ پیش‌نویس گزینه‌ها در ROADMAP، فاز 2.
- انتقال `Version` به `AggregateRoot` در Framework و سرنوشت `SequenceNumber`، در یک تغییر.

## محدودیت‌ها و خطرهای شناخته‌شده
- **Outbox منتشر نمی‌شود:** Worker و Broker نداریم و ردیف‌ها جمع می‌شوند (2.4). Inbox هنوز استفاده نمی‌شود (2.5).
- **Stateهای Saga نداریم:** سفارش با `StockReserved`، `AwaitingPayment`، `PaymentSuccess`، `PaymentFailed` یا `StockFailed` خوانده می‌شود، ولی هر رفتاری روی آن 500 می‌دهد. قبل از نوشتن این وضعیت‌ها در Saga، State آن‌ها ساخته شود (فاز 4).
- **امنیت، بدون احراز هویت:** هر فراخواننده‌ای هر سفارشی را می‌بیند یا تغییر می‌دهد و `customerId` از QueryString می‌آید (IDOR تا فاز 5). همه Endpointها داخلی‌اند.
- **امنیت، قیمت:** قیمت و نام کالا از Request می‌آیند (تا ساخت Basket و Pricing).
- **دیتابیس محلی:** Migration `AddOrderClosureReason` روی `Ordering_DB` اعمال نشده است؛ اجرای WebApi در Development آن را اعمال می‌کند.
- **`SequenceNumber`** ذخیره نمی‌شود و پس از بارگذاری از صفر شروع می‌شود.
- **Framework.Application به Autofac وابسته است؛** جداکردن `Framework.Autofac` در [Backlog](plans/phase-1.md#backlog).
- **Sampling:** نسبت همه سرویس‌ها تا فاز 4 باید یکی بماند ([ADR-0014](adr/0014-observability-opentelemetry-serilog.md)). Backend فقط محلی است.
- **فهرست سفارش‌ها:** هزینه صفحه‌های عمیق خطی بالا می‌رود ([Backlog](plans/phase-1.md#backlog)).

## اسناد
[ROADMAP](ROADMAP.md) · [plan فاز 1](plans/phase-1.md) · [ADRها](adr/README.md)
