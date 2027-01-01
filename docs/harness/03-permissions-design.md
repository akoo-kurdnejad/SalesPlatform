# 03: Permissions (پرسیدن قبل از کارهای سخت‌برگشت)

- **وضعیت:** تصمیم‌های مالک: `ask` برای Commit، Push و Merge (2027-01-01) و برای Migration محلی (2026-12-31). بند «دورریختن کار Commit‌نشده» پیشنهاد است و با تأیید همین سند قطعی می‌شود.
- **Branch:** `chore/harness-permissions` از `master`

## مسئله
سه قاعده مهم پروژه فقط متن هستند و هیچ‌چیز آن‌ها را اجبار نمی‌کند:
1. «Commit، Push و Merge نکن، مگر مالک در همان درخواست بخواهد» (`CLAUDE.md`).
2. «دیتابیس محلی را تغییر نده» (skill `add-migration`). راه پنهان: `dotnet run` در Development هم Migration را اعمال می‌کند، و `git restore` اثر دیتابیس را برنمی‌گرداند.
3. کار همیشه Commit‌نشده روی Branch می‌ماند تا مالک Review کند. پس `git restore` یا `git reset --hard` می‌تواند کار agent **و کد نیمه‌کاره مالک** را بدون راه برگشت از بین ببرد.

## تصمیم
معیار: هر چه سخت‌تر برمی‌گردد، کنترل قوی‌تر.

| برگشت‌پذیری | کنترل | نمونه |
|---|---|---|
| آسان | آزاد | ویرایش، Build، تست |
| سخت | **`ask`** | جدول پایین |
| برگشت‌ناپذیر و هرگز لازم نیست | مسدود (موجود) | `database drop`، `docker volume rm`، force push به `master` |

### 1. قواعد `ask` در `.claude/settings.json`
هر الگو **دو بار** می‌آید: `Bash(...)` و `PowerShell(...)`.

| الگو | چرا |
|---|---|
| `git commit *`، `git push *`، `git merge *` | مالک تصمیم می‌گیرد |
| `gh pr create *`، `gh pr merge *` | همان قاعده، از راه GitHub CLI |
| `git restore *`، `git checkout -- *`، `git reset --hard *`، `git clean *` | کار Commit‌نشده را دور می‌ریزد |
| `dotnet ef database update *` | دیتابیس محلی را تغییر می‌دهد |

### 2. `ApplyMigrationsOnStartup = false` در `appsettings.Development.json`
راه پنهان بسته می‌شود. ADR-0008 اجرای خودکار در Development را تصمیم گرفته است، پس اول **Amendment 1** نوشته می‌شود. خود قابلیت و کلید تنظیم می‌ماند.

## گزینه‌های ردشده

| گزینه | چرا نه |
|---|---|
| `deny` برای Commit و Push | با «مگر مالک بخواهد» نمی‌خواند |
| hook به‌جای `ask` | `git -C . push` را هم می‌گیرد، ولی کد بیشتری می‌خواهد. اینجا هدف گرفتن **اشتباه** است، نه دورزدن عمدی |
| `ask` برای همه دستورهای `git` یا `dotnet` | سؤال زیاد باعث تأیید بدون خواندن می‌شود |

## محدودیت‌های پذیرفته‌شده
- قواعد با متن دستور کار می‌کنند. `git -C . push`، `bash -c "git push"` یا گزینه قبل از زیر‌دستور (`dotnet ef --verbose database update`) گرفته نمی‌شود.
- در اجرای بدون مالک (`claude -p`) این دستورها رد می‌شوند، چون کسی نیست جواب بدهد. این مطلوب است.
- روی ماشین تازه، یا بعد از هر Migration جدید، مالک باید `dotnet ef database update` را خودش اجرا کند. وگرنه درخواست‌ها به‌خاطر نبود جدول یا ستون خطای 500 می‌دهند.

## کارها
1. **ADR-0008 Amendment 1** با `/new-adr amendment 0008`: اجرای Migration هنگام Startup در Development خاموش است؛ دلیل، گزینه‌ها و پیامد بالا. وضعیت: Accepted (مالک، 2026-12-31). بند مربوط در متن اصلی ADR عوض نمی‌شود.
2. **اول تست:** در `Test-GuardWiring.ps1` تابع `Test-AskRules([string] $Path)`: هر ده الگو برای هر دو ابزار در `permissions.ask` باشد. self-test: حذف یک الگوی Bash، حذف یک الگوی PowerShell، و نبود کل `ask`.
3. `permissions.ask` در `settings.json`. قواعد `deny` و hookها عوض نمی‌شوند.
4. `appsettings.Development.json`: مقدار `false`. جایی که تست یا کد به مقدار `true` تکیه دارد بررسی شود.
5. سندها:
   - `README.md`: مرحله `dotnet tool restore` و `dotnet ef database update` قبل از `dotnet run`، و حذف جمله اجرای خودکار.
   - `CLAUDE.md`: بند «In Development, migrations run on startup»، و یک ردیف `permissions.ask` در جدول Guards.
   - skill `add-migration`: دلیل «applies migrations on startup» دیگر درست نیست؛ ممنوعیت `database update` می‌ماند.
   - `docs/CHECKPOINT.md`: متنی که بعد از Merge درست باشد. قدم بعدی: دو مورد تست Observability، سپس خروجی Portfolio فاز 1.

## معیار پذیرش
1. `Test-GuardWiring.ps1` و کل تست‌ها سبز.
2. agent بخواهد Commit کند → سؤال می‌آید؛ با «نه» هیچ Commitی ساخته نمی‌شود.
3. agent بخواهد `git restore` کند → سؤال می‌آید.
4. `dotnet run` در Development هیچ Migrationی اعمال نمی‌کند.
5. `git status`، `git diff`، Build و تست بدون سؤال تازه اجرا می‌شوند.
