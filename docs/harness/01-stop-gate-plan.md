# پلن پیاده‌سازی 01: Gate پایان کار (Stop hook)

> **برای مجری:** Taskها را به ترتیب و با TDD اجرا کن. بعد از هر Task توقف کن و منتظر Review مالک بمان. اگر واقعیتی با این پلن نخواند، حدس نزن؛ گزارش بده و بپرس.

- **هدف:** وقتی agent کد را تغییر داده، نوبت یا سبز تمام می‌شود یا مالک صریح می‌بیند که قرمز است.
- **معماری:** یک hook روی `PostToolUse` تغییر کد با `Edit` و `Write` را علامت می‌زند؛ یک hook روی `Stop` فقط در صورت وجود علامت، Build و تست‌های سریع بدون Docker را اجرا می‌کند. وضعیت در پوشه Temp است، نه در ریپو.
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
| `docs/plans/phase-1.md` | تغییر | دو مورد تست Observability در Backlog |
| `docs/CHECKPOINT.md` | تغییر | قدم‌های بعدی |

## قرارداد وضعیت (مشترک بین Taskها)
پوشه: `<Temp>\salesplatform-verify\`. نام فایل از `session_id` ساخته می‌شود، فقط اگر با `\A[A-Za-z0-9_-]+\z` بخواند؛ وگرنه hook بی‌صدا با 0 تمام می‌شود.

| فایل | معنا |
|---|---|
| `<session_id>.dirty` | از آخرین بررسی، agent کدی را تغییر داده |
| `<session_id>.checking` | بررسی شروع شده و هنوز نتیجه ندارد؛ اگر hook وسط کار کشته شود می‌ماند و نوبت بعد مثل `.dirty` حساب می‌شود |
| `<session_id>.red` | آخرین بررسی قرمز بود؛ محتوا = تعداد Blockهای این نوبت |

فایل‌های جدا به‌جای یک JSON، چون hookهای موازی روی یک JSON تغییر هم را از بین می‌برند. ساختن دوباره‌ی یک فایل علامت بی‌ضرر است.

## موارد پرخطر برای Review
1. **`dotnet` پردازش‌های ماندگار می‌سازد** (MSBuild node، VBCSCompiler). اگر Pipe خروجی hook را به ارث ببرند، hook بعد از پایان Build هم بسته نمی‌شود. → Task 3، مرحله 3 و Task 5
2. **در PowerShell 5.1، `2>&1` روی برنامه بیرونی با `ErrorActionPreference = 'Stop'` Exception می‌دهد** و fail-open شکست واقعی را پنهان می‌کند. → Task 3، مورد `stderr`
3. **خطای محیط همراه خطای کامپایل** باید قرمز حساب شود، نه خطای محیط. → Task 3، مورد `mixed`
4. **agent در حین Build فایلی را عوض می‌کند** (subagent پس‌زمینه). علامت تازه نباید پاک شود. → Task 3، مورد `edit-during-check`
5. **مسیر با فاصله یا نویسه فارسی** در Temp یا نام تست. → Task 2 و 3

---

### Task 1: اندازه‌گیری واقعیت‌ها (بدون کد ماندگار)

**خروجی:** بخش «یافته‌ها» در انتهای همین فایل. Taskهای بعد به آن تکیه می‌کنند.

- [x] **1.** یک hook موقت در `.claude/settings.local.json` (در git نیست) بگذار که JSON ورودی `PostToolUse` و `Stop` را در Temp ذخیره کند. تنظیمات فعلی آن فایل را نگه دار.
- [x] **2.** ورودی واقعی این چهار حالت را بگیر: ویرایش با `Edit`؛ ویرایش با `Edit` داخل subagent؛ ساخت فایل با ابزار Bash؛ ساخت فایل با ابزار PowerShell.
- [x] **3.** ثبت کن (شکل `bashEditDiff` فقط از مستندات؛ با تصمیم مالک درباره shell دیگر لازم نیست):
  - آیا `session_id` در subagent همان است؟
  - شکل دقیق `tool_response.bashEditDiff` (رشته یا object در `changedFiles`، `createdFiles`، `deletedFiles`) چیست؟
  - آیا PowerShell هم این فیلد را می‌دهد؟
- [x] **4.** در `Stop` موقت، `{"systemMessage":"TEST"}` با exit 0 چاپ کن. از مالک بپرس آیا آن را می‌بیند.
- [x] **5.** زمان گرم این دو دستور را سه بار بگیر و میانه را ثبت کن:
  ```powershell
  dotnet build SalesPlatform.slnx --nologo -v q
  dotnet test  SalesPlatform.slnx --no-build --nologo --filter "FullyQualifiedName!~Ordering.IntegrationTests"
  ```
- [x] **6.** hook موقت و فایل‌های ذخیره‌شده را پاک کن.

**توقف و تصمیم مالک، اگر:** جمع زمان‌ها از 30 ثانیه بیشتر است، `session_id` در subagent فرق دارد، یا `systemMessage` دیده نمی‌شود.

---

### Task 2: علامت‌زدن تغییر کد

**تولید می‌کند:** `mark-code-change.ps1`؛ JSON از stdin می‌خواند، `<session_id>.dirty` می‌سازد، همیشه exit 0 و بدون خروجی.

- [x] **1. تست‌ها را بنویس** در `Test-VerifyBeforeStop.ps1`. الگوی `Invoke-Hook`، جدول نتیجه و exit code را از `Test-BlockDangerous.ps1` بگیر. برای پردازش فرزند، `TEMP` و `TMP` را به پوشه‌ای موقت با نام دارای فاصله (`verify tests <guid>`) ببر.

  | مورد | ورودی | `.dirty` ساخته شود؟ |
  |---|---|---|
  | cs | `Edit`، `<root>\src\A.cs` | بله |
  | csproj، props، targets، slnx، `.editorconfig` | `Write` | بله |
  | `appsettings.Development.json` | `Edit` | بله |
  | md | `Edit`، `<root>\docs\x.md` | خیر |
  | json دیگر | `Edit`، `<root>\.claude\settings.json` | خیر |
  | بیرون از ریپو | `Edit`، `C:\other\A.cs` | خیر |
  | پوشه هم‌پیشوند | `Edit`، `<root>-copy\A.cs` | خیر |
  | subagent | `Edit`، `.cs`، با `agent_id` | بله، با همان `session_id` |
  | حروف درایو | `Edit`، `<root>` با حرف درایو کوچک | بله |
  | shell | `Bash`، بدون `file_path` | خیر، exit 0 |
  | `session_id` = `..\x` | `Edit`، `.cs` | خیر، و هیچ فایلی بیرون از پوشه نیست |
  | JSON خراب، ورودی خالی | - | خیر، exit 0 |

- [x] **2.** اجرا کن و ببین Fail می‌شود، چون script وجود ندارد:
  `powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-VerifyBeforeStop.ps1`
- [x] **3. پیاده کن.** ریشه ریپو از `$PSScriptRoot\..\..`. مقایسه مسیر بدون حساسیت به حروف و با `\` پایانی. stdin را مثل `block-dangerous.ps1` با UTF-8 بخوان.
- [x] **4.** تست‌ها سبز شوند. زمان یک اجرای hook را هم ثبت کن، چون بعد از هر ویرایش اجرا می‌شود؛ اگر از 500 میلی‌ثانیه بیشتر است، گزارش بده.
- [x] **5.** توقف برای Review. پیام پیشنهادی: `chore: mark sessions that changed code (PostToolUse hook)`

---

### Task 3: بررسی و تصمیم در پایان نوبت

**مصرف می‌کند:** قرارداد وضعیت.
**تولید می‌کند:** `verify-before-stop.ps1 [-TimeoutSeconds <int> = 150]`. نتیجه‌ها:
- **Block:** exit 2، پیام در stderr، شروع با `BLOCKED by .claude/hooks/verify-before-stop.ps1:`
- **هشدار:** exit 0، یک خط JSON در stdout: `{"systemMessage":"..."}`. قرمز با `VERIFY RED:` و خطای محیط یا script با `VERIFY SKIPPED:` شروع می‌شود.
- **پایان بی‌صدا:** exit 0، بدون خروجی.

**الگوریتم:**
```text
no .dirty, .checking or .red     -> silent
only .red                        -> delete .red, warn RED
.dirty or .checking:
  blocks = stop_hook_active ? content of .red (0 if missing) : 0
  rename .dirty to .checking     # before the build: an edit during the check creates a new .dirty, which stays
  run build, then test (test only when the build succeeded)
  green                          -> delete .red and .checking, silent
  environment problem            -> restore .dirty, delete .checking, warn SKIPPED
  red and blocks < 3             -> .red = blocks + 1, delete .checking, block
  red and blocks >= 3            -> delete .red and .checking, warn RED
own exception                    -> .checking back to .dirty, warn SKIPPED, exit 0
```

**تشخیص:** خطاهای Build با `error ([A-Z]+[0-9]+)`. خطای محیط فقط وقتی است که **همه** کدها از `MSB3021`، `MSB3027`، `CS2012` و `NU1301` باشند، یا `dotnet` پیدا نشود، یا زمان تمام شود. تست‌های شکست‌خورده با خط `Failed <name> [<duration>]` و پیام زیر آن. اگر هیچ الگویی نخورد، 30 خط آخر خروجی.

- [x] **1. تست‌ها را اضافه کن.** یک `dotnet.cmd` جعلی در ابتدای `PATH` فرزند بگذار که آرگومان‌ها را در `calls.log` ثبت کند و خروجی و exit code را از متغیر محیطی بگیرد.

  | مورد | شروع | `dotnet` جعلی | انتظار |
  |---|---|---|---|
  | clean | هیچ | - | بی‌صدا، `calls.log` خالی |
  | green | dirty | 0، 0 | بی‌صدا، همه علامت‌ها پاک، آرگومان‌ها دقیقاً دستورهای Spec؛ هنگام Build و تست فقط `.checking` هست |
  | killed check | checking | سبز | Build اجرا شده، بی‌صدا، همه علامت‌ها پاک |
  | killed check, then an edit | dirty، checking | سبز | همان |
  | killed check, red | checking | قرمز | Block، `.red` = 1 |
  | killed check, skipped | checking | فقط `MSB3027` | `VERIFY SKIPPED:`، `.dirty` برگشته |
  | build-red | dirty | Build 1 با `CS0103` تکراری | Block، `CS0103` یک بار، `test` اجرا نشده، `.red` = 1 |
  | test-red | dirty | تست 1 با `Failed Ordering.X.Y [5 ms]` | Block، شامل `Ordering.X.Y` |
  | rule-text | dirty | قرمز | stderr شامل متن ثابت پیام Block در Spec |
  | long | dirty | 200 خطای متفاوت | Block، حداکثر 30 خط خطا |
  | no-new-edit | red=1، `stop_hook_active` | - | `VERIFY RED:`، بدون Build، `.red` پاک؛ متن: آخرین بررسی قرمز بود و بعد از آن بررسی دیگری اجرا نشده |
  | red from an earlier turn | red=1، `stop_hook_active` = false | - | همان |
  | third | dirty، red=2، active | قرمز | Block، `.red` = 3 |
  | cap | dirty، red=3، active | قرمز | `VERIFY RED:`، exit 0 |
  | new-turn | dirty، red=3، `stop_hook_active` = false | قرمز | Block، `.red` = 1 |
  | locked | dirty | فقط `MSB3027` | `VERIFY SKIPPED:`، `.dirty` مانده |
  | locked-output | dirty | فقط `CS2012` (فایل خروجی در دست پردازش دیگر) | `VERIFY SKIPPED:`، `.dirty` مانده |
  | copy-failed | dirty | فقط `MSB3021` | `VERIFY SKIPPED:`، `.dirty` مانده |
  | no-package-source | dirty | فقط `NU1301` | `VERIFY SKIPPED:`، `.dirty` مانده |
  | mixed | dirty | `MSB3027` و `CS0103` | Block |
  | stderr | dirty | متن در stderr، ولی 0 و 0 | بی‌صدا |
  | timeout | dirty، `-TimeoutSeconds 2` | Build با 30 ثانیه مکث | `VERIFY SKIPPED:` در کمتر از 10 ثانیه؛ پردازش جعلی بسته شده |
  | timeout-shared | dirty، `-TimeoutSeconds 8` | Build با 6 ثانیه و تست با 30 ثانیه مکث | `VERIFY SKIPPED:` در کمتر از 13 ثانیه، یعنی مهلت مشترک است |
  | edit-during-check | dirty | Build جعلی خودش `.dirty` می‌سازد، سبز | `.dirty` مانده |
  | missing | dirty، `PATH` بدون `dotnet` | - | `VERIFY SKIPPED:` |
  | persian | dirty | تست با نام فارسی در قرمز پس از سقف | JSON معتبر UTF-8 با همان نام |
  | script-error | dirty، `ComSpec` نامعتبر | - | `VERIFY SKIPPED:`، `.dirty` برگشته |
  | bad-input | JSON خراب | - | exit 0، `VERIFY SKIPPED:` |

- [x] **2.** اجرا کن؛ موردهای تازه Fail شوند.
- [x] **3. پیاده کن.** تصمیم‌های لازم:
  - `dotnet` را با `cmd.exe /d /s /c "... > <log> 2>&1"` و `UseShellExecute = $true` (پنجره مخفی) اجرا کن. خروجی به فایل می‌رود و پردازش‌های ماندگار نباید Pipe hook را به ارث ببرند. از `2>&1` خود PowerShell استفاده نکن.
  - پیش از اجرا `DOTNET_CLI_UI_LANGUAGE=en` و `DOTNET_NOLOGO=1` را در محیط بگذار، چون تشخیص به متن انگلیسی وابسته است.
  - فیلتر تست `&` دارد: در خط فرمان `cmd.exe` حتماً داخل کوتیشن بماند، وگرنه `cmd` آن را جداکننده دستور می‌گیرد. مورد `green` آرگومان‌های رسیده به `dotnet` را دقیقاً با Spec مقایسه می‌کند.
  - 150 ثانیه مهلت **مشترک** Build و تست است. در پایان مهلت: `taskkill /T /F /PID`.
  - `[Console]::OutputEncoding` را UTF-8 بدون BOM کن.
  - فایل‌های بیش از 7 روز در پوشه وضعیت را پاک کن.
- [x] **4.** همه تست‌ها سبز شوند.
- [x] **5.** توقف برای Review. پیام پیشنهادی: `chore: verify build and fast tests before a turn ends (Stop hook)`

---

### Task 4: سیم‌کشی و مستندات

- [x] **1. اول تست سیم‌کشی.** در `Test-GuardWiring.ps1`:
  - در self-test «settings.json without PreToolUse»، جایگزین `"PostToolUse"` را به `"Disabled"` تغییر بده. وگرنه JSON دو کلید هم‌نام پیدا می‌کند.
  - تابع `Test-StopGate([string] $Path)` با همان قرارداد (متن مشکل، یا هیچ):
    - یک hook بدون شرط روی `Stop` که `verify-before-stop.ps1` را اجرا کند؛
    - برای هر یک از `Edit` و `Write` یک hook روی `PostToolUse` که `mark-code-change.ps1` را اجرا کند؛
    - هیچ‌کدام `if`، `async` یا `asyncRewake` نداشته باشند؛
    - `timeout` مربوط به `Stop` بیشتر از 150 باشد.
  - self-test برای: نبود `Stop`؛ نبود `Edit` در matcher؛ نام script اشتباه؛ `async: true`؛ `timeout` برابر 150؛ نبود `timeout`.
- [x] **2.** اجرا کن؛ `Test-StopGate` روی تنظیمات فعلی Fail شود.
- [x] **3.** در `.claude/settings.json`، با الگوی `args` موجود، اضافه کن:
  - `PostToolUse` با matcher برابر `Edit|Write`، `timeout` 15
  - `Stop` بدون matcher، `timeout` 180
- [x] **4.** هر پنج script تست در `.claude/hooks/tests/` سبز شوند.
- [x] **5. `CLAUDE.md`:** یک ردیف در جدول Guards، دستور تست تازه، و یک خط زیر جدول: gate می‌تواند با هشدار قرمز تمام شود، تغییر کد فقط از راه shell را نمی‌بیند، و CI حرف آخر را می‌زند.
- [x] **6.** توقف برای Review. پیام پیشنهادی: `chore: wire the stop gate and document it`

---

### Task 5: خراب‌کردن عمدی (پذیرش)

در یک **session تازه**، چون hookها باید از تنظیمات تازه بارگذاری شوند. نتیجه و زمان هر مورد را در «یافته‌ها» ثبت کن و بعد از هر مورد تغییر را برگردان.

- [x] **1.** agent در یک Handler خطای کامپایل می‌گذارد و تمام می‌کند → Block، اصلاح، پایان سبز.
- [x] **2.** agent در `Ordering.ApplicationService` به EF Core وابستگی می‌سازد → Block با نام Architecture test.
- [x] **3.** یک سؤال بدون تغییر → پایان فوری.
- [ ] **4.** مالک یک فایل را می‌شکند؛ agent فقط سؤال جواب می‌دهد → بدون Build. (جدا آزمایش نشده؛ مورد `clean` در تست خودکار آن را پوشش می‌دهد.)
- [x] **5.** مالک یک فایل را می‌شکند؛ agent فایل دیگری را تغییر می‌دهد → فایل مالک دست‌نخورده و `VERIFY RED:` دیده می‌شود.
- [x] **6.** WebApi در حال اجرا → `VERIFY SKIPPED:`، نه Block.
- [x] **7.** اولین Build بعد از `dotnet build-server shutdown`، با تغییر `.cs` → hook بلافاصله بعد از پایان کار بسته می‌شود و معطل پردازش‌های ماندگار نمی‌ماند.
- [x] **8.** زمان اضافه با Build گرم حداکثر 30 ثانیه.
- [x] **9.** `git status` فقط فایل‌های «نقشه فایل‌ها» و `docs/harness/` را نشان دهد. سپس Review با agent `code-reviewer`، اگر مالک خواست.

## یافته‌ها
### Task 1 (2027-01-01، Claude Code نسخه 2.1.358، Windows 11)

**نتیجه:** هر سه تصمیم گرفته شد و Spec و Taskهای 2 تا 4 با آن‌ها هماهنگ شده‌اند. Task 2 می‌تواند شروع شود.

#### ورودی `PostToolUse`

| حالت | hook اجرا شد؟ | `session_id` | مسیر فایل |
|---|---|---|---|
| `Edit` و `Write` در session اصلی | بله | session اصلی | `tool_input.file_path` و `tool_response.filePath`، مطلق با `\` |
| `Edit` در subagent | بله | **همان** session اصلی، به‌علاوه `agent_id` و `agent_type` | همان |
| `Bash` در subagent | بله | **همان** session اصلی، به‌علاوه `agent_id` و `agent_type` | ندارد |
| `Bash`: ساخت فایل تازه و تغییر `.csproj` موجود در git | بله | session اصلی | **ندارد** |
| `PowerShell`: ساخت فایل | بله | session اصلی | **ندارد** |

- تغییر `settings.local.json` بدون شروع session تازه اعمال شد.
- حرف درایو در `cwd` یکسان نیست (`d:\` در یک session و `D:\` در دیگری). مقایسه مسیر باید بدون حساسیت به حروف باشد، همان‌طور که Task 2 می‌گوید.

#### `tool_response.bashEditDiff`
- **مشاهده:** در هیچ ورودی `Bash` یا `PowerShell` نبود (modeهای `default` و `acceptEdits`). فقط `stdout`، `stderr`، `interrupted`، `isImage` و در Bash گاهی `noOutputExpected` آمد. پس فرض Spec که نسخه 2.1.269 کافی است درست نیست.
- **طبق مستندات** ([hooks](https://code.claude.com/docs/en/hooks)، [settings-reference](https://code.claude.com/docs/en/settings-reference)): بدون تنظیم، ضبط فقط در modeهای auto و `bypassPermissions` انجام می‌شود، آن هم وقتی Claude Code ویرایش از راه Bash را توصیه کرده باشد. `bashEditDiffEnabled: true` آن را در همه modeها روشن می‌کند، ولی فقط از تنظیمات User، managed یا `--settings`. مقدار `true` در `.claude/settings.json` پروژه نادیده گرفته می‌شود.
- **شکل مستند، اندازه‌گیری‌نشده:** object با `changedFiles` (مسیرهای مطلق، حداکثر 200)، `createdFiles` و `deletedFiles` (زیرمجموعه آن؛ از نسخه 2.1.335). فایل‌های ignore‌شده در git نمی‌آیند. مستندات آن را best effort و public beta می‌نامد و می‌گوید برای اعمال سیاست به کار نرود.
- **نامعلوم:** پشتیبانی ابزار PowerShell. مستندات فقط از Bash نام می‌برد.
- تلاش برای ثبت شکل واقعی با یک session جدا و `--settings` ناتمام ماند: آن session اجازه نوشتن نگرفت و مجوزش بازتر نشد.

#### ورودی `Stop` (از session جدا)
`stop_hook_active` (`false`)، `last_assistant_message`، `background_tasks`، `session_crons` و فیلدهای مشترک مانند `session_id`، `cwd` و `permission_mode`.

#### `systemMessage`
مالک در پایان نوبت پیام `Stop says: TEST` را دید. روش هشدار همین می‌ماند.

#### زمان‌ها (ثانیه؛ همه اجراها exit 0)

| سری | Build | تست | جمع |
|---|---|---|---|
| اولین اجرا، سرد | 51.4 | 32.9 | 84.4 |
| گرم، سری 1 | 5.7 / 4.1 / 2.3 | 49.5 / 41.8 / 11.2 | 55.2 / 45.9 / 13.5 |
| **میانه سری 1** | **4.1** | **41.8** | **45.9** |
| گرم، سری 2 | 3.1 / 1.9 / 2.9 | 10.1 / 49.1 / 15.0 | 13.2 / 51.0 / 17.9 |
| میانه سری 2 | 2.9 | 15.0 | 17.9 |
| با کامپایل دوباره `Ordering.Domain` | 2.9 / 2.6 / 2.5 | 16.3 / 15.2 / 15.7 | 19.3 / 17.9 / 18.2 |

- میانه سری 1 از سقف 30 ثانیه بیشتر است. سری 2 برای سنجش نوسان گرفته شد و جای آن را نمی‌گیرد.
- Build پایدار است. زمان تست نوسان دارد: در 3 اجرا از 9 اجرای گرم 42 تا 50 ثانیه و در بقیه 10 تا 16 ثانیه. علت در بخش بعد آمده است.
- همه اجراها زیر مهلت 150 ثانیه بودند.

##### علت نوسان
8 اجرای درخواستی با `--logger trx`، پشت‌سرهم (ثانیه): 10.5 / 10.0 / **14.6** / 10.0 / 9.7 / 9.7 / 10.0 / 9.6. میانه 10.0. حالت 42 تا 50 ثانیه‌ای در این 8 اجرا رخ نداد، پس اندازه‌گیری‌های بیشتری انجام شد.

**قطعی (زمان هر تست دیده شد):** نوسان از دو تست کلاس `ExportTests` در `Ordering.WebApi.Tests` می‌آید. در اجراهای کند کامل، بقیه پروژه‌ها کند نشدند.

| تست | سریع | کند | اجرای کامل (18) | فقط پروژه WebApi (11) | سه پردازش موازی (6) |
|---|---|---|---|---|---|
| `Unreachable_collector_does_not_break_or_slow_down_requests` | حدود 0.3 | 6.3 تا 8.7 | 3 بار کند | 5 بار کند | 4 بار کند |
| `With_an_endpoint_spans_are_sent_to_it` | حدود 0.1 | 34 | 1 بار کند | 0 | 3 بار کند |

- تست اول اجرای کامل را به حدود 15 ثانیه می‌رساند. تست دوم آن را به 41.3 ثانیه رساند.
- بدون این دو مکث، مرحله تست حدود 10 ثانیه است. در این حالت دو پروژه Architecture کندترین‌اند (5 تا 6 ثانیه).
- در 15 اجرای کاملی که CPU آنتی‌ویروس Defender ثبت شد، مصرف آن در اجرای سریع و کند تقریباً یکسان بود (3.3 تا 4.3 ثانیه).

**استنباط قوی، نه مشاهده:** سه اجرای 42 تا 50 ثانیه‌ای سری‌های 1 و 2 هم از تست دوم بودند. زمان هر تست در آن‌ها ثبت نشده بود، ولی 10 + 34 (و گاهی + 8) با آن‌ها می‌خواند.

**فرض، بررسی‌نشده:** مکث هنگام بسته شدن host تست رخ می‌دهد، وقتی exporterهای OTLP (trace، metric و Serilog) برای ارسال آخرین داده‌ها تا timeout یا retry صبر می‌کنند. در تست دوم، collector جعلی اتصال را می‌پذیرد ولی هرگز جواب نمی‌دهد. اینکه چرا فقط گاهی رخ می‌دهد معلوم نیست. اگر فرض درست باشد، خاموش شدن خود WebApi هم با collector از کار افتاده ممکن است کند شود.

**یافته جانبی:** `ObservabilityTests.Request_duration_metric_marks_server_errors_with_error_type_and_client_errors_without` در هر 6 اجرای سه‌پردازشی موازی شکست خورد و در همه اجراهای پشت‌سرهم سبز بود. در 4 پیام خطایی که خوانده شد، نقطه metric پاسخ 400 (سه بار) یا 500 (یک بار) هنگام بررسی نبود. علت بررسی نشده است. برای gate یعنی زیر بار سنگین، مثلاً دو session هم‌زمان، احتمال قرمز کاذب هست.

#### تصمیم‌ها
1. **تغییر از راه shell (تصمیم مالک، 2027-01-01):** نسخه اول آن را پوشش نمی‌دهد. دلیل: `bashEditDiff` در beta است و به تنظیم User هر دستگاه وابسته. در Spec و Taskهای 2 و 4 اعمال شد.
2. **`systemMessage` (تصمیم مالک، 2027-01-01):** روش هشدار می‌ماند.
3. **محدوده تست‌های gate (تصمیم مالک، 2027-01-01): گزینه الف.** اصلاح خود تست‌ها در Backlog است (`docs/plans/phase-1.md`).
   - الف) فقط `ExportTests` از دستور gate کنار برود و در CI بماند. **پیشنهاد**، چون منبع نوسان حذف می‌شود و بقیه تست‌های WebApi در gate می‌مانند. خطر قرمز کاذب تست metric زیر بار باقی است.
   - ب) طبق معیار 7 در Spec، gate به Domain، Application و Architecture محدود شود. هر دو مشکل حذف می‌شوند، ولی gate خطاهای API را نمی‌بیند.
   - ج) اول خود تست‌ها اصلاح شوند؛ کاری جدا از این پلن.

### Task 2 (2027-01-01)
- **زمان یک اجرای `mark-code-change.ps1`:** میانه 276 میلی‌ثانیه (11 اجرای پشت‌سرهم، 265 تا 290)، زیر سقف 500. حدود 172 میلی‌ثانیه آن فقط بالا آمدن `powershell.exe` است.

### Task 5 (2027-01-01)

| مورد | نتیجه | منبع |
|---|---|---|
| 1. خطای کامپایل در Handler | درست | مشاهده مالک |
| 2. وابستگی `Ordering.ApplicationService` به EF Core | درست | مشاهده مالک |
| 3. سؤال بدون تغییر | درست | مشاهده مالک |
| 4. فایل شکسته مالک، agent فقط جواب می‌دهد | **جدا آزمایش نشده** | مورد `clean` در `Test-VerifyBeforeStop.ps1` |
| 5. فایل شکسته مالک، agent فایل دیگری را تغییر می‌دهد | درست | مشاهده مالک |
| 6. WebApi در حال اجرا | درست | مشاهده مالک |
| 7. اولین Build بعد از `build-server shutdown` | درست | مشاهده مالک |
| 8. زمان اضافه با Build گرم | درست، میانه 12.5 ثانیه | اندازه‌گیری، پایین |

- «درست» یعنی نتیجه همان انتظار نوشته‌شده در Task 5 بود. زمان موردهای 1 تا 7 ثبت نشده است.
- **مورد 4:** مورد `clean` نشان می‌دهد که بدون علامت `.dirty`، hook بی‌صدا تمام می‌شود و `dotnet` را صدا نمی‌زند. hook وضعیت فایل‌های ریپو را نگاه نمی‌کند، پس شکسته بودن فایل مالک در این تصمیم اثری ندارد. این تست با `dotnet` جعلی است، نه در session واقعی.

#### زمان gate (مورد 8، ثانیه)
خود `verify-before-stop.ps1` با آرگومان‌های `settings.json`، ورودی JSON ساختگی و علامت `.dirty` از بیرون اجرا شد. زمان از شروع `powershell.exe` تا بسته شدن آن است و Build و تست واقعی را در بر دارد. یک اجرای گرم‌کننده (14.7) حساب نشده است.

| سری | اجراها | میانه |
|---|---|---|
| Build گرم | 13.0 / 12.5 / 12.3 | **12.5** |
| Build گرم، با کامپایل دوباره `Ordering.Domain` | 13.0 / 13.3 / 13.1 | 13.1 |

هر شش اجرا سبز و بی‌صدا تمام شدند و زیر سقف 30 ثانیه بودند.

#### Review و اصلاح (مورد 9)
`code-reviewer` کل Branch را بررسی کرد: «با اصلاح»، یک یافته Medium و سه Low. هر چهار اصلاح شدند:
1. `.dirty` قبل از Build حذف می‌شد و با کشته شدن hook یا خطای script، کد بررسی‌نشده فراموش می‌شد. حالا `.checking` تا رسیدن نتیجه می‌ماند.
2. متن `VERIFY RED` برای قرمزِ مانده از نوبت قبل درست نبود.
3. مهلت مشترک، `NU1301`، `MSB3021`، خطای script و `timeout` مربوط به `Stop` تست گرفتند.
4. نقشه فایل‌ها و تیک‌های همین پلن کامل شد.

**آزمایش‌نشده در session واقعی:** قطع نوبت با Esc وسط gate. تست خودکار فقط حالت بعد از آن (`.checking` مانده) را می‌سازد. زمان‌های مورد 8 قبل از این اصلاح گرفته شده‌اند.
