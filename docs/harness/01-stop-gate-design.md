# طراحی 01: Gate پایان کار (Stop hook)

- **وضعیت:** تأییدشده توسط مالک (2026-12-25)، اصلاح‌شده با یافته‌های Task 1 (2027-01-01): فقط `Edit` و `Write`، و `ExportTests` بیرون از gate. پلن و اندازه‌گیری‌ها: `01-stop-gate-plan.md`
- **Branch پیاده‌سازی:** `chore/harness-verification` از `master`، بعد از Merge شدن T6

## مسئله
تست‌ها و Architecture testها قوی‌اند، ولی هیچ‌چیز agent را مجبور به اجرای آن‌ها نمی‌کند. می‌تواند با Build یا تست شکسته بگوید «تمام شد» و خطا تازه در Review یا CI دیده می‌شود.

## هدف
وقتی agent کد را تغییر داده، پایان نوبت یا سبز است یا مالک **صریح** می‌بیند که قرمز است.

**خارج از محدوده:** Integration testها، پوشش تست، کیفیت طراحی، قاعده «Commit نکن».

**نباید اتفاق بیفتد:**
- agent کد نیمه‌کاره‌ای را که مالک برای یادگیری می‌نویسد «درست کند».
- agent برای سبز شدن، تست یا قاعده‌ای را ضعیف کند.
- خطای محیط (Docker، قفل فایل، شبکه) کار را در حلقه گیر بیندازد.

## گزینه‌ها

| گزینه | مزیت | عیب |
|---|---|---|
| **الف) Stop hook با Build و تست‌های سریع بدون Docker (انتخاب مالک)** | اجباری، بازخورد فوری | تأخیر در پایان نوبت‌هایی که کد عوض شده |
| ب) فقط CI | بدون تأخیر | خطا بعد از Push دیده می‌شود |
| ج) Stop hook با همه تست‌ها | بیشترین اطمینان | کند و وابسته به Docker |

Integration testها در CI (روی PR) می‌مانند. CI لایه اجباری نهایی است و این hook آن را جایگزین نمی‌کند.

## اجزا

| جزء | رویداد | کار |
|---|---|---|
| `.claude/hooks/mark-code-change.ps1` | `PostToolUse` | اگر agent با `Edit` یا `Write` فایل مرتبط را تغییر داد، همان session را «نیازمند بررسی» علامت می‌زند |
| `.claude/hooks/verify-before-stop.ps1` | `Stop` | اگر علامت هست، Build و تست را اجرا می‌کند و تصمیم می‌گیرد |
| `.claude/hooks/tests/Test-VerifyBeforeStop.ps1` | دستی | تست هر دو script با `dotnet` جعلی |

- **فایل مرتبط:** `.cs`، `.csproj`، `.props`، `.targets`، `.slnx`، `.editorconfig` و `appsettings*.json`.
- **وضعیت:** سه فایل علامت برای هر `session_id` در پوشه Temp، بیرون از ریپو: `.dirty` (نیازمند بررسی)، `.checking` (بررسی شروع شده و نتیجه ندارد) و `.red` (آخرین بررسی قرمز بود). `.dirty` در شروع بررسی به `.checking` تغییر نام می‌دهد تا اگر hook کشته شد، نوبت بعد دوباره بررسی کند.
- **تغییر از راه shell** (مثل `dotnet ef migrations add`) علامت نمی‌زند. تنها منبع آن، `tool_response.bashEditDiff`، beta و وابسته به تنظیم User هر دستگاه است و در اندازه‌گیری هم دیده نشد.

## رفتار Stop

| وضعیت | نتیجه |
|---|---|
| agent کدی تغییر نداده | پایان فوری، بدون Build |
| Build و تست سبز | پایان؛ علامت پاک می‌شود |
| قرمز، و از بررسی قبلی تغییر تازه‌ای هست | **Block** (exit 2) با خلاصه خطا |
| قرمز، ولی agent از بررسی قبلی چیزی تغییر نداده | پایان، با هشدار قرمز به مالک |
| سومین Block در یک نوبت | دفعه بعد پایان، با هشدار قرمز به مالک |
| خطای محیط (`MSB3021`/`MSB3027`/`CS2012` قفل فایل، `NU1301` شبکه، نبود `dotnet`، Timeout) | پایان، با هشدار؛ در پایان نوبت بعد دوباره بررسی می‌شود |
| خطای خود script | پایان، با هشدار (fail-open، مثل `block-dangerous.ps1`)؛ اگر بررسی شروع شده بود، نوبت بعد دوباره بررسی می‌شود |
| بررسی قبلی ناتمام مانده (hook کشته شده) | مثل تغییر تازه: دوباره بررسی می‌شود |

**چرا سطر چهارم؟** اگر قرمزی از کد نیمه‌کاره مالک باشد یا مالک عمداً یک تست شکست‌خورده خواسته باشد (TDD)، agent یک بار فرصت دارد دلیل را بگوید و سپس تمام می‌کند. مجبور نیست چیزی را «درست» کند.

**چرا شمارنده خودمان؟** Claude Code بعد از 8 Block پیاپی نوبت را تمام می‌کند، ولی این شمارش با هر Tool call صفر می‌شود. پس به‌تنهایی جلوی حلقه‌ی «ویرایش، شکست، ویرایش» را نمی‌گیرد.

### دستورها
```powershell
dotnet build SalesPlatform.slnx --nologo -v q
dotnet test  SalesPlatform.slnx --no-build --nologo --filter "FullyQualifiedName!~Ordering.IntegrationTests&FullyQualifiedName!~Ordering.WebApi.Tests.Observability.ExportTests"
```
- Build شامل پروژه Integration هم هست، پس خطای کامپایل آن دیده می‌شود.
- `ExportTests` در CI می‌ماند: دو تست آن گاهی تا 34 ثانیه مکث می‌کنند و منبع نوسان زمان بودند.

### پیام Block
فقط خطاهای یکتا یا نام تست‌های شکست‌خورده، حداکثر حدود 30 خط، و این متن ثابت:

> Fix only what your own changes broke. Do not weaken, skip or delete a test or an architecture rule. If the failure comes from the owner's unfinished code, or a red test was requested, change nothing, say so and stop.

## سیم‌کشی
- در `.claude/settings.json`، با همان الگوی `powershell.exe` و `args` که `block-dangerous.ps1` دارد.
- `Test-GuardWiring.ps1` باید هر دو hook تازه را هم بررسی کند، همراه self-test.
- **اصلاح لازم در تست موجود:** self-test «settings.json without PreToolUse» کلید `PreToolUse` را به `PostToolUse` تغییر نام می‌دهد. با اضافه شدن `PostToolUse` واقعی، JSON دو کلید هم‌نام پیدا می‌کند و `ConvertFrom-Json` خطا می‌دهد. نام جایگزین باید چیز دیگری باشد.
- جدول Guards و فهرست دستورهای `CLAUDE.md` به‌روز شود.

## معیار پذیرش
1. خطای کامپایل ساخت agent → Block، اصلاح، پایان سبز.
2. نقض عمدی جهت وابستگی لایه‌ها → Block با نام Architecture test.
3. سؤال بدون تغییر کد → هیچ Build اجرا نمی‌شود.
4. کد شکسته مالک، بدون تغییر agent → هیچ Build اجرا نمی‌شود.
5. کد شکسته مالک، همراه تغییر agent در فایل دیگر → فایل مالک تغییر نمی‌کند و هشدار دیده می‌شود.
6. WebApi در حال اجرا و قفل فایل → هشدار، نه Block.
7. زمان اضافه با Build گرم حداکثر 30 ثانیه (اندازه‌گیری بدون مکث `ExportTests`: تست حدود 10 و Build 2 تا 6 ثانیه).

## اثبات‌شده در Task 1
- `PostToolUse` ویرایش‌های subagent را با همان `session_id` می‌بیند.
- مالک هشدار پایان (`systemMessage`) را می‌بیند.

## محدودیت‌های پذیرفته‌شده
- **فقط shell:** نوبتی که کد را فقط با دستور shell تغییر دهد بررسی نمی‌شود. CI آن را می‌گیرد.
- **قرمز کاذب زیر بار سنگین** (مثلاً دو session هم‌زمان): یک تست metric به زمان‌بندی حساس است (Backlog در `docs/plans/phase-1.md`).
- **پایان قرمز ممکن است:** agent می‌تواند بدون اصلاح، با هشدار قرمز تمام کند. این عمدی است: hook جلوی **پنهان ماندن** شکست را می‌گیرد و CI جلوی Merge کد شکسته را، به شرط اینکه Branch protection برای `master` فعال باشد.
