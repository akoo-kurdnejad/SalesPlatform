# ADR-0004: الگوهای تاکتیکی DDD در لایه Domain

**وضعیت:** Accepted
**تاریخ:** 2026-11-20 (بازسازی‌شده در 2026-11-29)
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
قوانین کسب‌وکار سفارش (حداقل یک قلم، یک ارز واحد، مبلغ منفی ممنوع، ادغام اقلام تکراری، انتقال‌های مجاز وضعیت) باید همیشه برقرار باشند،
از هر مسیری که داده وارد شود (API، Consumer پیام، Job).

## تصمیم
مدل Domain با الگوهای تاکتیکی DDD و بر پایه کلاس‌های `Framework.Domain` ساخته می‌شود:

- **Aggregate Root** (`Order : AggregateRoot<OrderId>`): تنها نقطه ورود تغییر؛ `OrderItem` فقط از طریق `Order` ساخته/تغییر می‌کند (`internal`).
- **Factory method**: سازنده‌ها `private`؛ ایجاد فقط با `Order.Create(...)` که همه Invariantها را چک می‌کند. یک سازنده `private` بدون پارامتر فقط برای EF.
- **Value Object** (`Money`، `Quantity`، `Address`): تغییرناپذیر، برابری بر اساس مقدار (`GetEqualityComponents`)، اعتبارسنجی در `Create`.
- **Strongly-typed ID** (`OrderId`، `CustomerId`، `ProductId`… : `Id<Guid>`): جلوگیری از جابه‌جا دادن شناسه‌ها.
- **Domain Event** (`OrderPlaced/Confirmed/Cancelled/Rejected`): با `RaiseDomainEvent` ثبت و از طریق Outbox منتشر می‌شوند.
- **خطا**: نقض Invariant ← `DomainException` (پیام انگلیسی). خطای ورودی کاربر قبل از Domain در Validator گرفته می‌شود (پیام فارسی).
- **ارجاع بین Aggregateها فقط با ID** (`CustomerId`، `ProductId`) — نه Navigation.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **Rich Domain Model (انتخاب‌شده)** | متوسط | Invariantها یک جا و همیشه برقرار؛ تست واحد ساده | Mapping با EF دقت می‌خواهد (Owned type، Converter، Backing field) |
| Anemic Model + Service | کم | ساده با EF | قوانین در Serviceها پخش و تکرار می‌شوند — با هدف DDD در تضاد |
| Primitive ID (`Guid`) | کم | Mapping ساده | خطای جابه‌جایی شناسه در کامپایل گرفته نمی‌شود |

## پیامدها
- **آسان‌تر:** ۲۸ تست Domain بدون دیتابیس؛ هر مسیر ورودی همان قوانین را رعایت می‌کند.
- **سخت‌تر:** EF Mapping پیچیده‌تر است. درس‌های گرفته‌شده:
  - یک نمونه Value Object نباید در دو Owned navigation استفاده شود (`Address.Copy()` در `Order.Create`).
  - `Ordering.Domain` با `<Nullable>annotations</Nullable>` کامپایل می‌شود و EF از Annotationها برای nullability ستون‌ها استفاده می‌کند.
- **بازبینی:** `SequenceNumber` در `AggregateRoot` (Framework) ذخیره نمی‌شود و پس از بارگذاری از صفر شروع می‌شود — قبل از اتکا به ترتیب رویدادها باید Map شود. `IBusinessRule`/`BusinessRuleGuard` هنوز استفاده نشده‌اند (پوشه `BusinessRules` خالی است).

## اقدامات
- [x] Aggregate `Order` با Value Objectها و Domain Eventها
- [ ] تصمیم: قوانین فعلی (`EnsureSingleCurrency`…) به `IBusinessRule` منتقل شوند یا نه
- [ ] Map کردن `SequenceNumber` / `Version` برای ترتیب رویداد و Optimistic concurrency
