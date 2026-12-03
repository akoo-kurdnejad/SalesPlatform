# ADR-0003: لایه‌بندی Clean Architecture در هر سرویس

**وضعیت:** Accepted
**تاریخ:** 2026-11-20 (بازسازی‌شده در 2026-11-29)
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
منطق کسب‌وکار (قوانین سفارش، وضعیت‌ها، مبلغ) باید مستقل از EF Core، ASP.NET Core و Broker قابل تست و تغییر باشد.
هر سرویس چند ورودی خواهد داشت (REST، gRPC، Consumer پیام) و چند خروجی (دیتابیس، Outbox، سرویس‌های دیگر).

## تصمیم
هر سرویس چهار پروژه دارد و وابستگی فقط **به سمت داخل** است:

```text
EndPoints/<Ctx>.WebApi              → Host، DI، Health check، (بعداً Controller/gRPC)
Infrastructure/<Ctx>.DataAccess     → EF Core، Repository، UnitOfWork، Outbox، Migration
ApplicationCore/<Ctx>.ApplicationService → Command/Query، Handler، Validator، DTO، IUnitOfWork
ApplicationCore/<Ctx>.Domain        → Aggregate، Entity، ValueObject، DomainEvent، Repository interface
```

- `Domain` به هیچ لایه بیرونی و هیچ کتابخانه زیرساختی ارجاع ندارد (فقط `Framework.Domain`).
- Interface‌ها در لایه داخلی تعریف و در لایه بیرونی پیاده‌سازی می‌شوند:
  `IOrderRepository` (Domain) ← `OrderRepository` (DataAccess)؛ `IUnitOfWork` (Application) ← `UnitOfWork` (DataAccess).
- ترکیب نهایی فقط در WebApi (Composition Root) انجام می‌شود.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **Clean / Onion با ۴ پروژه (انتخاب‌شده)** | متوسط | Domain خالص و تست‌پذیر بدون DB؛ قوانین وابستگی را کامپایلر چک می‌کند | پروژه و Mapping بیشتر؛ برای CRUD ساده سنگین |
| Vertical Slice (هر Feature یک پوشه، یک پروژه) | کم | Feature‌ها مستقل و کم‌تشریفات | مرز Domain و زیرساخت با نظم شخصی حفظ می‌شود نه کامپایلر — برای تمرین DDD ضعیف‌تر |
| N-Layer کلاسیک (UI → BLL → DAL) | کم | آشنا | Domain به DAL وابسته می‌شود؛ تست بدون DB سخت |

## تحلیل Trade-off
هزینه، چند پروژه و چند لایه Mapping بیشتر است. در مقابل، چون جدایی را ارجاع‌های پروژه تحمیل می‌کنند، نشت EF یا ASP.NET به Domain در زمان کامپایل شکست می‌خورد.
این برای پروژه‌ای که هدفش تمرین DDD است، ارزش هزینه را دارد.

## پیامدها
- **آسان‌تر:** تست Domain بدون دیتابیس (`Ordering.Domain.Tests`)؛ تعویض EF یا اضافه کردن gRPC بدون دست زدن به Domain.
- **سخت‌تر:** هر Feature در چند پروژه پخش می‌شود؛ Mapping بین DTO، Value Object و Entity دستی است ([ADR-0007](0007-dtos-never-enter-domain.md)).
- **نکته فعلی:** `DataAccess` به `ApplicationService` ارجاع دارد (برای پیاده‌سازی `IUnitOfWork`) — مجاز است چون جهت وابستگی همچنان به داخل است.

## اقدامات
- [x] ساختار ۴ پروژه‌ای Ordering
- [x] تست‌های Composition Root (`Ordering.WebApi.Tests`) برای اطمینان از سیم‌کشی DI
- [ ] (اختیاری) تست معماری خودکار (مثلاً NetArchTest) که ارجاع Domain به زیرساخت را رد کند
