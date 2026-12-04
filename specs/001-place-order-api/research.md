# Research: ثبت سفارش از طریق API با محافظت در برابر ثبت تکراری

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-04

هر بخش: تصمیم، دلیل، و گزینه‌های بررسی‌شده. تصمیم‌های پایه از [docs/plans/phase-1.md](../../docs/plans/phase-1.md) (T3 و T4)
آمده‌اند؛ اینجا جزئیاتی که در Spec یا phase-1 باز مانده بودند حل شده‌اند. هیچ مورد `NEEDS CLARIFICATION` باقی نمانده است.

---

## R1. شکل Endpoint

- **Decision**: Minimal API.
  - `app.MapGroup("/api/orders")` با یک Endpoint `POST /` و `TypedResults`.
  - نوع خروجی صریح: `Results<Created<PlaceOrderResponse>, ValidationProblem, ProblemHttpResult>`.
  - Endpoint فقط سه کار می‌کند:
    1. `PlaceOrderRequest` (بدنه) و هدر `Idempotency-Key` را به `PlaceOrderCommand` تبدیل می‌کند.
    2. `ICommandBus.DispatchAsync` را صدا می‌زند.
    3. پاسخ `201 Created` می‌سازد.
  - `AddControllers` و `MapControllers` حذف می‌شوند؛ هیچ Controllerی وجود ندارد.
- **Rationale**:
  - هر سرویس Endpointهای کمی دارد، و `TypedResults` نوع پاسخ‌ها را برای OpenAPI دقیق می‌کند.
  - ADR-0006 می‌گوید Endpoint فقط Bus را صدا می‌زند، و ADR-0007 می‌گوید Request از Command جداست.
- **Alternatives considered**:
  - Controllers: آشناتر و Filter-محور، اما برای یک Endpoint تشریفات بیشتری دارد.
  - استفاده مستقیم از `PlaceOrderCommand` به‌عنوان بدنه: رد شد، چون ADR-0007 و Constitution II آن را منع می‌کنند و کلید از هدر می‌آید، نه از بدنه.

## R2. انتقال کلید یکتای درخواست

- **Decision**:
  - کلید در هدر **`Idempotency-Key`** می‌آید (نامی که پیش‌نویس IETF `draft-ietf-httpapi-idempotency-key-header` استفاده می‌کند).
  - Endpoint آن را در `PlaceOrderCommand.IdempotencyKey` می‌گذارد.
  - نبودن یا قالب نادرست کلید در **Validator** بررسی می‌شود؛ پاسخ 400 با `ValidationProblemDetails` است و نام فیلد خطا `Idempotency-Key`.
  - قالب طبق FR-016 این است: `^[A-Za-z0-9_-]{1,64}$`.
- **Rationale**:
  - همه خطاهای ورودی، از جمله کلید، در **یک** پاسخ و با یک ساختار برمی‌گردند (FR-010، SC-004).
  - کلید داده خود سفارش نیست، پس جایش در هدر است و در Fingerprint نمی‌آید (R4).
- **Alternatives considered**: کلید در بدنه؛ یا بررسی جدای هدر در Endpoint با پاسخ 400 جداگانه. دومی خطاهای کلید و فیلدها را در دو رفت‌وبرگشت جدا می‌کرد.

## R3. محل و ترتیب Decorator Idempotency

- **Decision**:
  - `IdempotentCommandHandlerDecorator<TCommand, TResult>` در **Framework.Application** (`Framework.Application.Idempotency`).
  - فقط روی Commandهایی اعمال می‌شود که `IIdempotentCommand` را پیاده‌سازی می‌کنند، با قید Generic `where TCommand : ICommand<TResult>, IIdempotentCommand`.
  - `CqrsModule` آن را **قبل از** Decorator اعتبارسنجی ثبت می‌کند. در Autofac اولین Decorator ثبت‌شده درونی‌ترین است، پس زنجیره این می‌شود:
    `Validation → Idempotency → Handler`.
  - Commandهای Idempotent در این فاز یک Aggregate می‌سازند و شناسه آن (`Guid`) را برمی‌گردانند:
    `IIdempotentCommand` دو عضو دارد: `Guid IdempotencyScope` و `string IdempotencyKey`.
    Decorator بررسی می‌کند `TResult == Guid` باشد و در غیر این صورت هنگام ساخت خطا می‌دهد.
- **Rationale**:
  - مثل Validation، یک Cross-cutting عام است. سرویس‌های بعدی (Payment، Basket Checkout) همین را لازم دارند (ADR-0006، ADR-0012).
  - اعتبارسنجی بیرونی‌تر است، پس درخواست نامعتبر هرگز به Idempotency نمی‌رسد و کلید را مصرف نمی‌کند (FR-009).
  - قید Generic یعنی Autofac Decorator را روی Commandهای غیر Idempotent اعمال نمی‌کند.
    این رفتار با `CompositionRootTests` قطعی می‌شود: زنجیره دقیق برای `PlaceOrderCommand`، و نبودِ Decorator برای یک Command آزمایشی غیر Idempotent در `Framework.Application.Tests`.
- **Alternatives considered**:
  - Middleware یا Endpoint Filter در HTTP: بین «سفارش ثبت شد» و «پاسخ ذخیره شد» پنجره خطا دارد و اتمیک نیست (phase-1، T4).
  - Decorator در Ordering.ApplicationService: یک سرویس را صاحب مفهومی عام می‌کرد و تکرار می‌ساخت (ADR-0012).

## R4. Fingerprint محتوای درخواست

- **Decision**:
  - `IdempotencyFingerprint.Compute(command)` در Framework.Application، که این‌طور کار می‌کند:
    1. Command را با `System.Text.Json` و تنظیمات ثابت سریال می‌کند. ترتیب Propertyها ترتیب اعلام در Record است و اقلام به همان ترتیب ارسال.
    2. `IdempotencyKey` از سریال حذف می‌شود.
    3. `decimal` نرمال‌سازی می‌شود، تا `1.5` و `1.50` یک Fingerprint بدهند.
    4. روی بایت‌های UTF-8 حاصل، SHA-256 گرفته می‌شود.
  - خروجی ذخیره‌شده: `"v1:" + hex` (67 نویسه). پیشوند نسخه امکان تغییر الگوریتم در آینده را می‌دهد.
  - رشته‌ها همان‌طور که رسیده‌اند مقایسه می‌شوند (بدون Trim یا تغییر حروف).
- **Rationale**:
  - FR-007 می‌گوید «محتوای یکسان» یعنی همه داده‌های FR-001 برابر باشند. مقایسه سخت‌گیرانه امن‌تر است: هر تفاوتی 422 «استفاده نادرست از کلید» می‌دهد، نه بازگرداندن بی‌صدای سفارش دیگر.
  - متن خام JSON به فاصله‌ها، ترتیب کلیدها و قالب عدد حساس است (تصمیم phase-1).
- **Alternatives considered**:
  - هش متن خام بدنه: شکننده است.
  - نرمال‌سازی معنایی (Trim، بزرگ‌کردن کد ارز): «یکسانی» را مبهم می‌کرد و با قواعد Domain جفت می‌شد.
  - ذخیره کل Command به‌جای هش: داده‌های تجاری اضافه نگه می‌داشت.

## R5. ذخیره سابقه کلید در همان SaveChanges سفارش

- **Decision**:
  1. Decorator وقتی سابقه‌ای پیدا نکرد، درخواست در انتظار را در **`IdempotencyContext`** (Scoped، Framework.Application) ثبت می‌کند و Handler را صدا می‌زند. داده‌های ثبت‌شده: Scope، Key و Fingerprint.
  2. Handler بدون تغییر است: Order را می‌سازد و `IUnitOfWork.CommitAsync` را صدا می‌زند.
  3. `UnitOfWork` در Ordering.DataAccess، اگر درخواست در انتظار وجود داشته باشد، **قبل از** `SaveChanges` این کارها را می‌کند:
     - تنها Aggregate root با وضعیت `Added` را در Change tracker پیدا می‌کند. اگر صفر یا بیش از یکی باشد، `InvalidOperationException` می‌دهد (قرارداد R3: Command Idempotent دقیقاً یک Aggregate می‌سازد).
     - شناسه آن (`Id<Guid>.Value`) را `ResultId` می‌گذارد.
     - یک `IdempotencyRecord` به همان `DbContext` اضافه می‌کند.
  4. بنابراین سفارش، اقلام، ردیف Outbox و سابقه کلید در **یک** `SaveChanges` و یک تراکنش ذخیره می‌شوند (FR-003، FR-009).
- **Rationale**:
  - تصمیم phase-1 همین است: «در همان DbContext و همان SaveChanges، اتمیک با سفارش و Outbox».
  - `ResultId` (شناسه سفارش) قبل از Commit در حافظه وجود دارد، ولی Decorator به آن دسترسی ندارد. `UnitOfWork`، نقطه Commit، جای طبیعی اتصال است.
  - Handler و Domain از Idempotency بی‌خبر می‌مانند.
- **Alternatives considered**:
  - تراکنش صریح با دو `SaveChanges` (اول سفارش، بعد سابقه، سپس Commit): اتمیک است، ولی با `EnableRetryOnFailure` به `ExecutionStrategy.ExecuteAsync` نیاز دارد، و با «همان SaveChanges» phase-1 هم نمی‌خواند.
  - `SaveChangesInterceptor` مثل Outbox: همان منطق است، ولی پنهان‌تر از `UnitOfWork`. `UnitOfWork` صریح‌تر و قابل‌تست‌تر است.
  - Handler خودش `IdempotencyContext.Complete(id)` را صدا بزند: همه Handlerها را به Idempotency آلوده می‌کرد.
  - تولید شناسه سفارش در Decorator و تحویل آن به Command: Domain را مجبور به پذیرش شناسه از بیرون می‌کرد.

## R6. درخواست هم‌زمان با یک کلید (FR-008)

- **Decision**:
  - کلید اصلی جدول `(CustomerId, Key)` است. در PostgreSQL، `INSERT` دوم با همان کلید **منتظر پایان تراکنش اول** می‌ماند:
    - اگر اولی Commit شود، دومی خطای `23505` (unique_violation) می‌گیرد.
    - اگر اولی Rollback شود، `INSERT` دومی عادی موفق می‌شود.
  - `UnitOfWork` این را در DataAccess ترجمه می‌کند: `DbUpdateException` با `PostgresException { SqlState: "23505", ConstraintName: "PK_IdempotencyRecords" }` به **`IdempotencyKeyConflictException`** (Framework.Application) تبدیل می‌شود.
  - Decorator آن را می‌گیرد و سابقه Commit‌شده را با **`IIdempotencyStore.FindCommittedAsync`** در یک Scope و `DbContext` تازه می‌خواند. پیاده‌سازی DataAccess با `IServiceScopeFactory` این کار را می‌کند، چون `DbContext` فعلی پس از خطا وضعیت نامعتبر دارد.
    - Fingerprint برابر باشد: همان `ResultId` (Replay) برمی‌گردد.
    - Fingerprint نابرابر باشد: `IdempotencyKeyReusedException` (422).
  - چون کل `SaveChanges` درخواست دوم Rollback شده، سفارش و Outbox دوم هم ثبت نمی‌شوند. نتیجه «دقیقاً یک سفارش» است.
  - سقف انتظار: Command timeout پیش‌فرض Npgsql (30 ثانیه) و تراکنش کوتاه درخواست اول.
- **Rationale**:
  - همان رفتار Clarification («منتظر می‌ماند و همان نتیجه را برمی‌گرداند») بدون Lock دستی، Polling یا جدول وضعیت «در حال پردازش».
  - Application به EF و Npgsql وابسته نمی‌شود (Constitution I): ترجمه خطا در DataAccess است.
  - `23505` گذرا نیست، پس `EnableRetryOnFailure` آن را تکرار نمی‌کند.
- **Alternatives considered**:
  - `pg_advisory_xact_lock` روی هش کلید، قبل از پردازش: Lock صریح است و درخواست دوم حتی سفارش موقت نمی‌سازد، ولی وابسته به PostgreSQL در کد Application است و پیچیده‌تر.
  - ردیف «در حال پردازش» با وضعیت، در تراکنش جدا: رد فوری یا Polling لازم داشت، و Clarification انتظار را خواسته بود.
  - رد فوری با 409: گزینه اولیه phase-1 بود و با Clarification کنار گذاشته شد.

## R7. پاسخ تکرار موفق (Replay)

- **Decision**:
  - تکرار موفق **همان** پاسخ اصلی را برمی‌گرداند: `201 Created`، همان `Location: /api/orders/{orderId}` و همان بدنه `{ "orderId": "…" }`.
  - به‌علاوه هدر اطلاعاتی **`Idempotent-Replayed: true`**.
  - تشخیص Replay در Endpoint از `IdempotencyContext.WasReplayed` (Scoped همان درخواست) است.
- **Rationale**:
  - FR-006 می‌گوید «همان نتیجه». فراخواننده‌ای که پاسخ اول را از دست داده، نیازی به شاخه جدا برای کد دیگر ندارد.
  - نام هدر همان نامی است که Stripe و چند API دیگر استفاده می‌کنند. فقط اطلاعاتی است و فراخواننده می‌تواند آن را نادیده بگیرد.
- **Alternatives considered**:
  - `200 OK` برای تکرار: رفتار فراخواننده را شاخه‌دار می‌کرد.
  - `409` برای تکرار: با FR-006 در تعارض است.
  - ذخیره و پخش دوباره کل بدنه پاسخ: لازم نیست، چون بدنه از `ResultId` بازسازی می‌شود.

## R8. نگاشت خطا (IExceptionHandler + ProblemDetails)

- **Decision**: `AddProblemDetails` با `CustomizeProblemDetails`، که `traceId` را به **همه** پاسخ‌های خطا اضافه می‌کند، از جمله 404 و 405 خودکار.
  - مقدار `traceId`: `Activity.Current?.Id ?? HttpContext.TraceIdentifier`. همین مقدار در لاگ خطای سرور هم ثبت می‌شود (FR-013).
  - چند `IExceptionHandler` به ترتیب ثبت می‌شوند، با یک `type` ثابت برای هر دسته (FR-012):

| Exception | Status | `type` | توضیح |
|---|---|---|---|
| `FluentValidation.ValidationException` | 400 | `urn:salesplatform:problem:validation` | `ValidationProblemDetails`؛ کلیدها مسیر فیلد (`items[1].quantity`، `Idempotency-Key`)، پیام‌ها فارسی |
| `BadHttpRequestException` (بدنه غیرقابل‌خواندن) | 400 | `urn:salesplatform:problem:validation` | بدون جزئیات Parser |
| `IdempotencyKeyReusedException` | 422 | `urn:salesplatform:problem:idempotency-key-reused` | جدا از قاعده کسب‌وکار |
| `Framework.Domain.Exceptions.DomainException` (پایه؛ شامل `BusinessRuleValidationException` و DomainException سرویس‌ها) | 422 | `urn:salesplatform:problem:business-rule` | پیام Domain (انگلیسی) در `detail` |
| `DbUpdateConcurrencyException` | 409 | `urn:salesplatform:problem:concurrency-conflict` | در این Endpoint رخ نمی‌دهد (Aggregate تازه)؛ برای T5 |
| بقیه، از جمله `UnsupportedOrderStatusException` | 500 | `urn:salesplatform:problem:internal-error` | `title` عمومی، بدون `detail` و Stack trace |

  - **`UnsupportedOrderStatusException`**: نوع جدید در Ordering.Domain که **از `DomainException` مشتق نمی‌شود**. `OrderState.From` آن را پرتاب می‌کند، و چون خطای داده یا برنامه است نه خطای کلاینت، 500 می‌شود (Backlog T1).
- **Rationale**:
  - استاندارد RFC 9457 است و نیازی به قرارداد اختصاصی ندارد. فراخواننده دسته را از `type` تشخیص می‌دهد (SC-003).
  - URN مستقل از میزبان و دامنه است و با جابه‌جایی مستندات نمی‌شکند.
- **Alternatives considered**:
  - یک `try/catch` در Endpoint: هر Endpoint باید تکرارش می‌کرد.
  - `type` به‌صورت URL صفحه مستندات GitHub: به محل میزبانی وابسته بود.
  - 409 برای استفاده نادرست از کلید: 409 برای تعارض هم‌زمانی رزرو شد. استفاده نادرست، خطای معنایی درخواست است.

## R9. علامت «داخلی» در OpenAPI (FR-014)

- **Decision**:
  - Endpoint با `WithTags("Orders (internal)")`، `WithSummary` و یک `WithDescription` فارسی علامت می‌خورد. توضیح صریح می‌گوید قیمت و نام کالا را از فراخواننده می‌پذیرد و فقط برای فراخواننده‌های داخلی است.
  - یک Operation transformer هم (`Microsoft.AspNetCore.OpenApi`) پسوند **`x-internal: true`** را اضافه می‌کند.
  - تست، سند `/openapi/v1.json` را بررسی می‌کند.
- **Rationale**: Constitution (کیفیت و امنیت) پذیرش قیمت از کلاینت را فقط با علامت صریح «داخلی» در Spec **و** OpenAPI مجاز می‌داند. `x-internal` را ابزارهای Gateway و Doc می‌شناسند.
- **Alternatives considered**: فقط توضیح متنی؛ ماشینی قابل‌تشخیص نبود.

## R10. FR-017 و FR-018: سقف اندازه و اقلام تکراری

- **Decision**:
  - **FR-017** در `PlaceOrderCommandValidator`: حداکثر 50 قلم؛ `Quantity` بین 1 و 1000.
  - **FR-018** دو لایه دارد:
    1. **Validator** (400): اقلام با `(ProductId, ProductVariantId)` تکراری، با پیام فارسی روی اقلام تکراری.
    2. **Invariant در `Order.Create`**: اگر ورودی دو قلم با همان محصول و تنوع داشته باشد، `DomainException` (422). این برای مسیرهای غیر HTTP یا دورزدن Validator است.
- **ناسازگاری فعلی که این Feature برطرف می‌کند**:
  - امروز `Order.Create` اقلام تکراری را **دو ردیف جدا** می‌سازد.
  - در حالی که `Order.AddItem` قلم تکراری را با ردیف موجود **جمع می‌زند** (`IncreaseQuantity`).
  - پس Aggregate امروز می‌تواند هم «یک ردیف برای هر محصول و تنوع» باشد و هم نباشد، بسته به مسیر ساخت.
  - پس از این Feature، Invariant «حداکثر یک ردیف برای هر محصول و تنوع» در هر دو مسیر برقرار است:
    - `Create` ورودی تکراری را **رد** می‌کند (FR-018، چون یک درخواست تکراری نشانه خطای فراخواننده است).
    - `AddItem` به سفارش موجود **اضافه** می‌کند (جمع‌زدن).
  - این تفاوت سیاست ورودی است، نه تناقض Invariant. در CLAUDE.md و data-model.md ثبت می‌شود.
- **Rationale**: Validator پیام فارسی و فیلدمحور می‌دهد (SC-004). Invariant در Aggregate تضمین می‌کند هیچ مسیری مدل را خراب نکند (ADR-0004).

## R11. استراتژی تست

- **Decision**: همه تست‌های رفتاری Story 1 تا 6 و SC-001 تا SC-004 در **Ordering.IntegrationTests**، روی **Testcontainers**:
  - `OrderingApiFactory` با `HttpClient` واقعی، از طریق خود Endpoint، نه Handler.
  - **SC-001**: 20 درخواست پشت‌سرهم، به‌علاوه **10 درخواست واقعاً هم‌زمان** با `Task.WhenAll` و یک `SemaphoreSlim`/Barrier که همه را با هم رها می‌کند. در پایان دقیقاً 1 سفارش، 1 ردیف Outbox، 1 سابقه کلید و یک `orderId` در همه پاسخ‌ها.
  - **SC-002**: یک `SaveChangesInterceptor` تستی که فقط در Factory تست ثبت می‌شود، اولین `SaveChanges` حاوی سابقه کلید را با Exception شکست می‌دهد. انتظار: 500، و صفر سفارش، Outbox و کلید. درخواست دوم با همان کلید 201 می‌گیرد.
  - **Story 6.3** (شکست درخواست اول هم‌زمان): همان Interceptor روی اولین تلاش، به‌علاوه درخواست دوم هم‌زمان. انتظار: دومی سفارش را می‌سازد.
  - **SC-003**: برای هر دسته خطا، ساختار ثابت (`type`، `title`، `status`، `traceId`) و نبودِ Stack trace و نام کلاس یا جدول بررسی می‌شود.
  - **قواعد ورودی و Invariant**: تست‌های Validator در ApplicationService.Tests و Invariant FR-018 در Domain.Tests (بدون دیتابیس).
  - **سیم‌کشی و زنجیره Decorator**: در WebApi.Tests (CompositionRoot).
- **Rationale**: Constitution (کیفیت): رفتار وابسته به دیتابیس، یعنی Unique index، انتظار تراکنش و اتمیک‌بودن، فقط روی PostgreSQL واقعی اثبات می‌شود.
- **Alternatives considered**: تست Decorator با Fake store: هم‌زمانی و اتمیک‌بودن واقعی را نشان نمی‌دهد. فقط برای Fingerprint و Unit استفاده می‌شود.

## R12. SC-005 (زمان پاسخ)

- **Decision**: **Deferred به فاز 6** (Load test با k6، ROADMAP). در این فاز اندازه‌گیری رسمی ندارد.
  - تست‌های Integration فقط تضمین می‌کنند تکرار با همان کلید از مسیر سریع (یافتن سابقه، بدون اجرای Handler) پاسخ می‌دهد.
- **Rationale**: بدون محیط و بار نماینده، عدد معنادار نیست. Observability (T6) و Load test (فاز 6) پیش‌نیازند.
