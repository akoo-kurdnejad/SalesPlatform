# ADR-0009: Transactional Outbox / Inbox برای رویدادها

**وضعیت:** Accepted (ذخیره در Outbox) · Proposed (انتشار Outbox و پردازش Inbox)
**تاریخ:** 2026-11-20 (بازسازی‌شده در 2026-11-29)
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
وقتی سفارش ثبت می‌شود، سرویس‌های دیگر (Inventory، Payment، Notification) باید باخبر شوند.
ذخیره در دیتابیس و انتشار پیام در Broker دو سیستم جدا هستند و تراکنش مشترک ندارند:
- اگر اول ذخیره و بعد Publish کنیم و Publish شکست بخورد، رویداد گم می‌شود.
- اگر اول Publish و بعد ذخیره کنیم و ذخیره شکست بخورد، رویداد دروغ منتشر شده است.

در طرف مقابل، Brokerها «حداقل یک‌بار» تحویل می‌دهند، پس Consumer پیام تکراری می‌گیرد.

## تصمیم
**Outbox (طرف تولیدکننده):**
- `OutboxDomainEventInterceptor` (یک `SaveChangesInterceptor` در EF) هنگام `SaveChanges`، Domain eventهای Aggregateهای ردیابی‌شده را
  در جدول `Ordering.OutboxMessages` در **همان تراکنش** ذخیره می‌کند و از Aggregate پاک می‌کند.
- `Id` پیام = `EventId` رویداد (کلید پایدار برای حذف تکرار در Consumer)؛ `OccurredOnUtc` = زمان رویداد؛
  `EventType` = `FullName` نوع (بدون نسخه Assembly)؛ `Payload` = JSON (camelCase) در ستون `jsonb`.
- یک Worker جداگانه (هنوز ساخته نشده) پیام‌های `ProcessedOnUtc IS NULL` را منتشر و علامت‌گذاری می‌کند (`RetryCount`، `Error`).

**Inbox (طرف مصرف‌کننده):**
- جدول `Ordering.InboxMessages` با کلید `MessageId`: قبل از پردازش پیام ورودی، اگر `MessageId` قبلاً ثبت شده باشد نادیده گرفته می‌شود (Idempotent consumer).

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **Outbox/Inbox اختصاصی با EF Interceptor (انتخاب‌شده)** | متوسط | اتمیک با داده؛ مستقل از Broker؛ الگو کامل یاد گرفته می‌شود | Worker، Retry و پاک‌سازی را خودمان می‌سازیم |
| Outbox آماده MassTransit / CAP | کم–متوسط | آماده و تست‌شده | به کتابخانه قفل می‌شود؛ هدف یادگیری کم‌رنگ می‌شود |
| Publish مستقیم بعد از SaveChanges | کم | ساده | از دست رفتن یا انتشار نادرست رویداد (مشکل Dual write) |
| Change Data Capture (Debezium) | زیاد | بدون تغییر کد | زیرساخت سنگین (Kafka Connect) |

## پیامدها
- **آسان‌تر:** Eventual consistency بین سرویس‌ها بدون تراکنش توزیع‌شده؛ پایه لازم برای Saga.
- **سخت‌تر:** تحویل «حداقل یک‌بار» است، پس **همه Consumerها باید Idempotent باشند** (Inbox). ترتیب پیام تضمین‌شده نیست.
  جدول Outbox رشد می‌کند و سیاست پاک‌سازی لازم دارد.
- **وضعیت فعلی:**
  - ذخیره در Outbox پیاده‌سازی و روی Postgres واقعی تست شده است.
  - Worker انتشار وجود ندارد و ردیف‌ها فقط جمع می‌شوند.
  - جدول Inbox ساخته شده اما هنوز استفاده نمی‌شود.

## اقدامات
- [x] Interceptor، جدول‌ها، Index `ix_outbox_messages_unprocessed`
- [ ] Background worker انتشار Outbox (بعد از ADR انتخاب Broker)
- [ ] پردازش Idempotent با Inbox در اولین Consumer
- [ ] سیاست پاک‌سازی پیام‌های پردازش‌شده
