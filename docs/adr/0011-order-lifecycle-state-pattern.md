# ADR-0011: مدل‌سازی چرخه عمر سفارش با State Pattern

**وضعیت:** Accepted — با **Amendment 1** (2026-12-03): مکانیزم بازسازی State تغییر کرد، **Amendment 2** (2026-12-04): Exception جدا برای وضعیت بدون کلاس State، و **Amendment 3** (2026-12-17، Accepted توسط مالک): تکرار گذار به وضعیت فعلی، و **Amendment 4** (2026-12-24، Accepted توسط مالک): دلیل لغو و رد در خود سفارش (همه در انتهای همین سند). خودِ State Pattern همچنان برقرار است.
**تاریخ:** 2026-11-20 (بازسازی‌شده در 2026-11-29)
**تصمیم‌گیرنده:** مالک پروژه

## زمینه
سفارش وضعیت‌های متعدد دارد (`OrderStatus`: Pending، StockReserved، AwaitingPayment، PaymentSuccess/Failed، StockFailed، Confirmed، Shipped، Completed، Cancelled، Rejected)
و هر عمل (افزودن قلم، تأیید، لغو، رد) فقط در بعضی وضعیت‌ها مجاز است. با اضافه شدن Saga، این قواعد بیشتر و پیچیده‌تر می‌شوند.

## تصمیم
- هر وضعیت یک کلاس `internal` مشتق از `OrderState` است (`PendingOrderState`، `ConfirmedOrderState`…).
- کلاس پایه برای هر عمل (`AddItem`، `Confirm`، `Cancel`، `Reject`) پیش‌فرض `DomainException` پرتاب می‌کند. هر State فقط عمل‌های مجاز خودش را Override می‌کند.
- متدهای عمومی `Order` کار را به `_state` می‌سپارند. انتقال با `Order.SetState` انجام می‌شود که **هم `_state` و هم `Status` را** به‌روز می‌کند.
  Domain event فقط وقتی ثبت می‌شود که وضعیت واقعاً تغییر کرده باشد.
- در دیتابیس فقط `Status` (رشته) ذخیره می‌شود. پس از بارگذاری، Repository با `Order.RestoreState(Status)` شیء State را بازسازی می‌کند.

## گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **State Pattern (انتخاب‌شده)** | متوسط | قواعد هر وضعیت یک جا؛ وضعیت جدید = کلاس جدید | کلاس‌های زیاد؛ بازسازی State بعد از بارگذاری لازم است |
| `switch`/`if` روی `Status` در هر متد | کم | ساده برای چند وضعیت | با رشد وضعیت‌ها قواعد پخش و تکراری می‌شوند |
| کتابخانه State machine (مثلاً Stateless) | کم–متوسط | جدول انتقال صریح و قابل نمایش | وابستگی بیرونی در Domain (نقض [ADR-0003](0003-clean-architecture-layering.md)) |

## پیامدها
- **آسان‌تر:** هر انتقال مجاز/غیرمجاز با تست واحد پوشش داده شده (۸ تست در `OrderTests`). رفتار جدید = متد virtual در `OrderState` + Override در Stateهای مجاز.
- **سخت‌تر:** فراموش کردن `RestoreState` بعد از بارگذاری یعنی رفتار Pending روی سفارش غیر-Pending. فعلاً فقط `OrderRepository.GetByIdAsync` آن را صدا می‌زند.
  درس گرفته‌شده: نسخه اول `SetState` فقط `_state` را تغییر می‌داد و `Status` ثابت می‌ماند.
- **بازبینی:** وضعیت‌های `StockReserved`، `AwaitingPayment`، `PaymentSuccess`، `PaymentFailed` و `StockFailed` **کلاس State ندارند** و `RestoreState` برایشان خطا می‌دهد.
  باید قبل از اینکه Saga این وضعیت‌ها را بنویسد اضافه شوند. انتقال `Shipped`/`Completed` هم هنوز هیچ عملی ندارد.

## اقدامات
- [x] Stateهای Pending، Confirmed، Cancelled، Rejected، Shipped، Completed و تست انتقال‌ها
- [ ] Stateهای مربوط به Saga (رزرو موجودی و پرداخت) همراه با ADR Saga
- [ ] (اختیاری) بازسازی خودکار State با EF materialization interceptor به‌جای صدا زدن دستی در Repository

---

## Amendment 1 (2026-12-03): بازسازی Lazy State از Status

**وضعیت:** Accepted
**تصمیم‌گیرنده:** مالک پروژه
**مرجع:** [فاز 1 / T1](../plans/phase-1.md) (آیتم 1.9 در [ROADMAP](../ROADMAP.md))
**دامنه:** فقط بند آخر «تصمیم» (بازسازی State پس از بارگذاری) و پیامدهای مرتبط با آن. تصمیم اصلی (State Pattern، کلاس State به ازای هر وضعیت، `SetState`) تغییری نکرده است.

### زمینه
در نسخه اولیه، EF سفارش را با سازنده بدون پارامتر می‌ساخت. فیلد `_state` با مقدار پیش‌فرض `PendingOrderState` پر می‌شد و فقط `OrderRepository.GetByIdAsync` با `RestoreState(Status)` آن را اصلاح می‌کرد. این طراحی سه مشکل داشت:
- **هر مسیر بارگذاری دیگر State غلط می‌داد.** Query مستقیم روی `DbSet`، `AsNoTracking`، بارگذاری بدون Repository یا در Query handlerهای آینده (T5) سفارش را با رفتار Pending برمی‌گرداند، بدون هیچ خطایی. مثلاً سفارش لغوشده دوباره قابل تأیید بود.
- **درستی Domain به زیرساخت وابسته بود.** قانون Domain («رفتار سفارش تابع وضعیت آن است») فقط وقتی برقرار بود که لایه Persistence یادش بماند یک متد را صدا بزند.
- **`RestoreState` عمومی بود.** هر کدی می‌توانست `_state` را جدا از `Status` تغییر دهد و این دو را ناهماهنگ کند. Annotation `OrderStateRestoration` در EF هم هیچ اثری نداشت و فقط این تصور را ایجاد می‌کرد که بازسازی خودکار است.

### تصمیم (جایگزین بند آخر «تصمیم»)
- `Status` تنها منبع حقیقت وضعیت است و تنها چیزی است که ذخیره می‌شود.
- شیء State **داخل خود Aggregate و به‌صورت Lazy** از `Status` ساخته می‌شود:
  ```csharp
  private OrderState? _state;                                          // Map نمی‌شود
  private OrderState State => _state ??= OrderState.From(Status);
  ```
  همه رفتارها (`AddItem`، `Confirm`، `Cancel`، `Reject`) از `State` استفاده می‌کنند.
- نگاشت `OrderStatus` به کلاس State در `OrderState.From` (`internal`) متمرکز است.
- `Order.RestoreState` و Annotation `OrderStateRestoration` حذف شدند. Repository دیگر هیچ مسئولیتی درباره State ندارد.
- انتقال وضعیت فقط با `Order.SetState` (`internal`) انجام می‌شود که `_state` و `Status` را با هم تغییر می‌دهد (بدون تغییر نسبت به تصمیم اصلی).

### گزینه‌های بررسی‌شده

| گزینه | پیچیدگی | مزایا | معایب |
|---|---|---|---|
| **(الف) مشتق‌کردن Lazy داخل Aggregate (انتخاب‌شده)** | کم | صفر وابستگی به زیرساخت؛ هر مسیر بارگذاری (Tracking، NoTracking، با یا بدون `Include`) درست کار می‌کند؛ Domain خودکفا است و با تست واحد خالص قابل آزمون | یک Indirection کوچک (`State` به‌جای `_state`)؛ ساخت State در اولین فراخوانی |
| (ب) `IMaterializationInterceptor` در EF | متوسط | خودکار برای همه Queryها؛ Aggregate دست نمی‌خورد | قانون Domain به EF گره می‌خورد (در تضاد با [ADR-0003](0003-clean-architecture-layering.md))؛ هر Provider یا مسیر غیر EF (مثلاً Dapper در Read side) دوباره باید آن را پیاده کند؛ تست آن به EF نیاز دارد |
| (ج) نگه‌داشتن `RestoreState` در Repository | خیلی کم | بدون تغییر | همان باگ ساکت برای هر مسیر بارگذاری دیگر؛ وابستگی Domain به نظم فراخواننده |

### پیامدها
- **آسان‌تر:**
  - Query handlerها (T5) و هر کد آینده می‌توانند سفارش را از هر مسیری بارگذاری کنند، بدون دانستن چیزی درباره State.
  - راهی برای ناهماهنگ کردن `_state` و `Status` از بیرون Aggregate باقی نمانده است.
- **تغییر رفتار برای وضعیت‌های بدون کلاس State** (`StockReserved`، `AwaitingPayment`، `PaymentSuccess`، `PaymentFailed`، `StockFailed`):
  - قبلاً **بارگذاری** سفارش در Repository خطا می‌داد. حالا بارگذاری موفق است و `DomainException` («Unsupported order status») فقط هنگام اجرای **یک رفتار** رخ می‌دهد.
  - مسیرهای فقط‌خواندنی (نمایش سفارش) برای این وضعیت‌ها کار می‌کنند. بند «بازبینی» تصمیم اصلی همچنان معتبر است: این Stateها باید قبل از اینکه Saga این وضعیت‌ها را بنویسد اضافه شوند (فاز 4).
- **قاعده جدید:** کد Domain نباید `_state` را مستقیم بخواند یا بنویسد (به‌جز `SetState`). همیشه از `State` استفاده می‌شود.
- **منسوخ:** بند «سخت‌تر» تصمیم اصلی («فراموش کردن `RestoreState`…») دیگر صدق نمی‌کند. اقدام «(اختیاری) بازسازی خودکار State با EF materialization interceptor» هم کنار گذاشته شد (گزینه ب بالا).

### اعتبارسنجی
- **Domain:** سفارش دقیقاً به روش EF ساخته می‌شود (سازنده خصوصی و Setter خصوصی `Status`، بدون Repository) و همه ۲۴ ترکیب وضعیت × عملیات و ۵ وضعیت Saga تست می‌شوند (`MaterializedOrderStateTests`).
- **PostgreSQL واقعی:** بارگذاری با هر وضعیت از سه مسیر (Repository، Query بدون `Include`، `AsNoTracking` با `Include`) و بررسی رفتار (`OrderConcurrencyPostgresTests`).

### مرتبط (خارج از دامنه این ADR)
در همان Task، Optimistic concurrency با `Order.Version` و افزایش آن برای هر تغییر در Aggregate اضافه شد.
چون `AggregateRoot` در Framework خاصیت `Version` ندارد، فعلاً در `Order` تعریف شده است. اگر به Framework منتقل شود (پیشنهاد: Framework 1.1.0)، آن تصمیم ADR جداگانه می‌گیرد.

### اقدامات
- [x] `OrderState.From` و `State` Lazy در `Order`؛ حذف `RestoreState` و `OrderStateRestoration`
- [x] تست بارگذاری با هر وضعیت (Domain و PostgreSQL)
- [ ] Stateهای Saga (بدون تغییر نسبت به تصمیم اصلی، فاز 4)

## Amendment 2 (2026-12-04): Exception جدا برای وضعیت بدون کلاس State

**وضعیت:** Accepted
**تصمیم‌گیرنده:** مالک پروژه
**مرجع:** [فاز 1 / T3](../plans/phase-1.md) (Backlog T1)، [spec 001](../../specs/001-place-order-api/spec.md)، [ADR-0017](0017-api-error-contract-problem-details.md)
**دامنه:** فقط نوع Exception در `OrderState.From`. State Pattern، Lazy state (Amendment 1) و `SetState` تغییری نمی‌کنند.

### زمینه
Amendment 1 می‌گوید برای وضعیت‌های بدون کلاس State، `DomainException` («Unsupported order status») هنگام اجرای یک رفتار رخ می‌دهد.
ADR-0017 هر `DomainException` را به **422** (نقض قاعده کسب‌وکار) نگاشت می‌کند. اما این وضعیت خطای داده یا برنامه است، نه خطای کلاینت:
کلاینت با تغییر درخواست نمی‌تواند آن را حل کند.

### تصمیم
- نوع جدید `UnsupportedOrderStatusException` در `Ordering.Domain` (`Models/Orders/Exception`) که **از `DomainException` مشتق نمی‌شود**.
- `OrderState.From` برای وضعیت‌های بدون کلاس State آن را پرتاب می‌کند (پیام انگلیسی: `Unsupported order status '{status}'.`).
- نتیجه HTTP طبق ADR-0017: **500** (`urn:salesplatform:problem:internal-error`)، بدون جزئیات داخلی.

### پیامدها
- بند «تغییر رفتار برای وضعیت‌های بدون کلاس State» در Amendment 1 همچنان برقرار است؛ فقط نوع Exception عوض شده است.
- تست‌هایی که این حالت را بررسی می‌کنند (`MaterializedOrderStateTests`، `OrderConcurrencyTests`) نوع جدید را انتظار دارند.

### اقدامات
- [x] `UnsupportedOrderStatusException` و تغییر `OrderState.From`
- [x] به‌روزرسانی تست‌های Domain و PostgreSQL

## Amendment 3 (2026-12-17): تکرار گذار به وضعیت فعلی، موفقیت بی‌اثر است

**وضعیت:** Accepted (2026-12-17، مالک)
**تصمیم‌گیرنده:** مالک پروژه
**مرجع:** [فاز 1 / T5](../plans/phase-1.md)، [spec 002](../../specs/002-order-queries-lifecycle/spec.md) (Clarifications و FR-011)، [ADR-0013](0013-idempotent-commands.md)
**دامنه:** فقط رفتار `Confirm` در `ConfirmedOrderState` و `Cancel` در `CancelledOrderState`. State Pattern، پیش‌فرض `DomainException` در کلاس پایه،
`SetState`، Lazy state (Amendment 1) و `UnsupportedOrderStatusException` (Amendment 2) تغییری نمی‌کنند.

### زمینه
- طبق تصمیم اصلی، هر عملی که State آن را Override نکند `DomainException` می‌دهد. پس تأیید سفارش تأییدشده و لغو سفارش لغوشده امروز خطا هستند.
- با T5 این دو عمل از HTTP در دسترس قرار می‌گیرند. فراخواننده پس از Timeout درخواست را تکرار می‌کند و نمی‌داند اولی انجام شده یا نه.
  خطای 422 به او می‌گوید درخواست پذیرفته نشده، در حالی که نتیجه‌ای که می‌خواست حاصل شده است.
- ADR-0013 فقط Commandهای ایجادکننده را پوشش می‌دهد.

### تصمیم
1. `ConfirmedOrderState.Confirm` و `CancelledOrderState.Cancel` بدون Exception و بدون تغییر برمی‌گردند.
2. در این حالت وضعیت، `Version` و Outbox ثابت می‌مانند و **رویداد دومی ثبت نمی‌شود**.
3. در لغو تکراری، دلیل جدید نادیده گرفته می‌شود و دلیل لغو اول معتبر می‌ماند.
4. هر گذار غیرمجاز دیگر مثل قبل `DomainException` می‌دهد: مثلاً لغو سفارش ارسال‌شده یا تأیید سفارش لغوشده.
5. `Reject` تغییر نمی‌کند، چون از بیرون در دسترس نیست. همراه Saga (فاز 4) بررسی می‌شود.
6. برای لغو و تأیید `Idempotency-Key` لازم نیست. وضعیت فعلی سفارش تکرار را نشان می‌دهد، پس ADR-0013 گسترش نمی‌یابد.
7. **ترتیب بررسی در Command Handler** (بعد از بارگذاری سفارش):
   1. سفارش از قبل در وضعیت هدف است → موفقیت بی‌اثر. `ExpectedVersion` **نادیده گرفته می‌شود**، حتی اگر قدیمی باشد.
   2. `ExpectedVersion` آمده و با `order.Version` نمی‌خواند → 412.
   3. انتقال از وضعیت فعلی مجاز نیست → 422.

   Handler وضعیت را فقط برای کنار گذاشتن بررسی نسخه می‌خواند. خود بی‌اثر بودن، قاعده State است (بند 1).

### گزینه‌ها
| گزینه | مزایا | معایب |
|---|---|---|
| **بی‌اثر در خود State (انتخاب‌شده)** | تکرار امن بدون ذخیره اضافه؛ قاعده در Aggregate می‌ماند و برای هر فراخواننده‌ای برقرار است | فراخواننده از پاسخ نمی‌فهمد تغییر را خودش انجام داده یا از قبل بوده |
| خطا برای تکرار (رفتار امروز) | هر فراخوانی اضافه دیده می‌شود | فراخواننده بعد از Timeout خطای گمراه‌کننده می‌گیرد |
| بررسی وضعیت در Command Handler | Domain تغییر نمی‌کند | قاعده چرخه عمر از Aggregate بیرون می‌رود و Saga باید آن را تکرار کند |
| `Idempotency-Key` طبق ADR-0013 | یکسان با ثبت سفارش | گسترش ADR-0013 و ذخیره سابقه، برای چیزی که وضعیت خودش نشان می‌دهد |

برای تکرار با `If-Match` قدیمی (بند 7):

| گزینه | مزایا | معایب |
|---|---|---|
| **موفقیت بی‌اثر وقتی سفارش در وضعیت هدف است (انتخاب‌شده، مالک، 2026-12-17)** | تکرار امن است، چه با `If-Match` و چه بدون آن؛ RFC 9110 بخش 13.1.1 پاسخ 2xx را وقتی تغییر قبلاً اعمال شده مجاز می‌داند | فراخواننده از Status نمی‌فهمد سفارش از نسخه او جلوتر رفته؛ `ETag` پاسخ نسخه فعلی را نشان می‌دهد |
| 412 همیشه، با مقایسه نسخه قبل از هر چیز (رد شد) | ساده‌ترین قاعده؛ هر نسخه قدیمی رد می‌شود | لغو موفق خودش نسخه را زیاد می‌کند. پس اگر پاسخ گم شود، تکرار **همان** درخواست خطا می‌گیرد، با این‌که نتیجه خواسته‌شده حاصل شده است. این همان مشکلی است که این Amendment حل می‌کند، فقط برای فراخواننده محتاط‌تر |

### پیامدها
- **مثبت:** فراخواننده می‌تواند لغو و تأیید را بدون نگرانی تکرار کند. برای هر گذار دقیقاً یک رویداد ثبت می‌شود.
- **منفی:** دلیل دوم بی‌صدا نادیده گرفته می‌شود. این در قرارداد API نوشته شده است.
- **نکته:** `If-Match` فقط وقتی سنجیده می‌شود که درخواست واقعاً بخواهد وضعیت را عوض کند. قالب نادرست آن همچنان 400 است
  ([ADR-0017](0017-api-error-contract-problem-details.md)، Amendment 2).
- **بازبینی (فاز 4، همراه Saga):**
  - Saga ممکن است برای گذارهای خودش همین رفتار را بخواهد.
  - موفقیت بی‌اثر فقط وقتی است که سفارش **دقیقاً** در وضعیت هدف باشد. اگر تأیید موفق باشد، پاسخ گم شود و Saga سفارش را جلوتر ببرد،
    تکرار همان درخواست 412 (با `If-Match` قدیمی) یا 422 (بدون آن) می‌گیرد، با این‌که تأیید انجام شده است.

### اعتبارسنجی
- **Domain:** جدول وضعیت × عملیات در `MaterializedOrderStateTests`؛ تکرار، رویداد دوم نمی‌سازد.
- **PostgreSQL واقعی:** تکرار از HTTP، بدون `If-Match` و با `If-Match` قدیمی: 200، `Version` ثابت و یک ردیف Outbox با دلیل اول.
- **ترتیب بررسی:** نسخه ناهماهنگ و وضعیت غیر هدف → 412؛ انتقال نامجاز با نسخه درست → 422.

### اقدامات
- [x] پذیرش این Amendment توسط مالک پروژه (Proposed → Accepted، 2026-12-17)
- [x] Override در `ConfirmedOrderState` و `CancelledOrderState`
- [x] به‌روزرسانی تست‌هایی که برای این دو حالت `DomainException` انتظار دارند
- [x] ترتیب بررسی بند 7 در دو Command Handler
- [x] به‌روزرسانی DoD بخش T5 در `docs/plans/phase-1.md` (لغو سفارش لغوشده: موفقیت بی‌اثر)

## Amendment 4 (2026-12-24): دلیل لغو و رد در خود سفارش

**وضعیت:** Accepted (2026-12-24، مالک)
**تصمیم‌گیرنده:** مالک پروژه
**مرجع:** ردیف Backlog «ذخیره دلیل لغو و رد» در [فاز 1](../plans/phase-1.md)، [ADR-0009](0009-transactional-outbox-inbox.md)، [ADR-0006](0006-cqrs-command-query-handlers.md)
**دامنه:** فقط محل نگه‌داری دلیل لغو و رد. State Pattern، `SetState`، Lazy state (Amendment 1)، `UnsupportedOrderStatusException` (Amendment 2)
و بی‌اثر بودن تکرار (Amendment 3) تغییری نمی‌کنند. `Status` همچنان تنها منبع حقیقت **وضعیت** است؛ دلیل، داده سفارش است، نه بخشی از State.
جمله «دلیل فقط در رویداد است» (توضیح بند 3 Amendment 3) با این Amendment منسوخ می‌شود؛ خود بند 3 (دلیل اول معتبر می‌ماند) برقرار است.

### زمینه
- دلیل لغو و رد امروز فقط در Payload رویداد (`OrderCancelledDomainEvent`، `OrderRejectedDomainEvent`) در `Ordering.OutboxMessages` است.
- Outbox صف موقت تحویل است (ADR-0009). با پاک‌سازی آن (فاز 2.4) دلیل برای همیشه گم می‌شود و خواندن سفارش هم نمی‌تواند آن را نشان دهد.
- `Reject` از Saga (فاز 4) صدا زده می‌شود و Validator ندارد؛ پس قاعده دلیل نمی‌تواند فقط در Validator لغو باشد.

### تصمیم
1. **یک ستون مشترک:** `Ordering.Orders."ClosureReason"`، `character varying(500)`، nullable. در Domain: `Order.ClosureReason` (`string?`) و
   ثابت `Order.MaxClosureReasonLength = 500`. نوع دلیل (لغو یا رد) از `Status` معلوم است، چون هر دو وضعیت نهایی‌اند و با هم رخ نمی‌دهند.
2. **قاعده در Aggregate:** `Order.Cancel` و `Order.Reject` دلیل را Trim می‌کنند؛ خالی یا فقط فاصله یعنی `null`.
   بیش از 500 نویسه (بعد از Trim) `DomainException` می‌دهد، پیش از بررسی State. این قاعده برای هر فراخواننده‌ای، از جمله Saga، برقرار است.
3. **ثبت فقط در گذار واقعی:** `ClosureReason` فقط وقتی نوشته می‌شود که وضعیت واقعاً به Cancelled یا Rejected برود. در لغو تکراری (Amendment 3)
   دلیل اول می‌ماند و چیزی تغییر نمی‌کند. گذار Confirmed → Cancelled هم دلیل را ثبت می‌کند.
4. **رویدادها:** ساختار Payload تغییر نمی‌کند. رویداد همان دلیل نرمال‌شده‌ای را دارد که ذخیره می‌شود.
5. **Validator لغو می‌ماند:** خطای طول برای فراخواننده HTTP همچنان 400 است (`CancelOrderCommandValidator.MaxReasonLength` = `Order.MaxClosureReasonLength`).
   نرمال‌سازی تکراری Handler حذف می‌شود؛ Aggregate تنها جای آن است.
6. **خواندن:** `GET /api/orders/{id}` فیلد `closureReason` (رشته یا `null`) را برمی‌گرداند. فهرست سفارش‌ها آن را ندارد.
   `OrderReadRow` و قرارداد OpenAPI در همان تغییر به‌روز می‌شوند.
7. **Migration:** ستون nullable اضافه می‌شود، سپس سفارش‌های موجود با SQL از رویدادهای لغو و رد در Outbox پر می‌شوند:
   - فقط سفارش با `Status` = Cancelled از `OrderCancelledDomainEvent` و با `Status` = Rejected از `OrderRejectedDomainEvent`؛ اگر چند رویداد باشد، قدیمی‌ترین.
   - همان نرمال‌سازی Domain (Trim، خالی → `null`) و برش به 500 نویسه، تا داده قدیمی هرگز Migration را نشکند.
   - فقط ردیف‌هایی که `ClosureReason` آن‌ها `null` است و دلیل غیر `null` دارند؛ پس اجرای دوباره هیچ ردیفی را تغییر نمی‌دهد.
   - `Version` تغییر نمی‌کند: backfill تغییر سفارش نیست، انتقال داده موجود است و ETag فراخواننده‌ها نباید باطل شود.

### گزینه‌ها
| گزینه | مزایا | معایب |
|---|---|---|
| **یک ستون مشترک `ClosureReason` (انتخاب‌شده)** | یک ستون و یک فیلد؛ قاعده یکسان برای هر دو؛ نوع از `Status` معلوم است | نام عمومی‌تر است؛ اگر روزی وضعیتی هم لغو و هم رد شود، یا دلیل دیگری لازم شود، باید جدا شود |
| دو ستون `CancellationReason` و `RejectionReason` (رد شد) | نام صریح | همیشه یکی از دو ستون خالی است؛ دو فیلد در API برای یک مفهوم |
| نگه‌داشتن دلیل فقط در Outbox (وضع فعلی) | بدون تغییر | با پاک‌سازی Outbox گم می‌شود؛ خواندن سفارش به جدول تحویل وابسته می‌شود |
| قاعده فقط در Validator | بدون تکرار | `Reject` از Saga بدون محافظ می‌ماند و طول ستون با خطای دیتابیس (500) نقض می‌شود |
| backfill در کد (#C) به‌جای SQL | استفاده از Deserializer واقعی | Migration به کد Domain/JSON نسخه امروز وابسته می‌شود و کند است؛ SQL در همان تراکنش Migration اجرا می‌شود |

### پیامدها
- **مثبت:** دلیل با پاک‌سازی Outbox گم نمی‌شود؛ فراخواننده دلیل را با خواندن سفارش می‌بیند؛ `Reject` هم محافظت می‌شود.
- **منفی:**
  - قاعده طول در دو جا اعمال می‌شود (Validator برای 400 و Aggregate برای بقیه)؛ ثابت مشترک فقط عدد را هم‌گام نگه می‌دارد.
  - backfill به شکل امروز Payload وابسته است (`orderId.value`، `reason`) و به `EventType` (نام کامل کلاس). تغییر نام رویداد یا Namespace آن،
    اجرای دوباره backfill روی داده قدیمی را بی‌اثر می‌کند (بدون خطا).
  - backfill کل `OutboxMessages` را می‌خواند و در همان تراکنش `ADD COLUMN` اجرا می‌شود؛ پس قفل `ACCESS EXCLUSIVE` جدول `Orders` تا پایان backfill
    می‌ماند و خواندن و نوشتن سفارش‌ها منتظر می‌مانند. با حجم امروز (بدون Production) پذیرفته شد، چون Migration اتمی می‌ماند.
    اجرای جدا (`suppressTransaction`) قفل را کوتاه می‌کرد، ولی اگر backfill شکست بخورد، ستون می‌ماند و اجرای دوباره Migration خطا می‌دهد.
    روی Outbox بزرگ باید backfill به یک Migration یا اسکریپت دسته‌ای جدا منتقل شود.
  - دلیل بلندتر از 500 نویسه در Outbox قدیمی بریده می‌شود (Validator از قبل آن را رد می‌کرد، پس انتظار نمی‌رود رخ دهد).
  - Down ستون را حذف می‌کند. دلیل‌ها تا وقتی Outbox پاک نشده از آن قابل بازسازی‌اند، بعد از آن نه.
  - با 500 نویسه، دلیل در پاسخ GET می‌آید؛ تا فاز 5 (هویت) هر فراخواننده‌ای می‌تواند آن را بخواند (همان وضع بقیه داده سفارش).
- **بازبینی:** همراه Saga (فاز 4): آیا `Reject` باید مثل لغو تکرار بی‌اثر داشته باشد، و آیا دلیل رد کد ماشینی هم لازم دارد.

### اعتبارسنجی
- **Domain:** Trim، خالی → `null`، سقف 500 برای لغو و رد؛ ثبت فقط در گذار؛ لغو تکراری دلیل اول را نگه می‌دارد؛ رویداد همان دلیل ذخیره‌شده را دارد.
- **Read model:** `ReadRowModelTests` ستون جدید را با مدل نوشتن مقایسه می‌کند؛ `has-pending-model-changes` خالی است.
- **API:** `GET /api/orders/{id}` بعد از لغو با و بدون دلیل؛ فهرست `closureReason` ندارد؛ سند OpenAPI فیلد nullable را دارد.
- **PostgreSQL واقعی (Testcontainers):** دیتابیس تا Migration قبلی بالا می‌آید، سفارش‌های لغوشده و ردشده با رویداد Outbox واقعی درج می‌شوند،
  Migration جدید اجرا می‌شود؛ دلیل‌ها درست منتقل می‌شوند، `Version` ثابت می‌ماند و اجرای دوباره backfill و Down/Up بی‌ضرر است.

### اقدامات
- [x] پذیرش توسط مالک پروژه (2026-12-24)
- [x] `Order.ClosureReason`، نرمال‌سازی و سقف در `Cancel`/`Reject`
- [x] ستون، `OrderReadRow`، DTO، پاسخ GET و قرارداد OpenAPI
- [x] Migration `AddOrderClosureReason` با backfill و تست آن روی PostgreSQL
