# ADR-0012: ادغام Framework در Monorepo با ProjectReference

**وضعیت:** Accepted — جایگزین [ADR-0005](0005-in-house-framework-as-shared-kernel.md) (Supersedes ADR-0005)
**تاریخ:** 2026-12-04
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
[ADR-0005](0005-in-house-framework-as-shared-kernel.md) مفاهیم پایه (Shared Kernel) را در ریپوی جداگانه **Framework** نگه می‌داشت.
SalesPlatform آن را به‌صورت پکیج NuGet نسخه `1.0.0` از پوشه `nuget-local/` مصرف می‌کرد. در عمل این مدل چند مشکل داشت:

- **نسخه‌بندی مستقل سودی نداشت.** همه سرویس‌ها در یک ریپو و یک Solution هستند و همیشه با هم Build و Deploy می‌شوند. هیچ مصرف‌کننده‌ای نسخه قدیمی Framework را لازم ندارد.
- **چرخه تغییر کند و خطاپذیر بود.** هر تغییر Framework یعنی Pack ← کپی در `nuget-local/` ← افزایش نسخه ← Restore.
  - با همان `1.0.0`، Cache محلی NuGet نسخه قدیمی را نگه می‌داشت و تغییر بی‌صدا به SalesPlatform نمی‌رسید.
  - پکیج حتی از Working tree Commit‌نشده ساخته شده بود (شناسه Commit داخل DLL با تاریخچه نمی‌خواند).
- **واگرایی واقعی رخ داد.** `ValidationCommandHandlerDecorator` و `IUnitOfWork` هم در Framework و هم در Ordering ساخته شدند، با امضاهای متفاوت (`CommitAsync` در برابر `SaveChangesAsync`).
  - ماژول Autofac فریم‌ورک نام `OrderingApplicationModule` داشت: نام یک Bounded Context داخل Shared Kernel.
- **کد Framework دیده نمی‌شد.** Debug، Go-to-definition و Review روی یک DLL بسته انجام می‌شد، نه روی کد.

## تصمیم
- Framework داخل همین ریپو در `src/Framework/` (تست‌ها در `tests/Framework/`) قرار می‌گیرد.
  - با `git subtree add` و **تاریخچه کامل** وارد شد. Commitهای ریپوی قدیمی با همان SHA در تاریخچه SalesPlatform هستند.
- سرویس‌ها Framework را با **`ProjectReference`** مصرف می‌کنند. `nuget-local/`، منبع آن در `nuget.config` و نسخه پکیج‌های Framework حذف شدند.
- Framework سخت‌گیرانه‌تر از کد سرویس Build می‌شود:
  - `src/Framework/Directory.Build.props` تنظیمات ریشه را Import می‌کند و `TreatWarningsAsErrors`، `AnalysisLevel=latest-recommended` و XML docs را اضافه می‌کند.
  - `src/Framework/.editorconfig`: CA2007 روشن.
  - `IsPackable=true` می‌ماند، تا اگر روزی مصرف‌کننده بیرونی پیدا شد، Pack ممکن باشد.
- تکرار حذف شد:
  - Ordering از `ValidationCommandHandlerDecorator` و `IUnitOfWork` (`CommitAsync`) فریم‌ورک استفاده می‌کند.
  - `OrderingApplicationModule` فریم‌ورک به **`CqrsModule`** تغییر نام داد. ماژول Ordering فقط آن را ثبت می‌کند و ثبت‌های مخصوص Ordering را نگه می‌دارد.
- قواعد Framework با Architecture tests (`tests/Framework/Framework.ArchitectureTests`) اجرا می‌شوند. هر قاعده یک Self-test دارد:
  - Framework به هیچ پروژه `src/Services` وابسته نیست. تستی هم تضمین می‌کند هر پروژه جدید زیر `src/Services` تحت پوشش این قاعده باشد.
  - Framework.Domain به Autofac، FluentValidation و EF Core وابسته نیست.
  - هیچ نوعی در Framework نام یک Bounded Context ندارد.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **Monorepo + ProjectReference (انتخاب‌شده)** | کم | یک تغییر = یک Build؛ بدون Pack و Cache؛ کد Framework قابل Debug و Review؛ Refactor سرتاسری با کامپایلر؛ تکرار و واگرایی دیده و حذف می‌شود | مرز Framework با سرویس‌ها فقط با Architecture tests و Review حفظ می‌شود، نه با مرز ریپو؛ نسخه‌بندی مستقل Framework از دست می‌رود |
| ماندن روی NuGet (ریپوی جدا، وضع ADR-0005) | متوسط | نسخه‌بندی صریح؛ امکان مصرف در ریپوهای دیگر | همه مشکلات بخش «زمینه»؛ مصرف‌کننده دیگری وجود ندارد که این هزینه را توجیه کند |
| Monorepo با مصرف NuGet (Framework در همین ریپو، اما Pack و مصرف از Feed محلی) | زیاد | کد کنار هم؛ مرز پکیج حفظ می‌شود | هر دو هزینه با هم: چرخه Pack و Cache باقی می‌ماند، در حالی که کد Framework در همان ریپوست؛ دو مسیر Build که باید هم‌خوان بمانند |

## تحلیل Trade-off
مرز فیزیکی (ریپو و پکیج) جلوی نشت وابستگی را می‌گرفت، اما هزینه‌اش را هر روز با چرخه Pack، مشکل Cache و واگرایی کد می‌پرداختیم، بدون اینکه مصرف‌کننده دومی وجود داشته باشد.
در Monorepo همان مرز با **قواعد اجراشدنی در CI** حفظ می‌شود: Architecture tests و Build سخت‌گیرانه‌تر.
اگر روزی Framework مصرف‌کننده بیرونی پیدا کرد، `IsPackable=true` و `PackageId`ها هنوز سر جایشان هستند و انتشار پکیج از همین ریپو ممکن است.

## پیامدها
- **آسان‌تر:**
  - تغییر Framework و کدی که از آن استفاده می‌کند در یک Commit و یک Build؛ CI هر دو را با هم تست می‌کند.
  - تکرار سریع دیده می‌شود، چون یک جستجو در یک ریپو کافی است.
  - `ICommandBus` حالا از Container واقعی Resolve می‌شود و پیش‌نیاز Endpointها (فاز 1 / T3) است.
- **سخت‌تر / ریسک:**
  - **رشد Shared Kernel.** وقتی Framework دم دست است، وسوسه افزودن کد مخصوص یک سرویس به آن بیشتر می‌شود.
  - کنترل: Architecture tests (وابستگی به سرویس‌ها و نام Bounded Contextها)، Build سخت‌گیرانه‌تر، و این قاعده در Review: فقط Abstraction و کلاس پایه وارد Framework می‌شود.
- **تغییر کوچک رفتار (بدون اثر مشاهده‌پذیر فعلی):**
  - Decorator فریم‌ورک Validatorها را به‌ترتیب اجرا می‌کند، نه موازی. Ordering برای هر Command فقط یک Validator دارد، پس نتیجه یکسان است.
  - `CqrsModule` Handlerهای `ICommandHandler<>` (بدون خروجی) را هم ثبت می‌کند.
- **ارجاع‌های قدیمی:** ADR-0006 و ADR-0010 از Decorator و ماژول Ordering نام می‌برند. تصمیم آن‌ها (CQRS با Decorator، Autofac) برقرار است و فقط محل پیاده‌سازی به Framework رفته است.
- **ریپوی قدیمی Framework** در GitHub دیگر منبع حقیقت نیست. پیشنهاد: Archive، با لینک به `src/Framework` در SalesPlatform.

## اقدامات
- [x] `git subtree add` با تاریخچه کامل؛ انتقال به `src/Framework` و `tests/Framework`
- [x] `ProjectReference`، حذف `nuget-local/` و منبع NuGet محلی
- [x] `src/Framework/Directory.Build.props` و `.editorconfig` سخت‌گیرانه‌تر
- [x] حذف تکرار: Decorator، `IUnitOfWork`، `CqrsModule`؛ `ICommandBus` در Container
- [x] Architecture tests فریم‌ورک با Self-test
- [ ] **Follow-up:** جداکردن `AutofacCommandBus` و `CqrsModule` به پروژه `Framework.Autofac`، تا Framework.Application بدون وابستگی به Autofac بماند (Backlog فاز 1)
- [ ] Archive ریپوی قدیمی Framework در GitHub با لینک به SalesPlatform
