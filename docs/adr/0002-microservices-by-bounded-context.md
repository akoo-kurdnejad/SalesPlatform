# ADR-0002: معماری Microservices بر اساس Bounded Context

**وضعیت:** Accepted
**تاریخ:** 2026-11-20 (بازسازی‌شده در 2026-11-29)
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
هدف اصلی پروژه **یادگیری عملی** DDD، Microservices، ارتباط بین سرویس‌ها (REST، gRPC، RabbitMQ)، Saga و Eventual Consistency است.
دامنه یک فروشگاه اینترنتی است که به‌طور طبیعی به چند زیردامنه با مدل و زبان متفاوت تقسیم می‌شود
(مثلاً «Product» در Catalog با «OrderItem» در Ordering و «StockItem» در Inventory یکی نیست).

## تصمیم
سیستم به سرویس‌های مستقل تقسیم می‌شود؛ **هر Bounded Context یک سرویس** با مدل، دیتابیس و Deploy جداگانه:

`Catalog` · `Pricing` · `Basket` · `Ordering` · `Inventory` · `Payment` · `Fulfillment` · `Notification` · `Customer` · `Identity`

ساختار ریپو: `src/Services/<Context>/...` و `tests/Services/<Context>/...` (یک Monorepo).
سرویس‌ها یکی‌یکی ساخته می‌شوند؛ اولین سرویس **Ordering** است چون هسته فرایند فروش و محل اصلی Saga است.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **Microservices بر اساس BC (انتخاب‌شده)** | زیاد | همه اهداف یادگیری (Messaging، Saga، Gateway، Eventual Consistency) واقعاً لازم می‌شوند؛ مرز مدل‌ها شفاف | زیرساخت و عملیات سنگین؛ Debug توزیع‌شده؛ تراکنش بین سرویس ممکن نیست |
| Modular Monolith | متوسط | ساده‌تر، یک Deploy، تراکنش محلی | Saga/Broker/Gateway عملاً تمرین نمی‌شوند — هدف پروژه را برآورده نمی‌کند |
| Monolith لایه‌ای | کم | سریع‌ترین شروع | مرز BCها محو می‌شود؛ با هدف DDD در تضاد است |

## تحلیل Trade-off
در یک محصول واقعی با یک توسعه‌دهنده، Modular Monolith انتخاب منطقی‌تری بود. اینجا **پیچیدگی عمداً پذیرفته می‌شود** چون خودِ آن پیچیدگی موضوع یادگیری است.
برای کنترل هزینه: سرویس‌ها به‌ترتیب ساخته می‌شوند و هر سرویس تا رسیدن به وضعیت پایدار جلو می‌رود.

## پیامدها
- **آسان‌تر:** هر سرویس مستقل توسعه، تست و مقیاس داده می‌شود؛ اصول DDD در مرزها اجباری می‌شوند.
- **سخت‌تر:** هیچ تراکنش مشترکی بین سرویس‌ها نیست → Outbox/Inbox ([ADR-0009](0009-transactional-outbox-inbox.md)) و Saga لازم است؛ نیاز به Broker، Gateway، Observability.
- **بازبینی:** مرز BCها (مثلاً ادغام Pricing در Catalog، یا Customer در Identity) پس از ساخت چند سرویس دوباره ارزیابی شود.

## اقدامات
- [x] سرویس Ordering (Domain، Application، DataAccess، WebApi)
- [ ] ADR برای Message broker و قرارداد پیام بین سرویس‌ها
- [ ] ADR برای Saga سفارش (Ordering ↔ Inventory ↔ Payment)
