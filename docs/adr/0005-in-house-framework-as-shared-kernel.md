# ADR-0005: Framework اختصاصی به‌عنوان Shared Kernel (پکیج NuGet)

**وضعیت:** Superseded by [ADR-0012](0012-framework-monorepo-project-reference.md) (2026-12-04): Framework داخل همین ریپو و با ProjectReference مصرف می‌شود. متن زیر وضعیت قبل از آن تصمیم است.
**تاریخ:** 2026-11-20 (بازسازی‌شده در 2026-11-29)
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
همه سرویس‌ها به مفاهیم پایه یکسان نیاز دارند: `Entity`، `AggregateRoot`، `ValueObject`، `DomainEvent`، `ICommand`/`IQuery`، Bus و Handler.
تکرار این‌ها در ده سرویس یعنی ده نسخه کمی‌متفاوت. Checkpoint صریحاً می‌گوید: «مفاهیم پایه Framework دوباره ساخته نمی‌شوند.»

## تصمیم
مفاهیم پایه در ریپوی جداگانه **Framework** (`D:\Framework\Framework`، `github.com/akoo-kurdnejad/Framework`) نگهداری و به‌صورت **پکیج NuGet** مصرف می‌شوند:

| پکیج | محتوا |
|---|---|
| `FrameworkDomainLibrary` (`Framework.Domain`) | `Entity<TId>`، `AggregateRoot<TId>`، `IAggregateRoot`، `ValueObject`، `Id<T>`، `IDomainEvent`/`DomainEvent`، `IBusinessRule`، `BusinessRuleGuard`، `BusinessRuleValidationException`، `DomainException` |
| `FrameworkApplicationLibrary` (`Framework.Application`) | `ICommand(<T>)`، `ICommandHandler`، `ICommandBus` (+`AutofacCommandBus`)، `IQuery<T>`، `IQueryHandler`، `IQueryBus`، `IDomainEventHandler`، `IDomainEventDispatcher` |
| `Framework.Core`، `Framework.Messaging.Abstractions` | رزرو برای آینده (فعلاً خالی) |

در SalesPlatform، پکیج‌ها در `nuget-local/` قرار می‌گیرند و `nuget.config` با Package Source Mapping آن‌ها را فقط از همین منبع می‌خواند (Restore روی هر سیستم و CI کار می‌کند).

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **ریپوی جدا + پکیج NuGet (انتخاب‌شده)** | متوسط | نسخه‌بندی صریح؛ هر سرویس مستقل ارتقا می‌دهد؛ مثل کتابخانه واقعی | چرخه تغییر کند (Pack ← کپی ← افزایش نسخه)؛ Debug داخل Framework سخت‌تر |
| ProjectReference به سورس Framework | کم | تغییر فوری؛ Debug راحت | همه سرویس‌ها به یک نسخه قفل می‌شوند؛ ریپوها به مسیر دیسک وابسته می‌شوند |
| کپی کد پایه در هر سرویس | کم | استقلال کامل | تکرار و واگرایی — دقیقاً چیزی که Checkpoint رد کرده |

## تحلیل Trade-off
Shared Kernel باید **کوچک و پایدار** بماند؛ هر چیزی که در آن قرار می‌گیرد همه سرویس‌ها را به هم وابسته می‌کند.
فقط Abstraction و کلاس پایه وارد Framework می‌شود؛ منطق کسب‌وکار یا نام‌های مخصوص یک سرویس نه.

## پیامدها
- **آسان‌تر:** سرویس جدید با همان پایه شروع می‌شود؛ قراردادهای CQRS یکسان است.
- **سخت‌تر:** هر تغییر در Framework نیاز به **نسخه جدید** دارد — با نسخه ثابت `1.0.0`، Cache محلی NuGet نسخه قدیمی را نگه می‌دارد و تغییر به SalesPlatform نمی‌رسد.
- **بازبینی (مشکلات فعلی):**
  - Framework کلاسی به نام `OrderingApplicationModule` دارد — نامی مخصوص یک سرویس در کتابخانه مشترک.
  - `ValidationCommandHandlerDecorator` و `IUnitOfWork` در SalesPlatform تعریف شده‌اند، در حالی که آخرین commit Framework ادعای اضافه کردن آن‌ها را دارد. باید روشن شود جایشان کجاست.

## اقدامات
- [x] Vendoring پکیج‌ها در `nuget-local/` + `nuget.config`
- [ ] اسکریپت انتشار: افزایش نسخه ← Pack ← کپی به `nuget-local/` ← به‌روزرسانی `Directory.Packages.props`
- [ ] تغییر نام `OrderingApplicationModule` در Framework به نامی عمومی
- [ ] تصمیم درباره انتقال Decorator اعتبارسنجی و `IUnitOfWork` به Framework
