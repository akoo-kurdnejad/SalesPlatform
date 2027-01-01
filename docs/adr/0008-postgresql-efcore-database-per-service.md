# ADR-0008: PostgreSQL + EF Core، دیتابیس جدا برای هر سرویس

**وضعیت:** Accepted + [Amendment 1](#amendment-1-2027-01-01-اجرای-migration-در-development-فقط-با-دستور-مالک) (2027-01-01: اجرای Migration در Development فقط با دستور مالک)
**تاریخ:** 2026-11-20 (بازسازی‌شده در 2026-11-29)
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
سرویس‌ها نباید از طریق دیتابیس به هم وابسته شوند (Microservices، [ADR-0002](0002-microservices-by-bounded-context.md)).
Ordering به تراکنش، داده ساختاریافته، و ذخیره JSON (برای Outbox) نیاز دارد. Tech stack اعلام‌شده: .NET 10، EF Core 10 (Npgsql)، PostgreSQL در Docker.

## تصمیم
- هر سرویس **دیتابیس خودش** را دارد (Ordering ← `Ordering_DB`) و هیچ سرویسی به دیتابیس دیگری دسترسی مستقیم ندارد.
- Ordering از **PostgreSQL** با **EF Core 10 + Npgsql** استفاده می‌کند.
- قراردادها:
  - Schema به نام Context (`"Ordering"`)، شامل جدول تاریخچه Migration.
  - پول `numeric(18,2)`، زمان `timestamp with time zone` (`DateTimeOffset`)، Payload پیام‌ها `jsonb`.
  - Value Objectها به‌صورت Owned type و ستون‌هایشان `NOT NULL`؛ IDهای قوی با Value converter.
  - Migrationها در پروژه DataAccess؛ در محیط Development هنگام Startup اجرا می‌شوند (`DatabaseOptions:ApplyMigrationsOnStartup`)، در بقیه محیط‌ها خیر.
  - Connection string بدون رمز در `appsettings`؛ رمز در User-secrets (توسعه) یا متغیر محیطی.
  - `EnableRetryOnFailure` برای خطاهای گذرا.
- MongoDB و Redis در اهداف یادگیری هستند؛ استفاده از آن‌ها برای هر سرویس ADR جداگانه می‌گیرد.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **PostgreSQL + EF Core (انتخاب‌شده)** | متوسط | متن‌باز؛ `jsonb` برای Outbox؛ تراکنش قوی؛ Migration | Mapping مدل غنی DDD با EF دقت می‌خواهد |
| SQL Server + EF Core | متوسط | آشنا در اکوسیستم .NET | لایسنس/حجم Docker؛ JSON ضعیف‌تر از `jsonb` |
| Dapper / SQL خام | کم–متوسط | کنترل کامل و سریع | Change tracking و Mapping Aggregate دستی؛ Migration جدا |
| دیتابیس مشترک بین سرویس‌ها | کم | Join ساده | وابستگی پنهان بین سرویس‌ها — نقض اصل Microservices |

## پیامدها
- **آسان‌تر:** Schema هر سرویس مستقل تغییر می‌کند؛ Outbox در همان تراکنش ذخیره می‌شود.
- **سخت‌تر:** گزارش‌گیری بین سرویس‌ها نیاز به Read model یا API دارد؛ هر سرویس Migration خودش را مدیریت می‌کند.
- **بازبینی:** اجرای Migration در Startup فقط برای توسعه مناسب است. برای Production باید Migration bundle یا مرحله جدا در CI/CD تعریف شود.

## اقدامات
- [x] `Ordering_DB` با سه Migration (`initial`، `add_outbox_inbox`، `RequiredOwnedColumnsAndProvince`)
- [x] تست یکپارچه روی Postgres واقعی (`PostgresIntegrationTests`، با `ORDERING_TEST_CONNECTION`)
- [ ] استراتژی Migration برای Production
- [ ] Optimistic concurrency (ستون نسخه / `xmin`) روی `Orders`

## Amendment 1 (2027-01-01): اجرای Migration در Development فقط با دستور مالک

**وضعیت:** Accepted (مالک، 2026-12-31)
**تصمیم‌گیرنده:** مالک پروژه
**مرجع:** [طراحی Permissions](../harness/03-permissions-design.md)
**دامنه:** فقط بخش «در محیط Development هنگام Startup اجرا می‌شوند» از بند Migration در «تصمیم». بقیه آن بند (Migrationها در پروژه DataAccess، عدم اجرای خودکار در بقیه محیط‌ها)
و تصمیم اصلی (PostgreSQL، EF Core، دیتابیس جدا برای هر سرویس) تغییری نمی‌کنند.

### زمینه
- تغییر دیتابیس محلی سخت برمی‌گردد: `git restore` فایل Migration را برمی‌گرداند، ولی اثر آن روی دیتابیس می‌ماند.
- قاعده پروژه این است که agent دیتابیس محلی را تغییر ندهد. اما `dotnet run` در Development همه Migrationهای اعمال‌نشده را اجرا می‌کند،
  حتی Migrationی که هنوز Review نشده است. پس قاعده با یک دستور بی‌ربط نقض می‌شود.
- پرسیدن قبل از `dotnet ef database update` به‌تنهایی کافی نیست، چون این راه پنهان باز می‌ماند.

### تصمیم (جایگزین اجرای خودکار در Development)
- `DatabaseOptions:ApplyMigrationsOnStartup` در `appsettings.Development.json` هم `false` است. هیچ محیطی به‌طور پیش‌فرض هنگام Startup، Migration اجرا نمی‌کند.
- خود قابلیت و کلید تنظیم می‌مانند، تا بتوان آن را آگاهانه روشن کرد (مثلاً برای یک دیتابیس موقت).
- دیتابیس محلی با `dotnet ef database update` به‌روز می‌شود. اگر agent این دستور را بخواهد، قاعده `ask` در `.claude/settings.json` از مالک می‌پرسد.

### گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **`false` در Development، با حفظ قابلیت (انتخاب‌شده)** | خیلی کم | تغییر دیتابیس همیشه یک قدم آگاهانه است؛ رفتار همه محیط‌ها یکسان می‌شود؛ بدون تغییر کد | یک قدم دستی روی ماشین تازه و بعد از هر Migration |
| اجرای خودکار در Development (وضع قبلی) | بدون تغییر | راه‌اندازی بدون قدم اضافه | `dotnet run` دیتابیس را بی‌خبر و بدون Review تغییر می‌دهد |
| حذف کامل قابلیت از `Program.cs` | کم | راه پنهان کاملاً از بین می‌رود | راه‌اندازی دیتابیس موقت سخت‌تر می‌شود؛ تغییر کد برای چیزی که یک تنظیم حل می‌کند |
| پرسیدن (`ask`) قبل از `dotnet run` | کم | رفتار برنامه عوض نمی‌شود | سؤال زیاد برای دستوری بی‌خطر باعث تأیید بدون خواندن می‌شود؛ اجرای دستی مالک هم همچنان دیتابیس را تغییر می‌دهد |

هزینه گزینه انتخاب‌شده یک دستور اضافه است که فراموش کردن آن خطای آشکار می‌دهد. هزینه وضع قبلی، تغییری بی‌صدا بود که سخت برمی‌گشت.

### پیامدها
- **آسان‌تر:** اجرای برنامه دیگر Schema را تغییر نمی‌دهد؛ Migration قبل از رسیدن به دیتابیس محلی Review می‌شود.
- **سخت‌تر:** روی ماشین تازه و بعد از هر Migration جدید، مالک باید `dotnet ef database update` را خودش اجرا کند.
  وگرنه درخواست‌ها به‌خاطر نبود جدول یا ستون خطای 500 می‌دهند.
- **محدودیت:** کلید را هنوز می‌توان با متغیر محیطی یا user-secrets روشن کرد. هدف گرفتن اشتباه است، نه دورزدن عمدی.
- **بازبینی:** استراتژی Migration برای Production (بند «بازبینی» تصمیم اصلی) همچنان باز است.

### اعتبارسنجی
- `dotnet run` در Development هیچ Migrationی اعمال نمی‌کند (آزمایش دستی مالک، معیار 4 سند طراحی).
- تست‌های Integration به این کلید وابسته نیستند: `PostgresFixture` خودش `MigrateAsync` را صدا می‌زند.

### اقدامات
- [x] `ApplyMigrationsOnStartup: false` در `appsettings.Development.json`
- [x] قدم `dotnet ef database update` در `README.md` و اصلاح `CLAUDE.md` و skill `add-migration`
- [ ] آزمایش دستی مالک
