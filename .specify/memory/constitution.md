# SalesPlatform Constitution

این سند فقط اصول **غیرقابل‌مذاکره** است. جزئیات و دلیل هر اصل در ADR مربوط (`docs/adr/`) و راهنمای کار روزمره
در `CLAUDE.md` است؛ این سند آن‌ها را تکرار نمی‌کند. در تعارض، این سند و ADRهای Accepted مقدم‌اند.

## Core Principles

### I. Clean Architecture و جهت وابستگی
وابستگی هر سرویس فقط به سمت داخل است: WebApi → DataAccess → ApplicationService → Domain.
Domain به هیچ لایه بیرونی و هیچ کتابخانه زیرساختی (EF، Autofac، ASP.NET) ارجاع نمی‌دهد.
جزئیات: [ADR-0003](../../docs/adr/0003-clean-architecture-layering.md).

### II. DDD تاکتیکی و مرز DTO
Invariantها داخل Aggregate حفظ می‌شوند (سازنده خصوصی + Factory، Value Object، شناسه قوی).
ارجاع بین Aggregateها فقط با ID است. DTOهای API و Application **هرگز** وارد Domain نمی‌شوند؛ Mapping در Handler است.
جزئیات: [ADR-0004](../../docs/adr/0004-ddd-tactical-patterns.md)، [ADR-0007](../../docs/adr/0007-dtos-never-enter-domain.md).

### III. CQRS
تغییر وضعیت فقط با Command و Handler از مسیر `ICommandBus`، که اعتبارسنجی را اجرا می‌کند.
خواندن با Query است و Aggregate را برای نمایش بارگذاری نمی‌کند. Cross-cutting فقط با Decorator.
جزئیات: [ADR-0006](../../docs/adr/0006-cqrs-command-query-handlers.md).

### IV. دیتابیس جدا برای هر سرویس و Outbox
هر سرویس دیتابیس خودش را دارد و هیچ سرویسی به دیتابیس سرویس دیگر دسترسی ندارد.
رویدادی که سرویس دیگر باید ببیند فقط از طریق Outbox، در همان تراکنش داده، ثبت می‌شود؛ Publish مستقیم پس از
ذخیره ممنوع است. Consumerها Idempotent هستند (Inbox).
جزئیات: [ADR-0008](../../docs/adr/0008-postgresql-efcore-database-per-service.md)، [ADR-0009](../../docs/adr/0009-transactional-outbox-inbox.md).

### V. Framework به‌عنوان Shared Kernel کوچک
`src/Framework` در همین ریپو است و با `ProjectReference` مصرف می‌شود. فقط Abstraction و کلاس پایه بدون دانش
از هیچ Bounded Context وارد آن می‌شود. هیچ سرویسی نسخه موازی از مفاهیم Framework نمی‌سازد.
Framework به هیچ سرویسی وابسته نیست.
جزئیات: [ADR-0012](../../docs/adr/0012-framework-monorepo-project-reference.md).

### VI. ADR قبل از پیاده‌سازی
هر تصمیم معماری جدید (فناوری، الگو، مرز سرویس، قرارداد بین سرویس‌ها) **قبل** از پیاده‌سازی یک ADR می‌گیرد.
تغییر تصمیم یعنی ADR جدید که قبلی را Supersede کند، یا Amendment اگر فقط جزئیات پیاده‌سازی عوض شود.
Plan یک Feature که تصمیم معماری بدون ADR دارد، مردود است.
جزئیات: [ADR-0001](../../docs/adr/0001-record-architecture-decisions.md)، قواعد در [docs/adr/README.md](../../docs/adr/README.md).

## کیفیت و امنیت

- **هر رفتار با تست:** رفتار جدید یا تغییرکرده بدون تستی که شکست آن رفتار را نشان دهد، تمام‌شده نیست.
- **رفتار وابسته به دیتابیس** (Mapping، Owned type، Concurrency، Constraint، Migration) فقط با تست Integration روی
  PostgreSQL واقعی (Testcontainers) اثبات می‌شود. InMemory provider برای این کار ممنوع است.
- **Architecture tests** (لایه‌ها و قواعد Framework) همیشه سبز می‌مانند. قاعده‌ای که شکست می‌خورد با اصلاح کد رفع
  می‌شود، نه با تضعیف قاعده؛ هر قاعده یک Self-test دارد.
- **Build و تست** کل Solution (با Docker) قبل از هر Merge سبز است، در CI هم.
- **قیمت و داده‌های حساس** از کلاینت پذیرفته نمی‌شوند، مگر Endpoint صراحتاً «داخلی» علامت خورده و این در Spec و
  OpenAPI ثبت شده باشد.
- **Secret** (رمز، Connection string با رمز، Token) هرگز در ریپو، تاریخچه git، لاگ یا Spec نمی‌آید؛ جای آن
  user-secrets یا متغیر محیطی است.

## روال کار

- **Git:** قواعد بخش Git workflow در `CLAUDE.md` لازم‌الاجراست:
  - هر Task روی Branch جدا از `master` به‌روز انجام می‌شود.
  - Commit، Push و Merge فقط با درخواست صریح مالک پروژه.
  - **هیچ Attribution ابزار** در پیام Commit، Merge، Tag یا PR نمی‌آید.
- **زبان:** Spec، Plan، Tasks و ADR فارسی‌اند. کد، شناسه‌ها، پیام Commit و پیام `DomainException` انگلیسی‌اند.
  پیام‌های اعتبارسنجی که به کاربر نمایش داده می‌شوند، فارسی‌اند.
- **Spec در برابر Plan:** Spec فقط «چه» و «چرا» (رفتار و معیار پذیرش) را می‌گوید. «چطور» در Plan و ADR است.

## Governance

- این Constitution بر Spec، Plan و Tasks مقدم است. Gate بخش «Constitution Check» در Plan و `/speckit-analyze` انطباق
  را قبل از `/speckit-implement` بررسی می‌کنند. تخلف یا باید رفع شود یا با دلیل در Plan ثبت و تأیید شود.
- **Amendment:** فقط با تأیید مالک پروژه، در یک تغییر جدا. اصلی که یک تصمیم معماری را عوض می‌کند، ابتدا ADR می‌گیرد.
- **نسخه‌گذاری (SemVer):**
  - MAJOR: حذف یا بازتعریف یک اصل.
  - MINOR: اصل یا بخش جدید، یا گسترش محسوس.
  - PATCH: شفاف‌سازی و اصلاح متن.
- راهنمای کار روزمره و دستورها در `CLAUDE.md` است. اگر با این سند تعارض داشت، `CLAUDE.md` اصلاح می‌شود.

**Version**: 1.0.0 | **Ratified**: 2026-12-04 | **Last Amended**: 2026-12-04
