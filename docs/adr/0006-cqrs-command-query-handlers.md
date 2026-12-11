# ADR-0006: CQRS با Command/Query Handler و Bus

**وضعیت:** Accepted
**تاریخ:** 2026-11-20 (بازسازی‌شده در 2026-11-29)
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
عملیات نوشتن (ثبت، تأیید، لغو سفارش) قوانین Domain و تراکنش لازم دارند؛ عملیات خواندن (لیست سفارش‌ها، جزئیات) فقط داده شکل‌داده‌شده می‌خواهند و نباید Aggregate کامل بارگذاری کنند.
CQRS یکی از اهداف یادگیری صریح پروژه است.

## تصمیم
- **Command** (`ICommand` / `ICommand<TResult>`) ← یک `ICommandHandler` ← از طریق Repository و Aggregate تغییر می‌دهد ← `IUnitOfWork.SaveChangesAsync`.
  مثال: `PlaceOrderCommand` ← `PlaceOrderCommandHandler` (خروجی: `Guid` سفارش).
- **Query** (`IQuery<TResult>`) ← `IQueryHandler` ← مستقیم از دیتابیس می‌خواند و DTO برمی‌گرداند (بدون Aggregate).
- Endpointها فقط `ICommandBus.DispatchAsync` / `IQueryBus.QueryAsync` را صدا می‌زنند، نه Handler را مستقیم.
- **Cross-cutting** با Decorator روی Handler: `ValidationCommandHandlerDecorator` (FluentValidation، پیام‌های فارسی) قبل از Handler اجرا می‌شود.
- یک دیتابیس مشترک برای Read و Write (CQRS منطقی). Read model جدا (مثلاً MongoDB) تصمیم جداگانه‌ای در آینده است.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **Handler + Bus اختصاصی با Autofac (انتخاب‌شده)** | متوسط | بدون وابستگی به کتابخانه بیرونی؛ کامل قابل فهم؛ Decorator با Autofac | Pipeline (Logging، Transaction…) را خودمان می‌سازیم |
| MediatR | کم | Pipeline behavior آماده؛ رایج | وابستگی بیرونی (و تغییر لایسنس نسخه‌های جدید)؛ هدف یادگیری ساخت Bus از بین می‌رود |
| Service کلاس‌های CRUD | کم | ساده | Read و Write درهم؛ Cross-cutting تکرار می‌شود |

## پیامدها
- **آسان‌تر:** هر Use case یک کلاس کوچک و قابل تست؛ اضافه کردن Logging/Transaction به‌صورت Decorator.
- **سخت‌تر:** فایل‌های بیشتر به ازای هر Feature؛ Bus و ثبت آن باید درست سیم‌کشی شود.
- **وضعیت فعلی:** `ICommandBus` هنوز در Composition Root ثبت نشده و Endpoint وجود ندارد. هیچ Query پیاده‌سازی نشده است.
  `ValidationException` و `DomainException` هنوز به پاسخ HTTP مناسب (ProblemDetails / 400) تبدیل نمی‌شوند.

## اقدامات
- [x] `PlaceOrderCommand` + Handler + Validator + Decorator
- [x] ثبت `ICommandBus` (`AutofacCommandBus`) و ساخت `POST /api/orders`
- [x] نگاشت `ValidationException` ← 400 و `DomainException` ← 409/422 با ProblemDetails (طبق [ADR-0017](0017-api-error-contract-problem-details.md): Domain → 422، Concurrency → 409)
- [ ] اولین Query (`GetOrderById`) و `IQueryBus`
