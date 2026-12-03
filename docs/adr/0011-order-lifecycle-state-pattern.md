# ADR-0011: مدل‌سازی چرخه عمر سفارش با State Pattern

**وضعیت:** Accepted
**تاریخ:** 2026-11-20 (بازسازی‌شده در 2026-11-29)
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
سفارش وضعیت‌های متعدد دارد (`OrderStatus`: Pending، StockReserved، AwaitingPayment، PaymentSuccess/Failed، StockFailed، Confirmed، Shipped، Completed، Cancelled، Rejected)
و هر عمل (افزودن قلم، تأیید، لغو، رد) فقط در بعضی وضعیت‌ها مجاز است. با اضافه شدن Saga، این قواعد بیشتر و پیچیده‌تر می‌شوند.

## تصمیم
- هر وضعیت یک کلاس `internal` مشتق از `OrderState` است (`PendingOrderState`، `ConfirmedOrderState`…).
- کلاس پایه برای هر عمل (`AddItem`، `Confirm`، `Cancel`، `Reject`) پیش‌فرض `DomainException` پرتاب می‌کند. هر State فقط عمل‌های مجاز خودش را Override می‌کند.
- متدهای عمومی `Order` کار را به `_state` می‌سپارند. انتقال با `Order.SetState` انجام می‌شود که **هم `_state` و هم `Status` را** به‌روز می‌کند.
  Domain event فقط وقتی ثبت می‌شود که وضعیت واقعاً تغییر کرده باشد.
- در دیتابیس فقط `Status` (رشته) ذخیره می‌شود. پس از بارگذاری، Repository با `Order.RestoreState(Status)` شیء State را بازسازی می‌کند.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **State Pattern (انتخاب‌شده)** | متوسط | قواعد هر وضعیت یک جا؛ وضعیت جدید = کلاس جدید | کلاس‌های زیاد؛ بازسازی State بعد از بارگذاری لازم است |
| `switch`/`if` روی `Status` در هر متد | کم | ساده برای چند وضعیت | با رشد وضعیت‌ها قواعد پخش و تکراری می‌شوند |
| کتابخانه State machine (مثلاً Stateless) | کم–متوسط | جدول انتقال صریح و قابل نمایش | وابستگی بیرونی در Domain (نقض [ADR-0003](0003-clean-architecture-layering.md)) |

## پیامدها
- **آسان‌تر:** هر انتقال مجاز/غیرمجاز با تست واحد پوشش داده شده (۸ تست در `OrderTests`). رفتار جدید = متد virtual در `OrderState` + Override در Stateهای مجاز.
- **سخت‌تر:** فراموش کردن `RestoreState` بعد از بارگذاری یعنی رفتار Pending روی سفارش غیر-Pending. فعلاً فقط `OrderRepository.GetByIdAsync` آن را صدا می‌زند.
  درس گرفته‌شده: نسخه اول `SetState` فقط `_state` را تغییر می‌داد و `Status` ثابت می‌ماند.
- **بازبینی:** وضعیت‌های `StockReserved`، `AwaitingPayment`، `PaymentSuccess`، `PaymentFailed` و `StockFailed` **کلاس State ندارند** و `RestoreState` برایشان خطا می‌دهد.
  باید قبل از اینکه Saga این وضعیت‌ها را بنویسد اضافه شوند. انتقال `Shipped`/`Completed` هم هنوز هیچ عملی ندارد.

## اقدامات
- [x] Stateهای Pending، Confirmed، Cancelled، Rejected، Shipped، Completed و تست انتقال‌ها
- [ ] Stateهای مربوط به Saga (رزرو موجودی و پرداخت) همراه با ADR Saga
- [ ] (اختیاری) بازسازی خودکار State با EF materialization interceptor به‌جای صدا زدن دستی در Repository
