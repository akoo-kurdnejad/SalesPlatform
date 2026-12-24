# Research: خواندن سفارش‌ها و لغو و تأیید سفارش

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-17

هر بخش: تصمیم، دلیل، و گزینه‌های ردشده. تصمیم‌هایی که مالک از قبل گرفته با «(مالک)» مشخص‌اند. هیچ مورد `NEEDS CLARIFICATION` نمانده است.

«آزمایش» یعنی یک پروژه موقت بیرون از ریپو روی مدل واقعی Ordering (2026-12-17، EF Core 10.0.0، ArchUnitNET 0.13.5). SQL و عملیات
Migration تولید و خوانده شدند، ولی روی دیتابیس اجرا نشدند. اجرای واقعی با تست‌های Integration است.

## R1. Query Bus و ثبت Handlerها

- **Decision** (مالک): `AutofacQueryBus` در `Framework.Application.Autofac`، هم‌الگو با `AutofacCommandBus`: یک `Resolve` از
  `IQueryHandler<TQuery, TResult>` و اجرای `HandleAsync`. Interfaceهای موجود تغییر نمی‌کنند.
  - `CqrsModule` این‌ها را ثبت می‌کند: `IQueryBus` و Decorator اعتبارسنجی Query. Validatorها همین حالا Scan می‌شوند.
  - `OrderingPersistenceModule` اسمبلی DataAccess را برای `IQueryHandler<,>` Scan می‌کند.
- **Rationale**: Handlerها در DataAccess هستند و `CqrsModule` فقط اسمبلی Application را می‌شناسد. هر لایه Handlerهای خودش را ثبت می‌کند.
  Decorator در Autofac روی همه ثبت‌های Container اعمال می‌شود، پس محل ثبت Handler مهم نیست. `CompositionRootTests` این را قطعی می‌کند.
- **Alternatives considered**:
  - دادن چند اسمبلی به `CqrsModule`: ماژول Application باید DataAccess را بشناسد، که خلاف جهت وابستگی است.
  - ثبت دستی هر Handler: فراموش می‌شود و با الگوی Command فرق دارد.

## R2. منبع Query: ردیف خواندنی، نه `DbSet<Order>`

- **Decision**: دو نوع `internal` در `Ordering.DataAccess/Queries` به نام `OrderReadRow` و `OrderItemReadRow`، فقط با نوع‌های ساده
  (`Guid`، `string`، `decimal`…). در همان `OrderingDbContext` با `ToView("Orders", "Ordering")` و `ToView("OrderItems", "Ordering")` نگاشت
  می‌شوند. Handler از `context.Set<OrderReadRow>().AsNoTracking()` شروع و با `Select` مستقیم به DTO تبدیل می‌کند.
- **Rationale**:
  - تصمیم‌های مالک می‌گویند Handler مستقیم با DbContext و `Select` کار کند **و** به نوع `Order` وابسته نباشد. با `context.Orders`
    این دو هم‌زمان ممکن نیستند: نوع آن `DbSet<Order>` و عبارت آن `Expression<Func<Order, …>>` است.
  - آزمایش نشان داد: قاعده ArchUnitNET برای Handler روی `context.Orders` شکست می‌خورد و برای Handler روی ردیف خواندنی سبز است،
    حتی داخل متد `async` و Lambda.
  - آزمایش نشان داد: `ToView` روی نام جدول موجود، هیچ عملیات Migration نمی‌سازد. تنها عملیات، Index بخش R7 بود.
  - `Status` در ردیف `string` است، پس هر وضعیت ذخیره‌شده خوانده می‌شود (FR-008)، حتی اگر کد هنوز آن را نشناسد.
  - EF نمی‌تواند به اعضای Property دارای Value converter در Query دسترسی دهد
    ([محدودیت‌ها](https://learn.microsoft.com/ef/core/modeling/value-conversions#limitations)). ردیف با `Guid` ساده این مشکل را ندارد.
- **شرایط پذیرش** (پوشه جدا، تست ناهماهنگی دو لایه): [plan.md](plan.md#شرایط-ردیفهای-خواندنی).
- **Alternatives considered**:
  - `context.Orders.Select(...)`: SQL درستی می‌سازد و Aggregate را نمی‌سازد، ولی SC-001 را رد می‌کند.
  - Map کردن دو نوع به یک جدول با `ToTable`: EF برای اشتراک جدول، رابطه بین دو نوع می‌خواهد و مدل نوشتن را درگیر می‌کند.
  - `DbContext` دوم فقط برای خواندن: جداسازی کامل‌تر، با ثبت، پیکربندی و Health check جدا. برای دو Query زیاد است. اگر تعداد Queryها زیاد شد بازبینی شود.
  - `Database.SqlQuery<T>` یا Dapper: SQL دستی، و Dapper وابستگی جدید.
  - متدی که `IQueryable` را از `Order` می‌سازد و Handler آن را صدا می‌زند: آزمون سبز می‌شود ولی وابستگی فقط پنهان شده است.

## R3. آزمون معماری SC-001

- **Decision** (مالک): قاعده‌ای در `Ordering.ArchitectureTests`: هیچ کلاسی که `IQueryHandler<,>` را پیاده می‌کند به `Order` وابسته نباشد.
  سه بخش دارد:
  1. خود قاعده، روی `Order`، `OrderItem` و `IOrderRepository`.
  2. بررسی این‌که مجموعه Query Handlerها خالی نیست، تا قاعده بی‌محتوا سبز نشود.
  3. Self-test: همان قاعده روی `OrderRepository` **باید** شکست بخورد.
- **Rationale**: الگوی موجود پروژه (`LayerDependencyTests`) برای هر قاعده Self-test دارد. `Framework.Application` هم باید در معماری بارگذاری شود.
- **Alternatives considered**: بررسی زمان اجرا با `ChangeTracker`: فقط مسیر تست‌شده را ثابت می‌کند. به‌عنوان مکمل، تست Integration نسخه و رویداد قبل و بعد از خواندن را مقایسه می‌کند.

## R4. شکل ETag و If-Match

- **Decision** (مالک): ETag قوی از `Version` به شکل `"3"`. `If-Match` اختیاری روی cancel و confirm. قالب نامعتبر → 400.
  - قالب پذیرفته‌شده دقیقاً: علامت نقل، عدد صحیح مثبت بدون صفر ابتدایی که در `long` جا شود، علامت نقل.
  - `W/"3"`، `*`، `"1", "2"`، `3`، `"abc"`، `"0"` و مقدار خالی → 400 با خطا زیر کلید `If-Match` و پیام فارسی.
  - پاسخ موفق cancel و confirm هم `ETag` نسخه جدید را دارد، تا برای گام بعد خواندن دوباره لازم نباشد.
  - تبدیل هدر به `long?` در WebApi است. هدر بدقالب همان `ValidationException` اعتبارسنجی را می‌سازد و از Handler موجود عبور می‌کند.
- **Rationale**:
  - هر تغییر در Aggregate نسخه را زیاد می‌کند (`AggregateVersionInterceptor`)، پس نسخه برابر یعنی محتوای برابر، و برچسب قوی درست است.
  - جزئیات سفارش با **یک** دستور SQL خوانده می‌شود، پس ETag و بدنه از یک لحظه‌اند.
- **Alternatives considered**:
  - [`EntityTagHeaderValue`](https://learn.microsoft.com/dotnet/api/microsoft.net.http.headers.entitytagheadervalue): `*`، برچسب ضعیف و متن دلخواه را
    هم می‌پذیرد، پس همان بررسی‌ها باز لازم بود. یک الگوی ثابت ساده‌تر است.
  - هش بدنه: بدون خواندن کامل سفارش قابل مقایسه در Handler نیست.
  - `If-Match` اجباری (428): با Clarification در تعارض است.
  - پذیرفتن `*`، فهرست و برچسب ضعیف طبق RFC 9110: عمداً رد شد (مالک). کلاینت‌ها داخلی‌اند، فقط ETag قوی صادر می‌شود، و استفاده نادرست باید با خطای واضح شکست بخورد (ADR-0017 Amendment 2 بند 5).

## R5. پیش‌شرط در Handler و Exception آن

- **Decision** (مالک): `ExpectedVersion` اختیاری (`long?`) در هر دو Command. Handler بعد از بارگذاری به این ترتیب بررسی می‌کند:
  1. سفارش در وضعیت هدف است → موفقیت بی‌اثر، بدون رویداد. `ExpectedVersion` نادیده گرفته می‌شود.
  2. `ExpectedVersion` با `order.Version` نمی‌خواند → `OrderVersionMismatchException` → 412.
  3. انتقال مجاز نیست → `DomainException` → 422.

  Concurrency token بدون تغییر می‌ماند (409).
  تفاوت کامل در [plan.md](plan.md#پیششرط-412-در-برابر-تعارض-همزمانی-409).
- **Rationale**:
  - بررسی قبل از تغییر یعنی در 412 هیچ رویدادی ساخته نمی‌شود. Application نوعی از HTTP نمی‌شناسد.
  - لغو موفق نسخه را زیاد می‌کند، پس تکرار همان درخواست همیشه نسخه قدیمی دارد. RFC 9110 بخش 13.1.1 پاسخ 2xx را وقتی تغییر قبلاً اعمال شده مجاز می‌داند.
- **Alternatives considered**:
  - 412 همیشه، با مقایسه نسخه قبل از هر چیز: فراخواننده‌ای که پاسخ را از دست داده، برای نتیجه‌ای که حاصل شده خطا می‌گرفت. رد شد (مالک، 2026-12-17).
  - گذاشتن `ExpectedVersion` در `OriginalValue` نسخه تا EF بسنجد: هر دو حالت 409 می‌شوند، و حالت بی‌اثر چون `UPDATE` ندارد اصلاً سنجیده نمی‌شود.
  - بررسی داخل Aggregate: نسخه مفهوم ذخیره‌سازی است، نه قاعده کسب‌وکار.

## R6. یافت نشد و محل Exceptionها

- **Decision**: `OrderNotFoundException` و `OrderVersionMismatchException` در `Ordering.ApplicationService/Exceptions`.
  هیچ‌کدام از `DomainException` مشتق **نمی‌شوند**. Query جزئیات هم برای سفارش ناموجود همان `OrderNotFoundException` را می‌دهد.
  برای هر کدام یک `IExceptionHandler`، قبل از `UnhandledExceptionHandler`. پاسخ‌ها `detail` ندارند.
- **Rationale**: مشتق شدن از `DomainException` آن‌ها را خودکار 422 می‌کرد. یک مسیر خطا برای خواندن و نوشتن، Endpoint را بدون شرط نگه می‌دارد.
- **Alternatives considered**:
  - خروجی `null` و `TypedResults.NotFound()` در Endpoint: بدنه 404 آن `type` این قرارداد را ندارد و Commandها مسیر دیگری می‌داشتند.
  - Exception عام در Framework: فعلاً یک مصرف‌کننده دارد. با سرویس دوم، همراه Handlerها بازبینی می‌شود (ADR-0017).
  - الگوی Result: در ADR-0017 رد شده است.

## R7. صفحه‌بندی، ترتیب و Index

- **Decision** (مالک): `page` از 1، پیش‌فرض 20، سقف 100، Offset. ترتیب `CreatedAt DESC, Id DESC`. Index ترکیبی
  `(CustomerId, CreatedAt DESC, Id DESC)` با `HasIndex(...).IsDescending(false, true, true)`.
  - با `IsCreatedConcurrently()`؛ SQL تولیدشده در آزمایش، بیرون از تراکنش (`suppressTransaction`):
    `CREATE INDEX CONCURRENTLY "IX_Orders_CustomerId_CreatedAt_Id" ON "Ordering"."Orders" ("CustomerId", "CreatedAt" DESC, "Id" DESC);`
  - Migration **جدا** و فقط برای این Index، بعداً با `/add-migration AddOrdersCustomerListIndex` ساخته می‌شود.
  - اول `count` اجرا می‌شود. Offset با `long` حساب می‌شود؛ اگر از `totalCount` بزرگ‌تر یا با آن برابر بود، Query دوم اجرا نمی‌شود و فهرست خالی برمی‌گردد.
- **Rationale**:
  - ترتیب باید کاملاً یکتا باشد، وگرنه ردیف‌ها بین صفحه‌ها تکرار یا حذف می‌شوند
    ([Pagination](https://learn.microsoft.com/ef/core/querying/pagination)). `Id` یکتاست.
  - جهت ستون‌های Index ترکیبی باید با `ORDER BY` بخواند ([Index sort order](https://learn.microsoft.com/ef/core/modeling/indexes#index-sort-order)).
  - با `int`، مقدار `page=2147483647` سرریز می‌کرد، Offset منفی می‌شد و خطای ورودی به 500 تبدیل می‌شد.
- **Alternatives considered**:
  - Keyset: در صفحه‌های دور سریع‌تر، ولی پرش به شماره صفحه (خواسته Spec) را ندارد.
  - `CREATE INDEX` معمولی: تا پایان ساخت، ثبت سفارش را قفل می‌کند.
  - Index فقط روی `CustomerId`: مرتب‌سازی همه سفارش‌های مشتری در هر درخواست.
  - شمارش با `COUNT(*) OVER()`: در صفحه بعد از آخرین، ردیفی نیست و تعداد کل گم می‌شود.

## R8. شمارش اقلام

- **Decision** (مالک): `Items.Count()` داخل `Select`، که به زیرپرس‌وجوی `count(*)` ترجمه می‌شود (در آزمایش دیده شد).
- **Rationale**: یک دستور SQL برای کل صفحه و بدون بارگذاری اقلام.
- **Alternatives considered**: `Include` و شمارش در حافظه (مالک رد کرد)؛ ستون شمارنده در `Orders` (داده تکراری و نیاز به همگام‌سازی).

## R9. لغو و تأیید تکراری

- **Decision** (مالک): `ConfirmedOrderState.Confirm` و `CancelledOrderState.Cancel` بدون Exception و بدون تغییر برمی‌گردند. طبق
  [ADR-0011 Amendment 3](../../docs/adr/0011-order-lifecycle-state-pattern.md). کد `Order` تغییر نمی‌کند: همین حالا رویداد فقط با تغییر واقعی وضعیت ثبت می‌شود.
- **Rationale**: بدون تغییر، `SaveChanges` چیزی نمی‌نویسد؛ پس نسخه و Outbox هم ثابت می‌مانند. دلیل لغو فقط در رویداد ثبت می‌شود،
  پس «حفظ دلیل اول» نتیجه نبود رویداد دوم است.
- **Alternatives considered**:
  - بررسی وضعیت در Handler: قاعده چرخه عمر از Aggregate بیرون می‌رود.
  - `Idempotency-Key`: سابقه و جدول برای چیزی که وضعیت خودش نشان می‌دهد.

## R10. خطای 400 برای شناسه و عدد بدقالب

- **Decision**: شناسه و پارامترهای صفحه به‌صورت `string?` گرفته و در WebApi تبدیل می‌شوند. همه خطاهای قالب یک درخواست با هم در یک
  `ValidationException` می‌آیند، زیر نام فیلد (`id`، `customerId`، `page`، `pageSize`). محدوده‌ها (کمتر از 1، بیشتر از 100، شناسه خالی) در Validator هستند.
- **Rationale**: FR-018 پیام فارسی برای هر فیلد می‌خواهد. دو راه پیش‌فرض این را نمی‌دهند:
  - قید `{id:guid}` برای شناسه بدقالب 404 می‌دهد ([مستندات](https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/parameter-binding#optional-parameters)).
  - پارامتر `Guid` یا `int?` با `ThrowOnBadRequest` به `BadHttpRequestException` می‌رسد و `BadRequestExceptionHandler` آن را زیر `body` با پیام «بدنه خوانا نیست» گزارش می‌کند.
- **پیامد پذیرفته‌شده**: اگر یک فیلد بدقالب و دیگری خارج از محدوده باشد، اول فقط خطای قالب برمی‌گردد.
- **Alternatives considered**: استخراج نام پارامتر از متن `BadHttpRequestException` (به متن داخلی Framework وابسته است)؛ Query با فیلدهای `string` (جزئیات HTTP وارد Application می‌شود).

## R11. بدنه و دلیل لغو

- **Decision**: بدنه `CancelOrderRequest?` اختیاری است. بدنه نیامده، `{}` و دلیل خالی یا فقط فاصله یعنی بدون دلیل. دلیل Trim می‌شود و طول
  **بعد از Trim** حداکثر 500 است. سقف بدنه cancel برابر 16 KB با همان `RequestSizeLimitAttribute` (413). confirm بدنه‌ای نمی‌خواند.
- **Rationale**: پارامتر Nullable در Minimal API بدنه نیامده را `null` می‌کند
  ([Optional parameters](https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/parameter-binding#optional-parameters)).
  هر Endpoint سقف خودش را اعلام می‌کند (ADR-0017 Amendment 1). دلیل 500 نویسه‌ای با Escape کامل JSON حدود 3 KB است.
- **Alternatives considered**: سنجش طول قبل از Trim: متن فقط فاصله و بلند، 400 می‌گرفت، خلاف «مثل بدون دلیل».

## R12. آزمون هم‌زمانی قطعی (SC-003)

- **Decision**: اولین Commit با `BlockingCommitInterceptor` نگه داشته می‌شود تا `LockWaits` درخواست دوم را منتظر قفل ردیف ببیند؛ سپس رها می‌شود.
  10 تکرار مستقل، در نیمی لغو اول است و در نیمی تأیید.
- **Rationale**: `Task.WhenAll` تنها هم‌پوشانی را ثابت نمی‌کند. اگر تأیید کامل قبل از لغو تمام شود، **هر دو** درست موفق می‌شوند و آزمون گاهی شکست می‌خورد.
- **Alternatives considered**: `Task.Delay` یا تکرار زیاد: غیرقطعی.
