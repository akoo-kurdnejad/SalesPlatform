# ADR-0013: Idempotency برای Commandهای ایجادکننده با Decorator و سابقه در همان تراکنش

**وضعیت:** Accepted (2026-12-04)
**تاریخ:** 2026-12-04
**تصمیم‌گیرنده:** مالک پروژه

## زمینه (Context)

- `POST /api/orders` (فاز 1، T3 و T4؛ [spec 001](../../specs/001-place-order-api/spec.md)) را سیستم‌های داخلی صدا می‌زنند،
  و در آینده Basket هنگام Checkout. فراخواننده پس از Timeout یا قطعی شبکه درخواست را تکرار می‌کند و نمی‌داند اولی ثبت شده یا نه.
  **یک خرید هرگز نباید دو سفارش بسازد.**
- الزامات Spec (پس از Clarification، 2026-12-04):
  - کلید اجباری در محدوده هر مشتری.
  - تکرار با همان محتوا همان نتیجه را می‌دهد؛ همان کلید با محتوای دیگر رد می‌شود.
  - درخواست هم‌زمان با همان کلید **منتظر اولی می‌ماند** و همان نتیجه را می‌گیرد (FR-008).
  - کلید تا وقتی سفارش هست نگه داشته می‌شود (FR-015).
  - اگر ذخیره سفارش شکست بخورد، کلید هم ثبت نمی‌شود.
- [phase-1](../plans/phase-1.md) پیشنهاد اولیه را داده بود: Decorator در Application، سابقه در همان تراکنش، و
  برای هم‌زمانی **409**، با پاک‌سازی 24 ساعته. Clarification دو مورد آخر را عوض کرد: انتظار به‌جای 409، و نگهداری به اندازه عمر سفارش.
- محدودیت‌ها:
  - Clean Architecture: Application به EF یا Npgsql وابسته نیست ([ADR-0003](0003-clean-architecture-layering.md)).
  - Cross-cutting با Decorator ([ADR-0006](0006-cqrs-command-query-handlers.md)).
  - Outbox در همان تراکنش ([ADR-0009](0009-transactional-outbox-inbox.md)).
  - Framework کوچک و بدون دانش BC ([ADR-0012](0012-framework-monorepo-project-reference.md)).
  - تک دیتابیس PostgreSQL برای هر سرویس، بدون Redis در این فاز.

## تصمیم (Decision)

**Idempotency یک Decorator عام در Framework.Application است. سابقه کلید در جدول خود سرویس و در همان `SaveChanges`
سفارش و Outbox ذخیره می‌شود. هم‌زمانی را Unique constraint خود PostgreSQL حل می‌کند.**

1. **علامت‌گذاری**: Command با `IIdempotentCommand` (`IdempotencyKey`، `IdempotencyScope`) Idempotent می‌شود.
   - برای `PlaceOrderCommand`، Scope همان `CustomerId` است. پس از Identity (فاز 5) از Token گرفته می‌شود.
   - Commandهای Idempotent در این نسخه دقیقاً یک Aggregate می‌سازند و شناسه `Guid` آن را برمی‌گردانند.
2. **Decorator**: `IdempotentCommandHandlerDecorator<TCommand, TResult>` با قید Generic، که فقط روی همین Commandها اعمال می‌شود.
   - `CqrsModule` آن را ثبت می‌کند. زنجیره: `Validation → Idempotency → Handler`.
   - درخواست نامعتبر هرگز کلید را مصرف نمی‌کند.
3. **Fingerprint**: SHA-256 روی JSON کانونی Command، بدون کلید و Scope، با Propertyهای هر Object (Command و انواع تودرتو) مرتب‌شده به ترتیب Ordinal نامشان، اقلام به ترتیب ارسال و `decimal` نرمال‌شده.
   - ترتیب تعریف Propertyها بی‌اثر است؛ تغییر نام (یا افزودن و حذف) یک Property اثرانگشت را عوض می‌کند و نسخه جدید Fingerprint می‌خواهد.
   - با پیشوند نسخه (`v1:`) ذخیره می‌شود. هرگز روی متن خام بدنه HTTP حساب نمی‌شود.
4. **ذخیره اتمیک**:
   - Decorator اگر سابقه‌ای نیابد، درخواست در انتظار را در `IdempotencyContext` (Scoped) می‌گذارد.
   - `UnitOfWork` سرویس هنگام Commit، `ResultId` را از تنها Aggregate root با وضعیت `Added` برمی‌دارد و ردیف سابقه را به همان `SaveChanges` اضافه می‌کند.
   - اگر `IdempotencyContext` سابقه در انتظار دارد ولی تعداد Aggregate rootهای `Added` **دقیقاً 1 نیست** (صفر یا بیشتر از یک)،
     `UnitOfWork` یک `InvalidOperationException` صریح می‌دهد و چیزی ذخیره نمی‌کند. هیچ انتخاب حدسی (مثلاً «اولین») انجام نمی‌شود.
     این نقض قرارداد Command Idempotent است، نه خطای فراخواننده، پس نتیجه HTTP آن 500 است.
   - نتیجه: سفارش، Outbox و سابقه یا با هم ذخیره می‌شوند یا هیچ‌کدام.
5. **جدول** `Ordering.IdempotencyRecords`:
   - ستون‌ها: `CustomerId`، `Key`، `Fingerprint`، `ResultId` و `CreatedAt`.
   - PK روی `(CustomerId, Key)`.
   - `ResultId` با FK به `Orders(Id)` و `ON DELETE CASCADE`. نگهداری «به اندازه عمر سفارش» بدون Job پاک‌سازی.
6. **هم‌زمانی**:
   - `INSERT` دوم روی PK منتظر تراکنش اول می‌ماند.
   - اگر اولی Commit شود، دومی `23505` می‌گیرد. DataAccess آن را به `IdempotencyKeyConflictException` ترجمه می‌کند.
     Decorator سابقه Commit‌شده را در Scope و `DbContext` تازه می‌خواند: Fingerprint برابر یعنی Replay، و نابرابر یعنی 422.
   - اگر اولی Rollback شود، دومی عادی ثبت می‌شود.
7. **قرارداد HTTP**:
   - هدر درخواست `Idempotency-Key`، با قالب 1 تا 64 نویسه `[A-Za-z0-9_-]` و نقض آن 400.
   - Replay همان `201`، همان `Location` و همان بدنه را برمی‌گرداند، به‌علاوه هدر اطلاعاتی `Idempotent-Replayed: true`.
   - استفاده نادرست از کلید: 422 با `type` = `urn:salesplatform:problem:idempotency-key-reused`.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **A: Decorator در Application و سابقه در همان `SaveChanges` (انتخاب‌شده)** | متوسط | اتمیک با سفارش و Outbox؛ Handler و Domain بی‌خبر؛ قابل‌استفاده برای Payment و Basket | قرارداد «یک Aggregate جدید» برای یافتن `ResultId`؛ `UnitOfWork` هر سرویس باید درخواست در انتظار را ذخیره کند |
| B: Middleware یا Endpoint filter در HTTP با Cache پاسخ | کم | مستقل از Application؛ هر Endpoint را پوشش می‌دهد | پنجره خطا بین «سفارش ثبت شد» و «پاسخ ذخیره شد»؛ اتمیک نیست؛ Cache یعنی زیرساخت جدید |
| C: مثل A، با تراکنش صریح و دو `SaveChanges` (سفارش، سپس سابقه) | متوسط | `ResultId` بعد از ذخیره سفارش معلوم است | با `EnableRetryOnFailure` به `ExecutionStrategy` نیاز دارد؛ دو رفت‌وبرگشت؛ Decorator باید تراکنش را مدیریت کند |
| D: سابقه با وضعیت «در حال پردازش» در تراکنش جدا، قبل از Handler | زیاد | درخواست هم‌زمان فوراً تشخیص داده می‌شود | انتظار (FR-008) Polling می‌خواهد؛ پاک‌سازی سابقه‌های ناتمام پس از Crash؛ اتمیک‌بودن را خودمان می‌سازیم |
| E: `pg_advisory_xact_lock` روی هش کلید، سپس بررسی و پردازش | متوسط | صف صریح؛ درخواست دوم حتی کار را شروع نمی‌کند | SQL مخصوص PostgreSQL در مسیر Application؛ Lock و Unique را هم‌زمان نگه می‌داریم |
| F: رد فوری درخواست هم‌زمان با 409 (پیشنهاد اولیه phase-1) | کم | ساده‌ترین | با Clarification (FR-008: انتظار) در تعارض است؛ فراخواننده باید Retry بنویسد |

## تحلیل Trade-off

- **A** تنها گزینه‌ای است که بدون Lock دستی، Polling یا زیرساخت جدید، هر سه الزام سخت را با یک مکانیزم برآورده می‌کند:
  اتمیک‌بودن، دقیقاً یک سفارش، و انتظار در هم‌زمانی. مکانیزم همان Unique constraint و قفل ردیف PostgreSQL است که در هر حال وجود دارد.
- آنچه از دست می‌دهیم:
  1. **انعطاف نوع نتیجه**: فعلاً فقط Commandهایی که یک Aggregate می‌سازند و `Guid` برمی‌گردانند. برای Commandهای تغییر وضعیت،
     مثل `ConfirmOrder` با Retry، این ADR کافی نیست و باید گسترش یابد: ذخیره نتیجه سریال‌شده یا اتکا به `Version`.
  2. **کار هدررفته در هم‌زمانی**: درخواست دوم تا لحظه `INSERT` کامل پردازش می‌شود (ساخت Order در حافظه) و سپس Rollback.
     برای ترافیک داخلی ناچیز است.
  3. **سابقه برای همیشه** (به اندازه عمر سفارش): رشد جدول هم‌اندازه `Orders` است، با یک ردیف کوچک برای هر سفارش.
- اتصال `ResultId` در `UnitOfWork` کمی «جادویی» است. با تست Integration صریح و `InvalidOperationException` برای صفر یا
  چند Aggregate جدید، قابل‌اعتماد و قابل‌کشف می‌ماند.

## پیامدها (Consequences)

- **آسان‌تر می‌شود:**
  - هر Command ایجادکننده جدید، مثل `CreatePayment` یا `Checkout`، فقط با پیاده‌سازی `IIdempotentCommand` و یک جدول در سرویس خودش Idempotent می‌شود.
  - Handler و Domain تغییری نمی‌کنند.
  - تست رفتار با Testcontainers قطعی است، چون رفتار انتظار و `23505` همان PostgreSQL واقعی است.
- **سخت‌تر می‌شود:**
  - Framework.Application بزرگ‌تر می‌شود (namespace `Idempotency`).
  - `UnitOfWork` و DataAccess هر سرویس باید `IIdempotencyStore`، ذخیره درخواست در انتظار و ترجمه `23505` را پیاده کنند.
    یک الگوی تکرارشونده است؛ اگر سرویس دوم آن را عیناً تکرار کرد، Base class در Framework بررسی می‌شود.
  - نام Propertyهای Command و انواع تودرتوی آن بخشی از قرارداد Fingerprint می‌شود (ترتیبشان نه). تغییر نام یعنی نسخه جدید Fingerprint.
- **باید بعداً بازبینی شود:**
  - **فاز 5 (Identity)**: Scope از Token می‌آید، نه از بدنه.
  - **Commandهای غیر ایجادکننده**: گسترش برای نتیجه غیر `Guid`.
  - **فاز 6**: زمان انتظار درخواست هم‌زمان زیر بار (SC-005) و نیاز احتمالی به سقف انتظار کوتاه‌تر از Command timeout.
  - اگر سفارش‌ها Archive یا حذف فیزیکی شوند، Cascade سابقه‌ها را هم حذف می‌کند. این رفتار مطلوب است، ولی باید آگاهانه بماند.

## اقدامات (Action Items)

- [x] پذیرش این ADR توسط مالک پروژه (Proposed → Accepted، 2026-12-04)
- [x] `Framework.Application.Idempotency`، شامل:
  - `IIdempotentCommand`
  - `IdempotencyFingerprint`
  - `IdempotencyContext`
  - `IIdempotencyStore`
  - Decorator
  - دو Exception
  - ثبت Decorator در `CqrsModule`
- [x] `PlaceOrderCommand : IIdempotentCommand`؛ قاعده کلید در Validator
- [x] `IdempotencyRecord`، Configuration، Migration `AddIdempotencyRecords`؛ `UnitOfWork` و `IdempotencyStore` در Ordering.DataAccess
- [x] Endpoint: هدر `Idempotency-Key` → Command؛ `Idempotent-Replayed` در Replay
- [x] تست‌ها:
  - Fingerprint (Framework)
  - زنجیره Decorator (CompositionRoot)
  - تکرار پشت‌سرهم و 10 درخواست هم‌زمان
  - محتوای متفاوت
  - شکست ذخیره (Testcontainers)
  - `UnitOfWork` با سابقه در انتظار و صفر یا دو Aggregate root `Added`: `InvalidOperationException` و هیچ ردیفی ذخیره نمی‌شود
- [x] به‌روزرسانی `docs/plans/phase-1.md` (T4: انتظار به‌جای 409، نگهداری به اندازه عمر سفارش)
- [x] به‌روزرسانی `CLAUDE.md` پس از پیاده‌سازی
- قرارداد خطای HTTP (URNها، 422 برای استفاده نادرست از کلید) در [ADR-0017](0017-api-error-contract-problem-details.md) است.
