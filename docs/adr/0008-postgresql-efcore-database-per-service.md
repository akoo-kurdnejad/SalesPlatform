# ADR-0008: PostgreSQL + EF Core، دیتابیس جدا برای هر سرویس

**وضعیت:** Accepted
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
