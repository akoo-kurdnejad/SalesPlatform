# پلن پیاده‌سازی 01: Gate پایان کار (Stop hook)

> **برای مجری:** Taskها را به ترتیب و با TDD اجرا کن. بعد از هر Task توقف کن و منتظر Review مالک بمان. اگر واقعیتی با این پلن نخواند، حدس نزن؛ گزارش بده و بپرس.

- **هدف:** وقتی agent کد را تغییر داده، نوبت یا سبز تمام می‌شود یا مالک صریح می‌بیند که قرمز است.
- **معماری:** یک hook روی `PostToolUse` تغییر کد را علامت می‌زند؛ یک hook روی `Stop` فقط در صورت وجود علامت، Build و تست‌های بدون Docker را اجرا می‌کند. وضعیت در پوشه Temp است، نه در ریپو.
- **ابزار:** Windows PowerShell 5.1، .NET 10 SDK، hookهای Claude Code
- **Spec:** `docs/harness/01-stop-gate-design.md` (اول آن را بخوان)

## قیدهای سراسری
- Branch: `chore/harness-verification` از `master` به‌روز، **بعد از Merge شدن T6**. `git status` باید تمیز باشد.
- Commit، Push و Merge نکن. در پایان هر Task پیام Commit پیشنهاد بده؛ بدون هیچ Attribution ابزار.
- فایل‌های `.ps1` فقط ASCII باشند و زیر `powershell.exe` (5.1) کار کنند، نه فقط `pwsh`.
- هیچ فایل `.cs` ریپو تغییر ماندگار نمی‌کند. خراب‌کردن‌های عمدی Task 5 برگردانده می‌شوند.
- hook همیشه fail-open است: خطای خودش هرگز کار را قفل نمی‌کند.
- سقف‌ها: 3 Block در هر نوبت؛ 150 ثانیه برای کل Build و تست؛ 180 ثانیه `timeout` در `settings.json`؛ 30 خط خطا.

## نقشه فایل‌ها

| فایل | تغییر | مسئولیت |
|---|---|---|
| `.claude/hooks/mark-code-change.ps1` | جدید | علامت‌زدن session |
| `.claude/hooks/verify-before-stop.ps1` | جدید | اجرا و تصمیم |
| `.claude/hooks/tests/Test-VerifyBeforeStop.ps1` | جدید | تست هر دو با `dotnet` جعلی |
| `.claude/hooks/tests/Test-GuardWiring.ps1` | تغییر | بررسی سیم‌کشی تازه |
| `.claude/settings.json` | تغییر | ثبت hookها |
| `CLAUDE.md` | تغییر | جدول Guards و دستور تست |

## قرارداد وضعیت (مشترک بین Taskها)
پوشه: `<Temp>\salesplatform-verify\`. نام فایل از `session_id` ساخته می‌شود، فقط اگر با `\A[A-Za-z0-9_-]+\z` بخواند؛ وگرنه hook بی‌صدا با 0 تمام می‌شود.

| فایل | معنا |
|---|---|
| `<session_id>.dirty` | از آخرین بررسی، agent کدی را تغییر داده |
| `<session_id>.red` | آخرین بررسی قرمز بود؛ محتوا = تعداد Blockهای این نوبت |

دو فایل جدا به‌جای یک JSON، چون hookهای موازی روی یک JSON تغییر هم را از بین می‌برند. ساختن دوباره‌ی یک فایل علامت بی‌ضرر است.

## موارد پرخطر برای Review
1. **`dotnet` پردازش‌های ماندگار می‌سازد** (MSBuild node، VBCSCompiler). اگر Pipe خروجی hook را به ارث ببرند، hook بعد از پایان Build هم بسته نمی‌شود. → Task 3، مرحله 3 و Task 5
2. **در PowerShell 5.1، `2>&1` روی برنامه بیرونی با `ErrorActionPreference = 'Stop'` Exception می‌دهد** و fail-open شکست واقعی را پنهان می‌کند. → Task 3، مورد `stderr`
3. **خطای محیط همراه خطای کامپایل** باید قرمز حساب شود، نه خطای محیط. → Task 3، مورد `mixed`
4. **agent در حین Build فایلی را عوض می‌کند** (subagent پس‌زمینه). علامت تازه نباید پاک شود. → Task 3، مورد `edit-during-check`
5. **مسیر با فاصله یا نویسه فارسی** در Temp یا نام تست. → Task 2 و 3

---

### Task 1: اندازه‌گیری واقعیت‌ها (بدون کد ماندگار)

**خروجی:** بخش «یافته‌ها» در انتهای همین فایل. Taskهای بعد به آن تکیه می‌کنند.

- [ ] **1.** یک hook موقت در `.claude/settings.local.json` (در git نیست) بگذار که JSON ورودی `PostToolUse` و `Stop` را در Temp ذخیره کند. تنظیمات فعلی آن فایل را نگه دار.
- [ ] **2.** ورودی واقعی این چهار حالت را بگیر: ویرایش با `Edit`؛ ویرایش با `Edit` داخل subagent؛ ساخت فایل با ابزار Bash؛ ساخت فایل با ابزار PowerShell.
- [ ] **3.** ثبت کن:
  - آیا `session_id` در subagent همان است؟
  - شکل دقیق `tool_response.bashEditDiff` (رشته یا object در `changedFiles`، `createdFiles`، `deletedFiles`) چیست؟
  - آیا PowerShell هم این فیلد را می‌دهد؟
- [ ] **4.** در `Stop` موقت، `{"systemMessage":"TEST"}` با exit 0 چاپ کن. از مالک بپرس آیا آن را می‌بیند.
- [ ] **5.** زمان گرم این دو دستور را سه بار بگیر و میانه را ثبت کن:
  ```powershell
  dotnet build SalesPlatform.slnx --nologo -v q
  dotnet test  SalesPlatform.slnx --no-build --nologo --filter "FullyQualifiedName!~Ordering.IntegrationTests"
  ```
- [ ] **6.** hook موقت و فایل‌های ذخیره‌شده را پاک کن.

**توقف و تصمیم مالک، اگر:** جمع زمان‌ها از 30 ثانیه بیشتر است، `session_id` در subagent فرق دارد، یا `systemMessage` دیده نمی‌شود.

---

### Task 2: علامت‌زدن تغییر کد

**تولید می‌کند:** `mark-code-change.ps1`؛ JSON از stdin می‌خواند، `<session_id>.dirty` می‌سازد، همیشه exit 0 و بدون خروجی.

- [ ] **1. تست‌ها را بنویس** در `Test-VerifyBeforeStop.ps1`. الگوی `Invoke-Hook`، جدول نتیجه و exit code را از `Test-BlockDangerous.ps1` بگیر. برای پردازش فرزند، `TEMP` و `TMP` را به پوشه‌ای موقت با نام دارای فاصله (`verify tests <guid>`) ببر.

  | مورد | ورودی | `.dirty` ساخته شود؟ |
  |---|---|---|
  | cs | `Edit`، `<root>\src\A.cs` | بله |
  | csproj، props، targets، slnx، `.editorconfig` | `Write` | بله |
  | `appsettings.Development.json` | `Edit` | بله |
  | md | `Edit`، `<root>\docs\x.md` | خیر |
  | json دیگر | `Edit`، `<root>\.claude\settings.json` | خیر |
  | بیرون از ریپو | `Edit`، `C:\other\A.cs` | خیر |
  | پوشه هم‌پیشوند | `Edit`، `<root>-copy\A.cs` | خیر |
  | shell با تغییر `.cs` | ورودی واقعی Task 1 | بله |
  | shell بدون تغییر | `Bash`، بدون `bashEditDiff` | خیر |
  | `session_id` = `..\x` | `Edit`، `.cs` | خیر، و هیچ فایلی بیرون از پوشه نیست |
  | JSON خراب، ورودی خالی | - | خیر، exit 0 |

- [ ] **2.** اجرا کن و ببین Fail می‌شود، چون script وجود ندارد:
  `powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-VerifyBeforeStop.ps1`
- [ ] **3. پیاده کن.** ریشه ریپو از `$PSScriptRoot\..\..`. مقایسه مسیر بدون حساسیت به حروف و با `\` پایانی. stdin را مثل `block-dangerous.ps1` با UTF-8 بخوان.
- [ ] **4.** تست‌ها سبز شوند. زمان یک اجرای hook را هم ثبت کن، چون بعد از هر دستور shell اجرا می‌شود؛ اگر از 500 میلی‌ثانیه بیشتر است، گزارش بده.
- [ ] **5.** توقف برای Review. پیام پیشنهادی: `chore: mark sessions that changed code (PostToolUse hook)`

---

### Task 3: بررسی و تصمیم در پایان نوبت

**مصرف می‌کند:** قرارداد وضعیت.
**تولید می‌کند:** `verify-before-stop.ps1 [-TimeoutSeconds <int> = 150]`. نتیجه‌ها:
- **Block:** exit 2، پیام در stderr، شروع با `BLOCKED by .claude/hooks/verify-before-stop.ps1:`
- **هشدار:** exit 0، یک خط JSON در stdout: `{"systemMessage":"..."}`. قرمز با `VERIFY RED:` و خطای محیط یا script با `VERIFY SKIPPED:` شروع می‌شود.
- **پایان بی‌صدا:** exit 0، بدون خروجی.

**الگوریتم:**
```text
no .dirty and no .red            -> silent
no .dirty and .red               -> delete .red, warn RED
.dirty:
  blocks = stop_hook_active ? content of .red (0 if missing) : 0
  delete .dirty                  # before the build: an edit during the check marks it again
  run build, then test (test only when the build succeeded)
  green                          -> delete .red, silent
  environment problem            -> recreate .dirty, warn SKIPPED
  red and blocks < 3             -> .red = blocks + 1, block
  red and blocks >= 3            -> delete .red, warn RED
own exception                    -> warn SKIPPED, exit 0
```

**تشخیص:** خطاهای Build با `error ([A-Z]+[0-9]+)`. خطای محیط فقط وقتی است که **همه** کدها از `MSB3021`، `MSB3027` و `NU1301` باشند، یا `dotnet` پیدا نشود، یا زمان تمام شود. تست‌های شکست‌خورده با خط `Failed <name> [<duration>]` و پیام زیر آن. اگر هیچ الگویی نخورد، 30 خط آخر خروجی.

- [ ] **1. تست‌ها را اضافه کن.** یک `dotnet.cmd` جعلی در ابتدای `PATH` فرزند بگذار که آرگومان‌ها را در `calls.log` ثبت کند و خروجی و exit code را از متغیر محیطی بگیرد.

  | مورد | شروع | `dotnet` جعلی | انتظار |
  |---|---|---|---|
  | clean | هیچ | - | بی‌صدا، `calls.log` خالی |
  | green | dirty | 0، 0 | بی‌صدا، هر دو علامت پاک، آرگومان‌ها دقیقاً دستورهای Spec |
  | build-red | dirty | Build 1 با `CS0103` تکراری | Block، `CS0103` یک بار، `test` اجرا نشده، `.red` = 1 |
  | test-red | dirty | تست 1 با `Failed Ordering.X.Y [5 ms]` | Block، شامل `Ordering.X.Y` |
  | rule-text | dirty | قرمز | stderr شامل متن ثابت پیام Block در Spec |
  | long | dirty | 200 خطای متفاوت | Block، حداکثر 30 خط خطا |
  | no-new-edit | red=1، `stop_hook_active` | - | `VERIFY RED:`، بدون Build، `.red` پاک |
  | third | dirty، red=2، active | قرمز | Block، `.red` = 3 |
  | cap | dirty، red=3، active | قرمز | `VERIFY RED:`، exit 0 |
  | new-turn | dirty، red=3، `stop_hook_active` = false | قرمز | Block، `.red` = 1 |
  | locked | dirty | فقط `MSB3027` | `VERIFY SKIPPED:`، `.dirty` مانده |
  | mixed | dirty | `MSB3027` و `CS0103` | Block |
  | stderr | dirty | متن در stderr، ولی 0 و 0 | بی‌صدا |
  | timeout | dirty، `-TimeoutSeconds 2` | Build با 30 ثانیه مکث | `VERIFY SKIPPED:` در کمتر از 10 ثانیه؛ پردازش جعلی بسته شده |
  | edit-during-check | dirty | Build جعلی خودش `.dirty` می‌سازد، سبز | `.dirty` مانده |
  | missing | dirty، `PATH` بدون `dotnet` | - | `VERIFY SKIPPED:` |
  | persian | dirty | تست با نام فارسی در قرمز پس از سقف | JSON معتبر UTF-8 با همان نام |
  | bad-input | JSON خراب | - | exit 0، `VERIFY SKIPPED:` |

- [ ] **2.** اجرا کن؛ موردهای تازه Fail شوند.
- [ ] **3. پیاده کن.** تصمیم‌های لازم:
  - `dotnet` را با `cmd.exe /d /s /c "... > <log> 2>&1"` و `UseShellExecute = $true` (پنجره مخفی) اجرا کن. خروجی به فایل می‌رود و پردازش‌های ماندگار نباید Pipe hook را به ارث ببرند. از `2>&1` خود PowerShell استفاده نکن.
  - پیش از اجرا `DOTNET_CLI_UI_LANGUAGE=en` و `DOTNET_NOLOGO=1` را در محیط بگذار، چون تشخیص به متن انگلیسی وابسته است.
  - 150 ثانیه مهلت **مشترک** Build و تست است. در پایان مهلت: `taskkill /T /F /PID`.
  - `[Console]::OutputEncoding` را UTF-8 بدون BOM کن.
  - فایل‌های بیش از 7 روز در پوشه وضعیت را پاک کن.
- [ ] **4.** همه تست‌ها سبز شوند.
- [ ] **5.** توقف برای Review. پیام پیشنهادی: `chore: verify build and fast tests before a turn ends (Stop hook)`

---

### Task 4: سیم‌کشی و مستندات

- [ ] **1. اول تست سیم‌کشی.** در `Test-GuardWiring.ps1`:
  - در self-test «settings.json without PreToolUse»، جایگزین `"PostToolUse"` را به `"Disabled"` تغییر بده. وگرنه JSON دو کلید هم‌نام پیدا می‌کند.
  - تابع `Test-StopGate([string] $Path)` با همان قرارداد (متن مشکل، یا هیچ):
    - یک hook بدون شرط روی `Stop` که `verify-before-stop.ps1` را اجرا کند؛
    - برای هر یک از `Edit`، `Write`، `Bash` و `PowerShell` یک hook روی `PostToolUse` که `mark-code-change.ps1` را اجرا کند؛
    - هیچ‌کدام `if`، `async` یا `asyncRewake` نداشته باشند.
  - self-test برای: نبود `Stop`؛ نبود `Edit` در matcher؛ نام script اشتباه؛ `async: true`.
- [ ] **2.** اجرا کن؛ `Test-StopGate` روی تنظیمات فعلی Fail شود.
- [ ] **3.** در `.claude/settings.json`، با الگوی `args` موجود، اضافه کن:
  - `PostToolUse` با matcher برابر `Edit|Write|Bash|PowerShell`، `timeout` 15
  - `Stop` بدون matcher، `timeout` 180
- [ ] **4.** هر پنج script تست در `.claude/hooks/tests/` سبز شوند.
- [ ] **5. `CLAUDE.md`:** یک ردیف در جدول Guards، دستور تست تازه، و یک خط زیر جدول: gate می‌تواند با هشدار قرمز تمام شود و CI حرف آخر را می‌زند. اگر Task 1 نشان داد ویرایش با PowerShell دیده نمی‌شود، همان‌جا بنویس.
- [ ] **6.** توقف برای Review. پیام پیشنهادی: `chore: wire the stop gate and document it`

---

### Task 5: خراب‌کردن عمدی (پذیرش)

در یک **session تازه**، چون hookها باید از تنظیمات تازه بارگذاری شوند. نتیجه و زمان هر مورد را در «یافته‌ها» ثبت کن و بعد از هر مورد تغییر را برگردان.

- [ ] **1.** agent در یک Handler خطای کامپایل می‌گذارد و تمام می‌کند → Block، اصلاح، پایان سبز.
- [ ] **2.** agent در `Ordering.ApplicationService` به EF Core وابستگی می‌سازد → Block با نام Architecture test.
- [ ] **3.** یک سؤال بدون تغییر → پایان فوری.
- [ ] **4.** مالک یک فایل را می‌شکند؛ agent فقط سؤال جواب می‌دهد → بدون Build.
- [ ] **5.** مالک یک فایل را می‌شکند؛ agent فایل دیگری را تغییر می‌دهد → فایل مالک دست‌نخورده و `VERIFY RED:` دیده می‌شود.
- [ ] **6.** WebApi در حال اجرا → `VERIFY SKIPPED:`، نه Block.
- [ ] **7.** اولین Build بعد از `dotnet build-server shutdown`، با تغییر `.cs` → hook بلافاصله بعد از پایان کار بسته می‌شود و معطل پردازش‌های ماندگار نمی‌ماند.
- [ ] **8.** زمان اضافه با Build گرم حداکثر 30 ثانیه.
- [ ] **9.** `git status` فقط فایل‌های «نقشه فایل‌ها» و `docs/harness/` را نشان دهد. سپس Review با agent `code-reviewer`، اگر مالک خواست.

## یافته‌ها
(در Task 1 و Task 5 پر می‌شود)
