---
description: "Task list for 001-place-order-api (phase 1 T3 + T4)"
---

# Tasks: ثبت سفارش از طریق API با محافظت در برابر ثبت تکراری

**Input**: `specs/001-place-order-api/` (plan.md، spec.md، research.md، data-model.md، contracts/، quickstart.md)
**ADRها**: [ADR-0013](../../docs/adr/0013-idempotent-commands.md)، [ADR-0017](../../docs/adr/0017-api-error-contract-problem-details.md)، [ADR-0011 Amendment 2](../../docs/adr/0011-order-lifecycle-state-pattern.md)
**Branch**: `feature/phase1-t3-place-order-api`

**Tests**: الزامی است (Constitution، بخش «کیفیت»: هر رفتار با تست؛ رفتار DB فقط روی PostgreSQL واقعی). در هر گروه، اول تست
نوشته می‌شود و باید **قرمز** شود، بعد پیاده‌سازی.

**Organization**: به درخواست مالک، Taskها در **شش گروه** آمده‌اند، نه یک Phase برای هر Story. هر گروه:
- یک نقطه پایدار است: `dotnet build SalesPlatform.slnx` و `dotnet test SalesPlatform.slnx` (با Docker) سبز.
- جدا Review و Commit می‌شود. Commit با مالک است؛ پیشنهاد پیام در انتهای هر گروه.

گروه‌های 1 تا 4 پایه‌اند و برچسب Story ندارند. ارجاع آن‌ها به FR است. گروه 5 بر اساس Story است ([US1] تا [US6]).

## Format: `[ID] [P?] [Story?] Description`

- **[P]**: قابل اجرای موازی (فایل جدا، بدون وابستگی به Task ناتمام)
- **[USn]**: User Story متناظر در spec.md
- ارجاع قید فیلدها: `data-model.md` و نام `Entity.field`. قید از آنجا خوانده می‌شود و اینجا تکرار نمی‌شود.

## اختصارها (مسیرها)

| اختصار | مسیر |
|---|---|
| `Domain/` | `src/Services/Ordering/ApplicationCore/Ordering.Domain/Models/Orders/` |
| `App/` | `src/Services/Ordering/ApplicationCore/Ordering.ApplicationService/` |
| `DA/` | `src/Services/Ordering/Infrastructure/Ordering.DataAccess/` |
| `Api/` | `src/Services/Ordering/EndPoints/Ordering.WebApi/` |
| `FwApp/` | `src/Framework/Framework.Application/` |
| `T.Domain/` | `tests/Services/Ordering/Ordering.Domain.Tests/` |
| `T.App/` | `tests/Services/Ordering/Ordering.ApplicationService.Tests/` |
| `T.DA/` | `tests/Services/Ordering/Ordering.DataAccess.Tests/` |
| `T.Api/` | `tests/Services/Ordering/Ordering.WebApi.Tests/` |
| `T.Int/` | `tests/Services/Ordering/Ordering.IntegrationTests/` |
| `T.FwApp/` | `tests/Framework/Framework.Application.Tests/` |

---

## Phase 0: Setup

- [X] T001 Baseline را تأیید کن: Branch `feature/phase1-t3-place-order-api`، `dotnet tool restore`، و سبز بودن `dotnet build SalesPlatform.slnx` و `dotnet test SalesPlatform.slnx` با Docker، قبل از هر تغییر (ریشه ریپو)

---

## گروه 1: Domain، قواعد ورودی و Exceptionها (FR-017، FR-018، ADR-0011 Amendment 2)

**هدف**:
- Invariant «یک ردیف برای هر محصول و تنوع» در `Order.Create`.
- `UnsupportedOrderStatusException` جدا.
- قواعد ورودی FR-017 و FR-018 در Validator.

همه بدون DB و بدون تغییر قرارداد Command.

> انحراف کوچک از پیشنهاد مالک: قواعد Validator مربوط به FR-017 و FR-018 اینجا آمده‌اند، نه در گروه 3. به Idempotency وابسته
> نیستند و گروه را مستقل و کوچک نگه می‌دارند. قاعده کلید (FR-016) به گروه 3 می‌رود، چون به فیلد جدید Command وابسته است.

### تست‌ها (اول، قرمز)

- [X] T002 [P] در `T.Domain/Orders/OrderTests.cs`، کلاس `OrderTests`، تست اضافه کن:
  - `Order.Create` با دو ورودی هم‌`ProductId` و هم‌`ProductVariantId` → `Ordering.Domain.Models.Orders.Exception.DomainException`.
  - همان محصول با دو تنوع متفاوت → دو ردیف.
  - `AddItem` روی سفارش موجود با همان محصول و تنوع همچنان **جمع** می‌زند.
  - مرجع: data-model.md §3.1.
- [X] T003 [P] در `T.Domain/Orders/OrderTests.cs`، کلاس `MaterializedOrderStateTests`: Theory وضعیت‌های Saga (خط حدود 243 تا 255)
  باید `UnsupportedOrderStatusException` را انتظار داشته باشد، و صریحاً Assert کند که آن Exception از
  `Framework.Domain.Exceptions.DomainException` مشتق **نمی‌شود**.
- [X] T004 [P] در `T.Int/OrderConcurrencyTests.cs`، Theory با `[InlineData(OrderStatus.StockReserved, false)]` (خط حدود 172) را
  به انتظار `UnsupportedOrderStatusException` تغییر بده.
- [X] T005 [P] در `T.App/PlaceOrderCommandValidatorTests.cs`، تست‌های FR-017 را اضافه کن، برای قیدهای `data-model.md`
  `PlaceOrderRequest.items` و `OrderItem.quantity`:
  - 50 قلم معتبر و 51 قلم با خطا روی `Items`.
  - `Quantity` برابر 1000 معتبر؛ 0 و 1001 با خطا روی `Items[i].Quantity`.
  - پیام‌ها فارسی.
- [X] T006 [P] در `T.App/PlaceOrderCommandValidatorTests.cs`، تست FR-018 را اضافه کن:
  - دو قلم با همان `(ProductId, ProductVariantId)` → خطا روی قلم تکراری (`Items[1]`) با پیام فارسی.
  - همان محصول با تنوع متفاوت معتبر است.
  - همه خطاهای یک درخواست در **یک** نتیجه برمی‌گردند (SC-004).

### پیاده‌سازی

- [X] T007 [P] `Domain/Exception/UnsupportedOrderStatusException.cs` را بساز: `public sealed class UnsupportedOrderStatusException : System.Exception`
  با Property `OrderStatus Status` و پیام انگلیسی `Unsupported order status '{status}'.` (data-model.md §3.2).
- [X] T008 در `Domain/States/OrderState.cs`، بازوی پیش‌فرض `OrderState.From` (خط 21) را به
  `throw new UnsupportedOrderStatusException(status)` تغییر بده. پیش‌نیاز: T007.
- [X] T009 در `Domain/Entities/Order.cs`، داخل `Create` و قبل از ساخت `OrderItem`ها، تکرار `(ProductId, ProductVariantId)` را رد کن
  با `DomainException("Order cannot contain the same product variant more than once.")`. `AddItem` و `AddItemCore` دست نمی‌خورند.
- [X] T010 در `App/Features/Orders/Commands/PlaceOrderCommandValidator.cs`، این قواعد را اضافه کن، با پیام فارسی:
  - سقف 50 قلم روی `Items` (`data-model.md` `PlaceOrderRequest.items`).
  - `Quantity` حداکثر 1000 (`data-model.md` `OrderItem.quantity`؛ قاعده `> 0` موجود می‌ماند).
  - یکتایی `(ProductId, ProductVariantId)` با خطا روی اندیس قلم تکراری.
- [X] T011 بررسی کن `T.Domain/TestData/OrderMother.cs` و دیگر سازنده‌های داده تست ورودی تکراری نمی‌سازند. اگر ساختند، داده را اصلاح کن، نه Invariant را.

**Checkpoint گروه 1**: Build و Test سبز. ✅ انجام شد (2026-12-10): قرمز قبل از پیاده‌سازی تأیید شد (11 تست: 6 Domain، 4 Validator، 1 Integration)؛ بعد از پیاده‌سازی 148/148 سبز، بدون Warning. T011 بدون تغییر (سازنده‌های داده تست ورودی تکراری نمی‌سازند). پیشنهاد Commit:
`feat(ordering): reject duplicate order lines, cap order size, add UnsupportedOrderStatusException`

---

## گروه 2: Framework، Idempotency (ADR-0013)

**هدف**: انواع عام `Framework.Application.Idempotency` و ثبت Decorator در `CqrsModule`، با تست واحد.
- هنوز هیچ Command سرویسی Idempotent نیست، پس رفتار Ordering تغییر نمی‌کند.
- قواعد Build سخت‌گیرانه Framework برقرار است: `ConfigureAwait(false)`، XML docs، `ArgumentNullException.ThrowIfNull`، و پسوند `Async` با `CancellationToken cancellationToken = default`.

### تست‌ها (اول، قرمز)

- [X] T012 [P] `T.FwApp/Idempotency/IdempotencyFingerprintTests.cs` (R4)، با یک Record تستی خصوصی که `IIdempotentCommand` است و فهرست تودرتو دارد:
  - خروجی ثابت با پیشوند `v1:` و طول 67.
  - `IdempotencyKey` روی هش اثر ندارد.
  - `1.5m` و `1.50m` هش برابر می‌دهند.
  - تغییر ترتیب اقلام هش را عوض می‌کند.
  - تغییر حروف یا فاصله یک رشته هش را عوض می‌کند.
  - `null` و رشته خالی هش متفاوت دارند.
- [X] T013 [P] `T.FwApp/Idempotency/IdempotentCommandHandlerDecoratorTests.cs`، با Fake خصوصی `IIdempotencyStore` و Handler شمارنده:
  - سابقه نیست: `Pending` تنظیم می‌شود و Handler یک بار اجرا می‌شود.
  - سابقه با Fingerprint برابر: Handler اجرا **نمی‌شود**، `ResultId` برمی‌گردد و `WasReplayed == true`.
  - Fingerprint نابرابر: `IdempotencyKeyReusedException`.
  - Handler یا Commit `IdempotencyKeyConflictException` می‌دهد، `FindCommittedAsync` برابر برمی‌گرداند: Replay.
  - همان حالت با Fingerprint نابرابر: `IdempotencyKeyReusedException`.
  - همان حالت ولی `FindCommittedAsync` → `null`: Exception اصلی دوباره پرتاب می‌شود.
- [X] T014 [P] `T.FwApp/Idempotency/CqrsModuleIdempotencyTests.cs`، با Container واقعی Autofac، `CqrsModule` روی Assembly تست و Fake store ثبت‌شده:
  - برای Command Idempotent، زنجیره دقیقاً این است: `ValidationCommandHandlerDecorator` → `IdempotentCommandHandlerDecorator` → Handler.
  - برای Command غیر Idempotent، Decorator Idempotency **نیست**.
  - هر Decorator دقیقاً یک بار.
  - `IdempotencyContext` در هر Lifetime scope یک نمونه دارد.

### پیاده‌سازی

- [X] T015 [P] `FwApp/Idempotency/IIdempotentCommand.cs` (`string IdempotencyKey`، `Guid IdempotencyScope`) و
  `FwApp/Idempotency/IdempotencyEntry.cs` (`sealed record IdempotencyEntry(string Fingerprint, Guid ResultId)`).
- [X] T016 [P] `FwApp/Idempotency/IdempotencyFingerprint.cs`: `public static string Compute(IIdempotentCommand command)`.
  - `System.Text.Json` با گزینه‌های ثابت: ترتیب اعلام Propertyها و بدون Indent.
  - حذف `IdempotencyKey` و `IdempotencyScope`.
  - `JsonConverter<decimal>` که صفرهای انتهایی را حذف می‌کند.
  - SHA-256 روی UTF-8 و خروجی `"v1:" + hex` با حروف کوچک (data-model.md §5، research R4).
- [X] T017 [P] `FwApp/Idempotency/IdempotencyContext.cs`: کلاس Scoped با:
  - `Begin(Guid scope, string key, string fingerprint)`
  - `PendingRecord? Pending` (Record شامل Scope، Key و Fingerprint)
  - `MarkReplayed()` و `bool WasReplayed`
  - Begin دوم در یک Scope `InvalidOperationException` می‌دهد.
- [X] T018 [P] `FwApp/Idempotency/IIdempotencyStore.cs`، با دو متد:
  - `FindAsync(Guid scope, string key, CancellationToken)`
  - `FindCommittedAsync(Guid scope, string key, CancellationToken)`؛ هر دو `Task<IdempotencyEntry?>`.
- [X] T019 [P] `FwApp/Idempotency/IdempotencyKeyConflictException.cs` و `FwApp/Idempotency/IdempotencyKeyReusedException.cs`:
  - هر دو `sealed` و مستقیم از `Exception`، نه `DomainException`.
  - `Reused` شامل Scope و Key، بدون محتوای درخواست.
- [X] T020 `FwApp/Idempotency/IdempotentCommandHandlerDecorator.cs`:
  - `IdempotentCommandHandlerDecorator<TCommand, TResult> : ICommandHandler<TCommand, TResult> where TCommand : ICommand<TResult>, IIdempotentCommand`.
  - در سازنده (static check)، اگر `TResult != Guid`، `InvalidOperationException` بده.
  - منطق طبق data-model.md §5 «رفتار Decorator». پیش‌نیاز: T015 تا T019.
- [X] T021 در `FwApp/Autofac/CqrsModule.cs`:
  - `IdempotencyContext` را با `InstancePerLifetimeScope` ثبت کن.
  - `RegisterGenericDecorator(typeof(IdempotentCommandHandlerDecorator<,>), typeof(ICommandHandler<,>))` را **قبل** از دو خط Validation ثبت کن، تا Validation بیرونی‌ترین بماند.
  - XML doc کلاس را به‌روز کن. پیش‌نیاز: T020.
- [X] T022 `dotnet test SalesPlatform.slnx --filter "FullyQualifiedName~Framework."`. `Framework.ArchitectureTests` (بدون نام BC، بدون EF) باید سبز بماند.

**Checkpoint گروه 2**: Build و Test سبز؛ `CompositionRootTests` Ordering بدون تغییر سبز. ✅ انجام شد (2026-12-10): قرارداد‌ها (T015، T018، T019) و Stubهای رفتاری اول ساخته شدند تا تست‌ها کامپایل شوند؛ قرمز تأیید شد (28 تست). بعد از پیاده‌سازی 177/177 سبز، Build سخت‌گیرانه Framework بدون Warning. Mutation check: جابه‌جایی ترتیب دو Decorator در `CqrsModule` → 2 تست قرمز. جزئیات: `PendingIdempotencyRecord` در فایل جدا؛ تست‌های `IdempotencyContext` در `IdempotentCommandHandlerDecoratorTests.cs`؛ `Begin` پس از Replay هم رد می‌شود. پیشنهاد Commit:
`feat(framework): idempotent command decorator, fingerprint and context`

---

## گروه 3: Application و DataAccess، سابقه کلید، Migration و UnitOfWork (FR-003، FR-004، FR-005، FR-006 تا FR-009، FR-015، FR-016)

**هدف**:
- `PlaceOrderCommand` Idempotent می‌شود.
- جدول `IdempotencyRecords` و Migration ساخته می‌شود.
- `UnitOfWork` سابقه را در همان `SaveChanges` ذخیره می‌کند، `23505` را ترجمه می‌کند، و برای صفر یا چند Root، `InvalidOperationException` می‌دهد.

رفتار در سطح `ICommandBus` (بدون HTTP) روی PostgreSQL اثبات می‌شود.

### تست‌ها (اول، قرمز)

- [X] T023 [P] در `T.App/PlaceOrderCommandValidatorTests.cs`:
  - `ValidCommand()` را با `IdempotencyKey` معتبر به‌روز کن.
  - تست کلید (`data-model.md` `PlaceOrderRequest.Idempotency-Key`): خالی، `null`، 65 نویسه، و نویسه غیرمجاز (`a b`، `کلید`، `a.b`) → خطا با `PropertyName == "Idempotency-Key"` و پیام فارسی.
  - 64 نویسه `[A-Za-z0-9_-]` معتبر.
- [X] T024 [P] `T.DA/IdempotencyRecordModelTests.cs`: روی مدل EF، بدون DB:
  - جدول `IdempotencyRecords` در Schema `Ordering`.
  - PK به نام `PK_IdempotencyRecords` روی `(CustomerId, Key)`.
  - `Key` از نوع `varchar(64)` و `Fingerprint` از نوع `varchar(80)`.
  - `CreatedAt` از نوع `timestamp with time zone`.
  - FK `ResultId` به `Orders.Id` با `DeleteBehavior.Cascade`.
  - مرجع: `data-model.md` `IdempotencyRecord.CustomerId|Key|Fingerprint|ResultId|CreatedAt`.
- [X] T025 [P] در `T.Api/CompositionRootTests.cs`:
  - تست زنجیره موجود را به `Validation → Idempotency → PlaceOrderCommandHandler` تغییر بده.
  - تست «هر Decorator دقیقاً یک بار» را برای Idempotency هم بنویس.
  - `IIdempotencyStore` و `IdempotencyContext` از Container واقعی Resolve می‌شوند.
- [X] T026 [P] `T.Int/Idempotency/UnitOfWorkIdempotencyTests.cs` (`PostgresTestBase`)، در یک Scope:
  - `IdempotencyContext.Begin(...)`، **بدون** Order جدید، سپس `IUnitOfWork.CommitAsync` → `InvalidOperationException`.
  - همان با **دو** Order جدید → `InvalidOperationException`.
  - در هر دو حالت در DB صفر سفارش، صفر Outbox و صفر سابقه. این تست درخواستی مالک است (ADR-0013، بند 4).
  - با یک Order جدید → یک سفارش، یک Outbox، یک سابقه با `ResultId` برابر شناسه سفارش، و `Order.Version == 1`.
- [X] T027 [P] `T.Int/Idempotency/IdempotentPlaceOrderBusTests.cs` (`PostgresTestBase`؛ هر Dispatch در Scope جدا از `Factory.Services`):
  - Dispatch دوم با همان کلید و همان Command → همان `Guid` و `WasReplayed`؛ در DB 1، 1، 1.
  - همان کلید با Command متفاوت → `IdempotencyKeyReusedException`.
  - دو مشتری با یک کلید → دو سفارش (FR-005).
  - Dispatch با Validator نامعتبر → صفر سابقه (FR-009).
- [X] T028 [P] `T.Int/Idempotency/IdempotencyConcurrencyTests.cs` (`PostgresTestBase`):
  - دو Scope هم‌زمان (`Task.WhenAll` با Barrier) با یک کلید از طریق `ICommandBus` → هر دو یک `Guid`؛ در DB 1، 1، 1.
    مسیر `23505` → `IdempotencyKeyConflictException` → `FindCommittedAsync` اجرا می‌شود (R6).
  - سابقه حذف سفارش: حذف ردیف `Orders` با SQL خام سابقه را Cascade حذف می‌کند (FR-015).

### پیاده‌سازی

- [X] T029 در `App/Features/Orders/Commands/PlaceOrderCommand.cs`:
  - پارامتر اول `string IdempotencyKey` را اضافه کن.
  - `IIdempotentCommand` را پیاده کن، با `Guid IIdempotentCommand.IdempotencyScope => CustomerId` (data-model.md §2).
  - ترتیب پارامترها قرارداد Fingerprint است: یک کامنت یک‌خطی بگذار.
- [X] T030 در `App/Features/Orders/Commands/PlaceOrderCommandValidator.cs`، قاعده کلید را اضافه کن:
  - `NotEmpty` و `Matches("^[A-Za-z0-9_-]{1,64}$")` با `OverridePropertyName("Idempotency-Key")`.
  - پیام فارسی (`data-model.md` `PlaceOrderRequest.Idempotency-Key`).
- [X] T031 سازنده جدید Command را در این تست‌ها به‌روز کن (کلید یکتا در هر Dispatch):
  - `T.Int/PlaceOrderIntegrationTests.cs`
  - `T.Int/OrderConcurrencyTests.cs`
- [X] T032 [P] `DA/Idempotency/IdempotencyRecord.cs`، موجودیت Persistence و نه Domain، با Propertyهای `CustomerId`، `Key`، `Fingerprint`، `ResultId` و `CreatedAt`،
  طبق `data-model.md` `IdempotencyRecord`.
- [X] T033 [P] `DA/Configuration/IdempotencyRecordConfiguration.cs`: پیکربندی جدول، PK، طول‌ها، نوع‌ها و FK Cascade طبق data-model.md §4.
  نام PK ثابت در یک `const` قابل‌استفاده در `UnitOfWork`.
- [X] T034 در `DA/DbContext/OrderingDbContext.cs`، `DbSet<IdempotencyRecord> IdempotencyRecords` را اضافه کن (Configuration با ApplyConfigurationsFromAssembly یا ثبت صریح، مطابق الگوی موجود).
- [X] T035 در `DA/Interceptors/AggregateVersionInterceptor.cs`، بررسی کن `IdempotencyRecord` (که FK به `Orders` دارد) جزء Aggregate دیده **نمی‌شود** و `Version` سفارش را تغییر نمی‌دهد.
  اگر می‌دهد، آن را صریحاً مستثنا کن. تست: Assert `Version == 1` در T026.
- [X] T036 [P] `DA/Idempotency/IdempotencyStore.cs` که `IIdempotencyStore` را پیاده می‌کند:
  - `FindAsync` با `AsNoTracking` در `DbContext` جاری.
  - `FindCommittedAsync` در Scope تازه با `IServiceScopeFactory` و `DbContext` جدید.
- [X] T037 در `DA/IoC/OrderingPersistenceModule.cs`، `IdempotencyStore` را به‌عنوان `IIdempotencyStore` و `InstancePerLifetimeScope` ثبت کن.
- [X] T038 در `DA/Base/UnitOfWork.cs`:
  - `IdempotencyContext` و `TimeProvider` را تزریق کن.
  - اگر `Pending` هست: اول `ChangeTracker.DetectChanges()`، سپس شمارش Entryهای `Added` که `IAggregateRoot` هستند.
    - اگر دقیقاً 1 **نیست**: `InvalidOperationException` با پیام صریح. هیچ `SaveChanges` اجرا نمی‌شود و انتخاب حدسی وجود ندارد.
    - وگرنه یک `IdempotencyRecord` با `ResultId` برابر `((Id<Guid>)root.Id).Value` و `CreatedAt` از `TimeProvider` اضافه کن.
  - `DbUpdateException` با `PostgresException { SqlState: "23505", ConstraintName: PK_IdempotencyRecords }` را به `IdempotencyKeyConflictException` ترجمه کن.
- [X] T039 Migration را بساز:
  ```
  dotnet ef migrations add AddIdempotencyRecords -p src/Services/Ordering/Infrastructure/Ordering.DataAccess -s src/Services/Ordering/EndPoints/Ordering.WebApi -o Migrations
  ```
  - SQL را با `dotnet ef migrations script 20261120134743_initial AddIdempotencyRecords ...` بازبینی کن: فقط `CREATE TABLE`، PK، FK و Index، بدون `ALTER` یا `DROP` (quickstart.md §2).
  - `has-pending-model-changes` باید «no changes» بدهد.
  - فایل خروجی: `DA/Migrations/<timestamp>_AddIdempotencyRecords.cs`.

**Checkpoint گروه 3**: Build و Test سبز، با Docker. هنوز Endpoint نیست. ✅ انجام شد (2026-12-10): تست‌ها اول نوشته شدند و قرمز تأیید شد (42 تست، با Command جدید و Stubهای `IdempotencyRecord` و ثابت نام PK). بعد از پیاده‌سازی 207/207 سبز (35 تست PostgreSQL). Mutation check: حذف استثنای Interceptor → تست Version قرمز؛ حذف ترجمه `23505` → تست هم‌زمانی قرمز. انحراف‌ها و جزئیات:
- T029: کامنت «ترتیب پارامترها قرارداد است» **گذاشته نشد**؛ طبق اصلاح گروه 2 (مرتب‌سازی ordinal) کامنت می‌گوید «نام Propertyها جزء اثرانگشت v1 است، ترتیبشان نه». بندهای قدیمی data-model.md §2، research.md R4، quickstart.md و T016/T069 هنوز متن قدیمی دارند.
- T030: به‌جای `$` از `\z` استفاده شد؛ `$` در .NET قبل از `\n` پایانی هم Match می‌کند (تست `"key\n"`). نام فیلد در `PlaceOrderCommandValidator.IdempotencyKeyField`.
- T032/T033: نوع CLR ستون `ResultId` به‌جای `Guid`، `OrderId` است (با همان Converter؛ ستون همچنان `uuid`). EF، FK از نوع `Guid` به کلید `OrderId` را نمی‌پذیرد.
- T035: Interceptor فقط FKهایی را دنبال می‌کند که والد به فرزند Navigation دارد؛ تست جدا: افزودن سابقه برای سفارش موجود `Version` را 1 نگه می‌دارد.
- T038: Root تازه باید `Order` باشد (وگرنه `InvalidOperationException`)؛ Commit دوم در همان Scope سابقه را دوباره اضافه نمی‌کند (تست دارد).
- T028: مسابقه با یک `SaveChangesInterceptor` تستی (Rendezvous) روی Host جدا از `WithWebHostBuilder` قطعی شده: هر دو درخواست قبل از ذخیره از Lookup رد شده‌اند، پس Replay یکی فقط از مسیر `23505` می‌آید.
- T028 (افزوده پس از Review، 2026-12-11): `IdempotencyConflictPathTests` مسیر را قدم‌به‌قدم قطعی می‌کند. یک `DbTransactionInterceptor` تستی درخواست اول را بعد از ارسال INSERTها و قبل از Commit نگه می‌دارد (`SaveChangesInterceptor` نقطه‌ای بین INSERT و Commit ندارد). سپس درخواست دوم تا دیده شدن Lock wait در `pg_stat_activity` روی PK منتظر می‌ماند و بعد اولی آزاد می‌شود. یک `IIdempotencyStore` تستی (Decorator) تعداد فراخوانی `FindCommittedAsync` را می‌شمارد و باید دقیقاً 1 باشد. این تست برای محتوای برابر (Replay) و محتوای متفاوت (`IdempotencyKeyReusedException`) اجرا می‌شود. Decorator در `CreateHost` ثبت می‌شود، چون `ConfigureTestContainer` با Minimal hosting اجرا نمی‌شود. Mutation: حذف ترجمه `23505` هر دو را قرمز می‌کند. کل Solution: 209/209 سبز.
- T039: Migration `20261210171734_AddIdempotencyRecords`. SQL با `migrations script 20261203135327_AddOrderVersionConcurrencyToken AddIdempotencyRecords` بازبینی شد (Migration قبلی، نه `initial`؛ از `initial` سه Migration میانی هم در Script می‌آمد): فقط `CREATE TABLE` با PK و FK Cascade و `CREATE INDEX`. `has-pending-model-changes`: بدون تغییر.

پیشنهاد Commit:
`feat(ordering): persist idempotency records atomically with the order`

---

## گروه 4: WebApi، Minimal API، ProblemDetails و OpenAPI داخلی (ADR-0017، FR-002، FR-010 تا FR-014)

**هدف**:
- `POST /api/orders` با Minimal API.
- نگاشت Exception به ProblemDetails طبق ADR-0017.
- `traceId` همه‌جا.
- `x-internal` در OpenAPI.

تست‌ها بدون DB، روی Host واقعی در WebApi.Tests.

### تست‌ها (اول، قرمز)

- [X] T040 [P] `T.Api/ProblemDetailsMappingTests.cs`:
  - Factory تستی با یک Endpoint آزمایشی (`ConfigureTestServices` یا `IStartupFilter`، فقط در تست) که Exception دلخواه پرتاب می‌کند.
  - این Exceptionها را پوشش بده:
    - `ValidationException` با دو خطا
    - `BadHttpRequestException`
    - `BusinessRuleValidationException`
    - Ordering `DomainException`
    - `IdempotencyKeyReusedException`
    - `DbUpdateConcurrencyException`
    - `UnsupportedOrderStatusException`
    - `InvalidOperationException`
  - Assert کن: Status، `type` (contracts/problem-types.md)، `title`، `traceId` غیرخالی، و `Content-Type: application/problem+json`.
  - در 400: کلیدهای `errors` به camelCase (`items[1].quantity`) و `Idempotency-Key` بدون تغییر.
  - در 500: نبودِ `detail`، Stack trace و نام کلاس در بدنه.
  - 404 یک مسیر ناموجود هم `traceId` دارد.
- [X] T041 [P] `T.Api/OpenApiDocumentTests.cs`:
  - `GET /openapi/v1.json` شامل عمل `PlaceOrder` روی `POST /api/orders`، با `x-internal: true`.
  - پارامتر هدر `Idempotency-Key` الزامی است.
  - پاسخ‌های 201، 400، 422 و 500 وجود دارند (FR-014، contracts/place-order.openapi.yaml).
  - اگر `MapOpenApi` فقط در Development نگاشت می‌شود، Factory تست Environment را `Development` بگذارد و `DatabaseOptions:ApplyMigrationsOnStartup=false`.
- [X] T042 [P] در `T.Api/CompositionRootTests.cs`: همه `IExceptionHandler`ها به ترتیب ثبت و Resolve می‌شوند، و Handler عمومی 500 **آخر** است.

### پیاده‌سازی

- [X] T043 [P] `Api/ErrorHandling/ProblemTypes.cs`: ثابت‌های URN شامل `Validation`، `BusinessRule`، `IdempotencyKeyReused`، `ConcurrencyConflict` و `InternalError`،
  به‌علاوه `title`های ثابت (ADR-0017، contracts/problem-types.md).
- [X] T044 [P] `Api/ErrorHandling/ValidationExceptionHandler.cs`:
  - `FluentValidation.ValidationException` → 400 `ValidationProblemDetails`.
  - گروه‌بندی بر اساس `PropertyName`، با تبدیل مسیر به camelCase (`Items[1].Quantity` → `items[1].quantity`). `Idempotency-Key` بدون تغییر.
- [X] T045 [P] `Api/ErrorHandling/BadRequestExceptionHandler.cs`: `BadHttpRequestException` (بدنه غیرقابل‌خواندن) → 400 با `type` اعتبارسنجی، بدون جزئیات Parser.
- [X] T046 [P] `Api/ErrorHandling/IdempotencyKeyReusedExceptionHandler.cs` → 422 `idempotency-key-reused`.
- [X] T047 [P] `Api/ErrorHandling/DomainExceptionHandler.cs`: `Framework.Domain.Exceptions.DomainException` (پایه) → 422 `business-rule`، با `detail` برابر پیام Exception.
- [X] T048 [P] `Api/ErrorHandling/ConcurrencyExceptionHandler.cs`: `DbUpdateConcurrencyException` → 409 `concurrency-conflict`.
- [X] T049 [P] `Api/ErrorHandling/UnhandledExceptionHandler.cs`:
  - هر Exception دیگر → 500 `internal-error`، بدون `detail`.
  - `ILogger.LogError(exception, …)` با `traceId`.
- [X] T050 `Api/ErrorHandling/ProblemDetailsServiceCollectionExtensions.cs`:
  - `AddOrderingProblemDetails()` شامل `AddProblemDetails` با `CustomizeProblemDetails` که `traceId` را برابر `Activity.Current?.Id ?? HttpContext.TraceIdentifier` می‌گذارد.
  - ثبت Handlerها به ترتیب T044 تا T049، با Unhandled آخر.
  - پیش‌نیاز: T043 تا T049.
- [X] T051 [P] `Api/Endpoints/Orders/PlaceOrderRequest.cs`:
  - `PlaceOrderRequest` با `customerId`، `shippingAddress`، `billingAddress?` و `items`.
  - انواع آدرس و قلم، هم‌شکل `PlaceOrderAddressDTO` و `PlaceOrderItemDTO`.
  - قیدها طبق `data-model.md` `PlaceOrderRequest`، `Address` و `OrderItem`؛ اعتبارسنجی فقط در Validator، نه Attribute.
  - `PlaceOrderResponse(Guid OrderId)` در `Api/Endpoints/Orders/PlaceOrderResponse.cs`.
- [X] T052 `Api/Endpoints/Orders/OrdersEndpoints.cs`: `MapOrdersEndpoints(this IEndpointRouteBuilder)` با `MapGroup("/api/orders")` و `MapPost("/")`:
  - ورودی: `[FromHeader(Name = "Idempotency-Key")] string? key`، بدنه، `ICommandBus`، `IdempotencyContext` و `CancellationToken`.
  - Request را به `PlaceOrderCommand` تبدیل کن. اگر کلید `null` است، رشته خالی بفرست تا Validator 400 بدهد.
  - `DispatchAsync`؛ اگر `WasReplayed`، هدر `Idempotent-Replayed: true`.
  - `TypedResults.Created($"/api/orders/{id}", new PlaceOrderResponse(id))`.
  - نوع خروجی `Results<Created<PlaceOrderResponse>, ValidationProblem, ProblemHttpResult>`.
  - `WithName("PlaceOrder")`، `WithTags("Orders (internal)")`، `WithSummary` و `WithDescription` فارسی (متن contracts/place-order.openapi.yaml).
  - `ProducesProblem(400/422/500)`.
- [X] T053 [P] `Api/OpenApi/InternalEndpointTransformer.cs`: `IOpenApiOperationTransformer` که برای Endpointهای دارای Metadata `InternalEndpointAttribute` (یا `WithMetadata` معادل)، `x-internal: true` اضافه کند.
  - هدر `Idempotency-Key` را با `required`، `maxLength: 64` و `pattern` مستند کند.
  - ثبت در `AddOpenApi(o => o.AddOperationTransformer<…>())`.
- [X] T054 در `Api/Program.cs`:
  - `AddControllers` و `MapControllers` را حذف کن.
  - `AddOrderingProblemDetails()`، `app.UseExceptionHandler()`، `app.UseStatusCodePages()` (برای 404 و 405 با ProblemDetails)، `app.MapOrdersEndpoints()` و ثبت Transformer را اضافه کن.
  - ترتیب Middleware: ExceptionHandler اول.
- [X] T055 پوشه خالی `Api/Controllers/` را حذف کن. یک نمونه `POST /api/orders` با هدر `Idempotency-Key` به `Api/Ordering.WebApi.http` اضافه کن (quickstart.md §3).
- [X] T056 `dotnet test SalesPlatform.slnx --filter "FullyQualifiedName~Ordering.ArchitectureTests|FullyQualifiedName~Ordering.WebApi.Tests"`:
  وابستگی‌های لایه سبز. Application به EF و AspNetCore وابسته نیست.

**Checkpoint گروه 4**: Build و Test سبز؛ `dotnet run` و یک درخواست دستی 201 می‌دهد. ✅ انجام شد (2026-12-11): تست‌ها اول نوشته شدند و قرمز تأیید شد (20 تست WebApi؛ Handlerها به‌صورت Stub). بعد از پیاده‌سازی کل Solution 232/232 سبز. Mutation check: Handler عمومی 500 در اول زنجیره → 9 تست قرمز. انحراف‌ها و افزوده‌ها:
- **افزوده (درخواست مالک): سقف بدنه 256 KB** با `RequestSizeLimitAttribute` روی Endpoint و `Http/RequestBodySizeLimitMiddleware` (مستقل از سرور؛ TestServer سقف را اعمال نمی‌کند). پاسخ 413 با URN جدید `payload-too-large`: [ADR-0017 Amendment 1](../../docs/adr/0017-api-error-contract-problem-details.md)، problem-types.md و place-order.openapi.yaml به‌روز شدند. تست با `Content-Length` و Chunked، و تست «بزرگ‌ترین سفارش معتبر → 201».
- **افزوده (Review گروه 1):** قاعده تکراری و `RuleForEach` فقط برای `Items.Count <= MaxItems`، و پیام‌های سقف از روی `MaxItems`/`MaxQuantity`؛ از گروه 1 برقرار است (تست 51 قلم → فقط یک خطا روی `Items`). تغییری لازم نبود.
- T040: به‌جای Endpoint آزمایشی، `ICommandBus` در Factory تست (`Http/ApiTestFactory`) با یک Bus اسکریپتی جایگزین شد که بر اساس `Idempotency-Key` Exception می‌دهد. پس نگاشت از مسیر واقعی `POST /api/orders` آزموده می‌شود. همچنین تست‌های 201، `Location`، نگاشت Request → Command، هدر Replay، کلید مفقود → کلید خالی، 405، و لاگ Error با همان `traceId` در 500 اضافه شد. Decorator در `CreateHost` ثبت می‌شود، چون `ConfigureTestContainer` با Minimal hosting اجرا نمی‌شود.
- T045: بدنه غیرقابل‌خواندن → 400 با `errors.body` (پیام فارسی، بدون جزئیات Parser). `RouteHandlerOptions.ThrowOnBadRequest = true` در همه محیط‌ها، وگرنه بیرون از Development فقط 400 خالی برمی‌گشت.
- T046: `detail` متن ثابت است، نه پیام Exception (پیام شامل شناسه مشتری است).
- T052: نوع خروجی `Task<Created<PlaceOrderResponse>>` است، نه `Results<Created, ValidationProblem, ProblemHttpResult>`. Endpoint هرگز آن دو را برنمی‌گرداند (خطاها Exception هستند)، و 400/413/422/500 با `ProducesValidationProblem`/`ProducesProblem` مستند شده‌اند.
- T053: علاوه بر `x-internal`، Transformer هدر کلید را `required` با `minLength`/`maxLength`/`pattern` می‌کند. هدر در Binding اختیاری است تا کلید مفقود با بقیه خطاها از Validator بیاید.
- T054: `UseAuthorization` هم حذف شد (احراز هویت و Authorization تا فاز 5 نیست، و `AddAuthorization` با `AddControllers` رفته بود). `UseRouting` صریح شد تا Middleware سقف بدنه Endpoint را ببیند.
- T056: دو قاعده Architecture جدید: `ApplicationService ↛ EntityFrameworkCore` و `ApplicationService ↛ Microsoft.AspNetCore.Http`، به‌علاوه Self-test (`WebApi → AspNetCore.Http`).
- بررسی دستی روی Kestrel با یک Postgres موقت (Container حذف شد؛ رمز user-secrets با Container محلی `postgres` روی 5433 جور نیست: `28P01`): ‏201 + `Location`، Replay با `Idempotent-Replayed: true`، ‏422 `idempotency-key-reused`، کلید مفقود → 400 زیر `Idempotency-Key`، ‏413 (با طول و Chunked)، JSON خراب → 400، ‏404 با `traceId`، `x-internal: true`.

پیشنهاد Commit:
`feat(ordering-api): POST /api/orders with minimal API, ProblemDetails error contract and internal OpenAPI`

---

## گروه 5: تست‌های Integration روی HTTP واقعی (Story 1 تا 6، SC-001 تا SC-004)

**هدف**: اثبات رفتار پذیرش Spec از بیرون، با `OrderingApiFactory` و `HttpClient` واقعی روی Testcontainers.
- همه کلاس‌ها از `PostgresTestBase` مشتق می‌شوند. Assertها روی **همه** ردیف‌ها هستند (CLAUDE.md).
- اگر تستی قرمز شد، باگ در کد گروه‌های 1 تا 4 رفع می‌شود، نه با تضعیف تست.

### زیرساخت مشترک

- [X] T057 `T.Int/PlaceOrderApi/PlaceOrderRequests.cs`، سازنده داده:
  - درخواست معتبر (1 قلم، بدون آدرس صورت‌حساب) و نسخه‌های چندقلمی.
  - کمک‌متد `PostAsync(HttpClient, key, body)`.
  - کمک‌متد شمارش `Orders`، `OutboxMessages` و `IdempotencyRecords` از یک Scope تازه.
- [X] T058 `T.Int/Infrastructure/FailingSaveChangesInterceptor.cs` و `T.Int/Infrastructure/BlockingCommitInterceptor.cs`:
  - Failing: اولین `SavingChangesAsync` که `IdempotencyRecord` جدید دارد را با Exception شکست می‌دهد.
  - Blocking: `DbTransactionInterceptor.TransactionCommittingAsync` تا رهاشدن یک `TaskCompletionSource` صبر می‌کند و سپس Exception می‌دهد. INSERTها انجام شده‌اند و قفل ردیف نگه داشته می‌شود.
  - هر دو فقط از طریق Factory تست فعال می‌شوند.
- [X] T059 در `T.Int/PostgresFixture.cs`، `OrderingApiFactory` را با یک Overload یا Hook (`WithInterceptor(IInterceptor)`) گسترش بده:
  - با `ConfigureTestServices` و `services.ConfigureDbContext<OrderingDbContext>(o => o.AddInterceptors(...))`.
  - بدون Container دوم (CLAUDE.md: یک Collection).

### US1: ثبت یک سفارش معتبر (P1) 🎯 MVP

**Independent Test**: یک POST معتبر → 201 و `Location`؛ در DB یک سفارش، یک Outbox و یک سابقه.

- [X] T060 [P] [US1] `T.Int/PlaceOrderApi/PlaceOrderTests.cs`:
  - سناریو 1: 201، هدر `Location` برابر `/api/orders/{orderId}`، بدنه `orderId` برابر ردیف DB، وضعیت Pending، آدرس صورت‌حساب کپی آدرس ارسال، و نبودِ `Idempotent-Replayed`.
  - سناریو 2: چند قلم یک ارز → مبلغ کل برابر جمع.
  - سناریو 3: دقیقاً یک Outbox `OrderPlacedDomainEvent` با `EventId` برابر `Id` (FR-003).

### US2: تکرار همان درخواست (P1)

**Independent Test**: همان POST دو بار → یک `orderId` و یک سفارش.

- [X] T061 [P] [US2] `T.Int/PlaceOrderApi/IdempotentReplayTests.cs`:
  - سناریو 1: پاسخ دوم 201 با همان `Location`، همان بدنه و `Idempotent-Replayed: true`.
  - سناریو 2 و **SC-001 (پشت‌سرهم)**: 20 ارسال → همه یک `orderId`؛ DB 1، 1، 1.
  - Replay با `1.50` به‌جای `1.5` در قیمت هم Replay است (R4).

### US3: رد ورودی نامعتبر با پیام فارسی (P2)

**Independent Test**: POST نامعتبر → 400 `validation` با همه خطاهای فیلد؛ DB خالی.

- [X] T062 [P] [US3] `T.Int/PlaceOrderApi/InvalidInputTests.cs`:
  - سناریو 1: بدون قلم و `customerId` خالی → هر دو خطا در **یک** پاسخ (SC-004).
  - سناریو 2: تعداد 0 و قیمت منفی → `items[0].quantity` و `items[0].unitPriceAmount`.
  - سناریو 3: صفر سفارش و صفر سابقه، و ارسال بعدی معتبر با همان کلید 201 می‌دهد (FR-009).
  - کلید مفقود، 65 نویسه، یا با نویسه غیرمجاز → خطا زیر `Idempotency-Key` (FR-004، FR-016).
  - 51 قلم، تعداد 1001، و قلم تکراری → 400 (FR-017، FR-018).
  - بدنه غیر JSON → 400 `validation`.
  - همه پیام‌های `errors` غیرخالی و فارسی (حداقل یک نویسه عربی‌فارسی).

### US4: رد نقض قاعده کسب‌وکار (P2)

**Independent Test**: اقلام با دو ارز → 422 `business-rule`؛ DB خالی.

- [X] T063 [P] [US4] `T.Int/PlaceOrderApi/BusinessRuleTests.cs`:
  - سناریو 1: دو ارز → 422 با `type` برابر `urn:salesplatform:problem:business-rule`، متمایز از 400.
  - سناریو 2: صفر سفارش و صفر سابقه؛ ارسال بعدی اصلاح‌شده با همان کلید 201 می‌دهد.

### US5: همان کلید با محتوای متفاوت (P2)

**Independent Test**: ثبت، سپس همان کلید با `quantity` دیگر → 422 `idempotency-key-reused`.

- [X] T064 [P] [US5] `T.Int/PlaceOrderApi/KeyReuseTests.cs`:
  - سناریو 1: 422 با `type` برابر `urn:salesplatform:problem:idempotency-key-reused`.
  - سناریو 2: اقلام، مبلغ، وضعیت و `Version` سفارش اول تغییر نکرده؛ هنوز 1 سفارش و 1 Outbox.
  - **FR-005**: دو مشتری با یک کلید → دو سفارش و دو `orderId` متفاوت.

### US6: درخواست‌های هم‌زمان با یک کلید (P3)

**Independent Test**: درخواست‌های هم‌زمان → دقیقاً یک سفارش، همه با یک `orderId`.

- [X] T065 [US6] `T.Int/PlaceOrderApi/ConcurrentRequestsTests.cs`:
  - سناریو 1 و 2: دو درخواست هم‌زمان → هر دو 201 و یک `orderId`.
  - **SC-001 (هم‌زمان)**: **10** درخواست واقعاً هم‌زمان. همه `Task`ها پشت یک Barrier یا `TaskCompletionSource` آماده و با هم رها می‌شوند. هر درخواست `HttpClient` یا Request جدا دارد.
    - انتظار: همه 201 با یک `orderId`؛ DB 1، 1، 1؛ حداقل یک پاسخ `Idempotent-Replayed`.
- [X] T066 [US6] در `T.Int/PlaceOrderApi/ConcurrentRequestsTests.cs`، سناریو 3 با `BlockingCommitInterceptor` (T058):
  - درخواست اول قفل را نگه می‌دارد. درخواست دوم ارسال می‌شود و پشت قفل می‌ماند (تأیید با `pg_stat_activity` یا تأخیر کوتاه).
  - سپس اولی شکست می‌خورد (500) و دومی 201 می‌گیرد.
  - DB: 1 سفارش با `orderId` پاسخ دوم.

### معیارهای سراسری (SC-002، SC-003)

- [X] T067 [P] `T.Int/PlaceOrderApi/StorageFailureTests.cs` (**SC-002**)، با `FailingSaveChangesInterceptor`:
  - پاسخ 500 با `type` برابر `internal-error`؛ DB صفر سفارش، صفر Outbox و صفر سابقه.
  - تلاش بعدی با همان کلید و بدون Interceptor → 201 (FR-009).
- [X] T068 [P] `T.Int/PlaceOrderApi/ErrorContractTests.cs` (**SC-003**، FR-012، FR-013)، برای هر دسته قابل‌تولید از HTTP (400، 422 کسب‌وکار، 422 کلید و 500 از طریق Interceptor):
  - `Content-Type` برابر `application/problem+json`.
  - `type`، `title`، `status` و `traceId` غیرخالی.
  - بدنه شامل `   at `، `Exception`، `Npgsql`، `Ordering.` و `"Orders"` **نیست**.
  - `traceId` پاسخ 500 در لاگ ثبت شده باشد (Logger provider تستی).
  - (409 و `UnsupportedOrderStatus` از HTTP قابل‌تولید نیستند؛ در T040 پوشش داده شده‌اند.)

**Checkpoint گروه 5**: کل Solution سبز. ✅ انجام شد (2026-12-11): 29 تست HTTP جدید روی PostgreSQL. کل Solution 261/261 سبز. سه اجرای پشت‌سرهم تست‌های گروه هم پایدار بودند. هیچ باگی در کد تولیدی پیدا نشد؛ تنها قرمزی، خطای حساب در خود تست بود (`1250.50 × 2`) که اصلاح شد. Mutation check: حذف ترجمه `23505` → هر دو تست هم‌زمانی (2 و 10 درخواست) قرمز. جزئیات:
- **SC-001 (هم‌زمان) قطعی است:** هر 10 درخواست (هر کدام `HttpClient` و Request جدا) پشت یک `TaskCompletionSource` آماده و با هم رها می‌شوند. اولین Commit با `BlockingCommitInterceptor` نگه داشته می‌شود تا `pg_stat_activity` دقیقاً 9 جلسه در Lock wait نشان دهد، سپس آزاد می‌شود. درخواستی که در Lock wait است از Lookup کلید رد شده و INSERT فرستاده، پس Replay هر 9 درخواست فقط از مسیر `23505` → Conflict می‌آید. Assert: همه 201 با یک `orderId`، دقیقاً 9 پاسخ `Idempotent-Replayed`، و DB 1، 1، 1. سناریوهای 1 و 2 همین تست با 2 درخواست است (`Theory`).
- T058: `BlockingCommitInterceptor(failAfterRelease)` هر دو حالت را پوشش می‌دهد: آزادسازی و Commit (SC-001)، یا آزادسازی و شکست (T066). Exception تستی `SimulatedStorageFailureException` است. `LockWaits` و `CapturingLoggerProvider` در `T.Int/Infrastructure/` هستند.
- T059: `OrderingApiFactory.WithTestHooks(ILoggerProvider?, params IInterceptor[])` با `WithWebHostBuilder` روی همان Container و دیتابیس.
- T061: مقیاس قیمت (`1.50` و `1.5`) با `decimal` در JSON ساخته و قبل از ارسال روی متن خام بررسی می‌شود.
- T062: بدنه غیر JSON؛ کلید مفقود، 65 نویسه، `a.b` و `کلید`؛ 51 قلم (فقط خطای `items`)؛ تعداد 1001؛ قلم تکراری (`items[2]`).
- T064: «تغییر نکردن سفارش اول» با Snapshot وضعیت، `Version`، مبلغ و اقلام، قبل و بعد.
- T068: برای 400، ‏422 کسب‌وکار، ‏422 کلید و 500 (با `FailingSaveChangesInterceptor`). `traceId` پاسخ 500 همراه با Exception تستی در لاگ Error پیدا می‌شود.
- `IdempotencyConflictPathTests` (گروه 3) Interceptor خودش را دارد و به Infrastructure مشترک منتقل نشد.

پیشنهاد Commit:
`test(ordering-api): end-to-end tests for place order, idempotency and error contract`

---

## گروه 6: مستندات

- [X] T069 [P] `CLAUDE.md`:
  - **Current state**: Endpoint `POST /api/orders` وجود دارد. Feature فعال را بسته اعلام کن.
  - **Layout**: WebApi شامل `Endpoints/`، `ErrorHandling/` و `OpenApi/`؛ Controllers حذف.
  - **Conventions**:
    - Minimal API و `TypedResults`.
    - قرارداد خطا با URNها (ADR-0017)، و هر Exception برنامه‌ای نباید از `DomainException` مشتق شود.
    - `IIdempotentCommand` و هدر `Idempotency-Key` (ADR-0013).
    - ترتیب پارامترهای Command قرارداد Fingerprint است.
  - **Framework.Application**: namespace `Idempotency` به فهرست انواع.
  - **Open items**: حذف «Controllers/ is empty»، «No exception→ProblemDetails mapping» و «`DbUpdateConcurrencyException` is not mapped».
  - **Gotchas**:
    - `UnitOfWork` با سابقه در انتظار دقیقاً یک Aggregate جدید می‌خواهد.
    - `FindCommittedAsync` Scope تازه می‌سازد.
    - `OrderState.From` → `UnsupportedOrderStatusException`.
- [X] T070 [P] `docs/CHECKPOINT.md`:
  - بخش «Milestoneهای انجام‌شده» (Ordering WebApi و Application) را به‌روز کن.
  - موارد «وضعیت فعلی» را حذف یا به‌روز کن (خط حدود 183 Endpoint، خط حدود 187 Conflict 409).
  - در «فاز فعال»، T3 و T4 ✅، قدم بعدی T5.
- [X] T071 [P] `docs/ROADMAP.md`:
  - آیتم 1.1: متن `OrdersController` → Minimal API؛ ✅ Endpoint.
  - 1.2 ✅، با ارجاع به ADR-0017 (NotFound برای T5 باقی).
  - 1.3 ✅، با ارجاع به ADR-0013.
- [X] T072 [P] تیک اقدامات ADRها، فقط ستون وضعیت اقدام و نه محتوای تصمیم:
  - `docs/adr/0013-idempotent-commands.md`، `docs/adr/0017-api-error-contract-problem-details.md` و Amendment 2 در `docs/adr/0011-order-lifecycle-state-pattern.md`.
  - اقدامات 2 و 3 در `docs/adr/0006-cqrs-command-query-handlers.md`.
  - `docs/plans/phase-1.md`: DoD T3 و T4 و Backlog «UnsupportedOrderStatusException» انجام‌شده.
- [X] T073 در `docs/plans/phase-1.md`، بخش Spec Kit، یادداشت «ارزیابی بعد از T4» را برای تصمیم مالک آماده کن: چه کمک کرد و چه تشریفات بود. تصمیم ادامه یا کنار گذاشتن با مالک است.
- [X] T074 اعتبارسنجی نهایی طبق `specs/001-place-order-api/quickstart.md`:
  - `dotnet build` و `dotnet test SalesPlatform.slnx` (با Docker) سبز.
  - `has-pending-model-changes` بدون تغییر.
  - بررسی دستی §3.
  - خلاصه فایل‌های تغییرکرده و پیشنهاد پیام Commit برای مالک. بدون Commit.

**Checkpoint گروه 6**: پیشنهاد Commit: `docs: place-order API and idempotency (T3, T4)`

یادداشت اجرای گروه 6 (2026-12-11):
- T069: قاعده Fingerprint در CLAUDE.md به شکل درست ثبت شد («نام Propertyها جزء قرارداد v1 است، ترتیبشان نه»)، نه متن قدیمی «ترتیب پارامترها». متن قدیمی هنوز در `data-model.md` §2، `research.md` R4، `quickstart.md` و T016/T029 مانده است.
- T074: Build بدون Warning؛ `dotnet test` با Docker: 261 تست سبز؛ `has-pending-model-changes`: بدون تغییر. بررسی دستی §3 در گروه 4 روی Container موقت انجام شد. گروه 6 کد را تغییر نداد و تکرار نشد؛ دیتابیس توسعه به‌خاطر ناهماهنگی رمز user-secrets (`28P01`) هنوز در دسترس نیست.

---

## Dependencies & Execution Order

```text
T001 ─► گروه 1 ─► گروه 2 ─► گروه 3 ─► گروه 4 ─► گروه 5 ─► گروه 6
```

- **گروه 1** مستقل است و فقط به Baseline نیاز دارد.
- **گروه 2** مستقل از گروه 1 است و می‌تواند موازی با آن انجام شود. ترتیب Commit پیشنهادی همان ترتیب بالاست.
- **گروه 3** به گروه 2 (انواع Framework) و به T010 (Validator همان فایل) وابسته است.
- **گروه 4** به گروه 3 وابسته است (`IdempotencyContext.WasReplayed`، سازنده Command، `IdempotencyKeyReusedException`).
- **گروه 5** به گروه 4 وابسته است.
- **گروه 6** بعد از سبز شدن گروه 5.

**داخل هر گروه**: تست‌ها، سپس انواع یا موجودیت‌ها، سپس سیم‌کشی (Module، Program)، سپس Migration و اجرای تست.

**وابستگی Storyها در گروه 5**: همه به T057 تا T059 وابسته‌اند و بین خودشان مستقل‌اند. T066 و T067 به T058 وابسته‌اند.

## Parallel Opportunities

- گروه 1: T002 تا T006 (تست‌ها، سه فایل) با هم؛ T007 و T009 و T010 با هم.
- گروه 2: T012 تا T014 با هم؛ T015 تا T019 با هم.
- گروه 3: T023 تا T028 با هم؛ T032، T033 و T036 با هم.
- گروه 4: T040 تا T042 با هم؛ T043 تا T049، T051 و T053 با هم.
- گروه 5: پس از T057 تا T059، T060 تا T064 و T067 و T068 با هم (کلاس‌های جدا، یک Collection؛ xUnit آن‌ها را سریالی اجرا می‌کند، ولی نوشتن موازی است).

### Parallel Example: گروه 5

```text
Task: "T060 [US1] PlaceOrderTests in tests/Services/Ordering/Ordering.IntegrationTests/PlaceOrderApi/PlaceOrderTests.cs"
Task: "T061 [US2] IdempotentReplayTests in .../PlaceOrderApi/IdempotentReplayTests.cs"
Task: "T062 [US3] InvalidInputTests in .../PlaceOrderApi/InvalidInputTests.cs"
Task: "T063 [US4] BusinessRuleTests in .../PlaceOrderApi/BusinessRuleTests.cs"
Task: "T064 [US5] KeyReuseTests in .../PlaceOrderApi/KeyReuseTests.cs"
```

## Implementation Strategy

- **MVP**:
  - گروه‌های 1 تا 4 و T057 و T060 ([US1]): ثبت سفارش از HTTP با قرارداد خطا.
  - Idempotency از گروه 3 در MVP فعال است، چون هدر اجباری است (FR-004). پس MVP بدون US2 معنا ندارد. **MVP واقعی: US1 + US2** (هر دو P1).
- **تحویل تدریجی**: هر گروه یک Commit جدا با Build و Test سبز. مالک بعد از هر گروه Review می‌کند. `/speckit-implement` گروه‌به‌گروه اجرا می‌شود، نه یکجا (phase-1، بخش Spec Kit).
- **قبل از `/speckit-implement`**: `/speckit-analyze` (Constitution، Governance).

## Notes

- Git workflow: بدون Commit، Push یا Merge، مگر با درخواست صریح مالک؛ بدون Attribution ابزار.
- پیام `DomainException` انگلیسی؛ پیام Validator فارسی.
- هیچ تست DB روی InMemory نیست. تست‌های بدون DB فقط مدل EF، Container و Host را بررسی می‌کنند.
- SC-005 (زمان پاسخ): Deferred به فاز 6؛ Task ندارد.
