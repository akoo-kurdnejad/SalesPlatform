# ADR-0010: Autofac به‌عنوان DI Container

**وضعیت:** Accepted
**تاریخ:** 2026-11-20 (بازسازی‌شده در 2026-11-29)
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
CQRS ([ADR-0006](0006-cqrs-command-query-handlers.md)) یعنی تعداد زیادی Handler که باید خودکار ثبت شوند، و Cross-cutting concernهایی (Validation، بعداً Logging و Transaction) که باید **دور** Handlerها پیچیده شوند.
`Framework.Application` شامل `AutofacCommandBus` است، پس Bus خودش Autofac را فرض می‌کند.

## تصمیم
- Host از `AutofacServiceProviderFactory` استفاده می‌کند. هر لایه یک `Autofac.Module` دارد:
  - `OrderingApplicationModule`: اسکن Assembly برای `IValidator<>` و `ICommandHandler<,>`، به‌علاوه `RegisterGenericDecorator(ValidationCommandHandlerDecorator<,>)`.
  - `OrderingPersistenceModule`: ثبت `UnitOfWork` و `OrderRepository`.
- ثبت‌های استاندارد Microsoft (`AddDbContext`، Health check، `TimeProvider`) همچنان با `IServiceCollection` انجام می‌شود و Autofac آن‌ها را جذب می‌کند.
- طول عمر سرویس‌های وابسته به دیتابیس `InstancePerLifetimeScope` (معادل Scoped هر درخواست) است.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **Autofac (انتخاب‌شده)** | متوسط | Open-generic decorator و اسکن Assembly داخلی؛ Module برای هر لایه؛ با `AutofacCommandBus` هماهنگ | وابستگی اضافه؛ دو سبک ثبت در کنار هم |
| DI پیش‌فرض Microsoft + Scrutor | کم | یک Container؛ Scrutor اسکن و Decorate دارد | Decorator برای Open generic محدودتر؛ Bus موجود Framework به Autofac وابسته است |
| فقط DI پیش‌فرض با ثبت دستی | کم | بدون وابستگی | هر Handler و Decorator دستی ثبت می‌شود و با رشد پروژه خطاپذیر است |

## پیامدها
- **آسان‌تر:** Handler جدید بدون ثبت دستی پیدا می‌شود؛ Cross-cutting با یک Decorator به همه Handlerها اضافه می‌شود.
- **سخت‌تر:** خطای ثبت ناقص فقط در زمان Resolve دیده می‌شود. این قبلاً دو بار رخ داد: Interceptor ثبت‌نشده و `TimeProvider` ثبت‌نشده.
  پوشش: `Ordering.WebApi.Tests/CompositionRootTests` با Host واقعی، بدون دیتابیس.
- **بازبینی:** Framework هم یک `OrderingApplicationModule` (با ثبت `ICommandBus`) دارد. دو Module هم‌نام باعث سردرگمی و ثبت تکراری می‌شوند و باید یکی شوند ([ADR-0005](0005-in-house-framework-as-shared-kernel.md)).

## اقدامات
- [x] Moduleهای Application و Persistence و Decorator اعتبارسنجی
- [x] تست Composition Root
- [ ] ثبت `ICommandBus` / `IQueryBus` و حل تداخل نام Module با Framework
