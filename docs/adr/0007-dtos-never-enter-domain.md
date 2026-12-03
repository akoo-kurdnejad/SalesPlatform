# ADR-0007: DTOها وارد Domain نمی‌شوند

**وضعیت:** Accepted
**تاریخ:** 2026-11-20 (بازسازی‌شده در 2026-11-29)
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
شکل داده در API (قرارداد بیرونی، قابل نسخه‌بندی، Primitive) با شکل داده در Domain (Value Object، ID قوی، Invariant) فرق دارد.
اگر DTO وارد Domain شود، تغییر قرارداد API مدل Domain را می‌شکند و برعکس.

## تصمیم
جریان داده یک‌طرفه و با Mapping صریح در هر مرز است:

```text
API          Request / Response            (قرارداد HTTP/gRPC)
  ↓
Application  Command / Query / DTO / Result (مثلاً PlaceOrderCommand، PlaceOrderItemDTO)
  ↓          Handler: DTO → Value Object / ID / OrderItemInput
Domain       Entity / ValueObject / Aggregate / BusinessRule
```

- Domain هیچ نوعی از Application یا API نمی‌شناسد. برای ورودی ترکیبی، Domain نوع خودش را تعریف می‌کند (`OrderItemInput` با `ProductId`، `Money`، `Quantity`).
- Mapping در Handler انجام می‌شود (فعلاً دستی، بدون AutoMapper).
- خروجی Query مستقیم به DTO Map می‌شود، نه Entity.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **Mapping صریح دستی (انتخاب‌شده)** | متوسط | مرزها شفاف؛ خطای Mapping در کامپایل؛ بدون جادو | کد Mapping تکراری |
| AutoMapper / Mapster | کم | کد کمتر | Mapping به Value Object و Factory method مشکل‌دار است؛ خطا در زمان اجرا |
| استفاده مستقیم Entity در API | خیلی کم | سریع | API به Domain قفل می‌شود؛ Invariantها با Model binding دور زده می‌شوند |

## پیامدها
- **آسان‌تر:** تغییر قرارداد API بدون دست زدن به Domain؛ Domain فقط داده معتبر می‌بیند.
- **سخت‌تر:** هر Feature سه شکل داده و دو Mapping دارد.
- **بازبینی:** اگر حجم Mapping زیاد شد، Source generator (مثلاً Mapperly) فقط برای لایه API ← Application بررسی شود.

## اقدامات
- [x] `PlaceOrderCommandHandler` با Mapping دستی به `OrderItemInput` و Value Objectها
- [ ] Request/Response جدا در WebApi هنگام ساخت Endpoint (Command مستقیم به‌عنوان Body استفاده نشود)
