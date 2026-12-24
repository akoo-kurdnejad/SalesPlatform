---
description: "Task list for 002-order-queries-lifecycle (phase 1 T5)"
---

# Tasks: خواندن سفارش‌ها و لغو و تأیید سفارش از طریق API

**Input**: `specs/002-order-queries-lifecycle/` (plan.md، spec.md، research.md، data-model.md، contracts/، quickstart.md)

**ADRها**: [ADR-0006](../../docs/adr/0006-cqrs-command-query-handlers.md)، [ADR-0011 Amendment 3](../../docs/adr/0011-order-lifecycle-state-pattern.md)، [ADR-0017 Amendment 2](../../docs/adr/0017-api-error-contract-problem-details.md). هر سه Accepted هستند.

**Branch**: `feature/phase1-t5-order-queries-lifecycle`

**Tests**: الزامی است (Constitution، بخش «کیفیت»). در هر گروه اول تست نوشته می‌شود و باید **قرمز** شود، بعد پیاده‌سازی.
اگر تست به نوعی نیاز دارد که هنوز نیست، اول Stub آن نوع ساخته می‌شود تا تست کامپایل شود و به دلیل درست قرمز شود.

**Organization**: هر Phase یک **گروه** است (ADR-0018، بند 4). هر گروه:
- با `dotnet build SalesPlatform.slnx` بدون Warning و `dotnet test SalesPlatform.slnx` (با Docker) سبز تمام می‌شود.
- جدا Review و Commit می‌شود. Commit با مالک است؛ پیشنهاد پیام در انتهای گروه آمده است.
- اگر طراحی حین کار عوض شد، همان گروه سندهای Spec را هم اصلاح می‌کند.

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
| `T.Arch/` | `tests/Services/Ordering/Ordering.ArchitectureTests/` |
| `T.Int/` | `tests/Services/Ordering/Ordering.IntegrationTests/` |
| `T.FwApp/` | `tests/Framework/Framework.Application.Tests/` |

---

## Phase 1: Setup

- [x] T001 Baseline را تأیید کن (ریشه ریپو): Branch درست، `dotnet tool restore`، و سبز بودن `dotnet build SalesPlatform.slnx` و `dotnet test SalesPlatform.slnx` با Docker، قبل از هر تغییر کد
- [x] T002 [P] متن کهنه «Proposed» را در `specs/002-order-queries-lifecycle/plan.md` (سرآیند ADRها، ردیف VI جدول Constitution، نتیجه Gate، درخت سندها) و `specs/001-place-order-api/contracts/problem-types.md` (بند `If-Match`) به Accepted اصلاح کن

---

## Phase 2: Foundational

**Purpose**: پایه مشترک Storyها در سه گروه. هیچ رفتار HTTP جدیدی هنوز دیده نمی‌شود.

**⚠️ CRITICAL**: هیچ Story قبل از پایان این Phase شروع نمی‌شود.

### گروه 1: Query side در Framework (R1، FR-007، FR-018)

قواعد Build سخت‌گیرانه Framework برقرار است ([framework.md](../../.claude/rules/framework.md)): `ConfigureAwait(false)`، XML docs، `ArgumentNullException.ThrowIfNull`.

- [x] T003 `T.FwApp/AutofacQueryBusTests.cs` را با Query، Handler و Validator تستی بنویس (Container واقعی Autofac با `CqrsModule`؛ Handler تستی جدا از ماژول ثبت می‌شود، مثل DataAccess):
  - `QueryAsync` نتیجه Handler را برمی‌گرداند و `CancellationToken` را عبور می‌دهد؛ Query برابر `null` → `ArgumentNullException`
  - Query نامعتبر → یک `ValidationException` با همه خطاها، و Handler اجرا نمی‌شود
  - Query بدون Validator اجرا می‌شود
  - `ValidationQueryHandlerDecorator` دقیقاً یک بار دور Handler است، حتی وقتی Handler در ماژول دیگری ثبت شده باشد
- [x] T004 [P] `FwApp/Validation/ValidationQueryHandlerDecorator.cs` را بساز: `sealed`، `<TQuery, TResult> : IQueryHandler<TQuery, TResult>`، هم‌الگو با `ValidationCommandHandlerDecorator<,>`، با همان `CommandValidator.ValidateAsync` و فیلد `_inner` (تست زنجیره به این نام تکیه دارد)
- [x] T005 [P] `FwApp/Autofac/AutofacQueryBus.cs` را بساز: پیاده‌سازی `IQueryBus`، هم‌الگو با `AutofacCommandBus`
- [x] T006 در `FwApp/Autofac/CqrsModule.cs`، `AutofacQueryBus` را به‌عنوان `IQueryBus` (`InstancePerLifetimeScope`) و Decorator اعتبارسنجی Query را ثبت کن و XML doc کلاس را به‌روز کن. ماژول `IQueryHandler<,>` را Scan **نمی‌کند** (پیش‌نیاز: T004، T005)

**Checkpoint گروه 1**: `dotnet test SalesPlatform.slnx --filter "FullyQualifiedName~Framework."` و سپس کل Solution سبز. پیشنهاد Commit: `feat(framework): query bus and validation decorator for queries`

### گروه 2: دسته‌های خطای 404 و 412 (ADR-0017 Amendment 2، FR-002، FR-019)

هر دو دسته با هم می‌آیند، چون یک Amendment‌اند. استفاده‌کننده 412 در US5 است.

- [x] T007 [P] در `T.Api/Http/ApiTestFactory.cs` کلیدهای `not-found` و `version-mismatch` را به `Failures` اضافه کن و در `T.Api/Http/ProblemDetailsMappingTests.cs` تست بنویس: 404 و 412 با `type` متناظر در [problem-types.md](../001-place-order-api/contracts/problem-types.md)، با `title` و `traceId`، **بدون** `detail` و `errors`؛ شناسه و نسخه سفارش در بدنه نیست
- [x] T008 [P] در `T.Api/CompositionRootTests.cs`، فهرست `Exception_handlers_resolve_in_order_with_the_catch_all_last` را با دو Handler جدید، بعد از `ConcurrencyExceptionHandler` و قبل از `UnhandledExceptionHandler`، به‌روز کن
- [x] T009 [P] `App/Exceptions/OrderNotFoundException.cs` (با `Guid OrderId`) و `App/Exceptions/OrderVersionMismatchException.cs` (با `OrderId`، `ExpectedVersion`، `ActualVersion`) را بساز: `public sealed`، پیام انگلیسی، مستقیم از `Exception` و نه `DomainException` (data-model.md §5)
- [x] T010 [P] در `Api/ErrorHandling/ProblemTypes.cs` ثابت‌های `NotFound` و `PreconditionFailed` و `title`های آن‌ها را اضافه کن
- [x] T011 `Api/ErrorHandling/OrderNotFoundExceptionHandler.cs` و `Api/ErrorHandling/OrderVersionMismatchExceptionHandler.cs` را هم‌الگو با `ConcurrencyExceptionHandler` بساز و در `Api/ErrorHandling/ProblemDetailsServiceCollectionExtensions.cs` به ترتیب T008 ثبت کن (پیش‌نیاز: T009، T010)

**Checkpoint گروه 2**: کل Solution سبز. پیشنهاد Commit: `feat(ordering-api): not-found and precondition-failed problem types`

### گروه 3: ردیف‌های خواندنی و ابزار تست (R2، [شرایط ردیف‌های خواندنی](plan.md#شرایط-ردیفهای-خواندنی))

- [x] T012 `T.DA/ReadRowModelTests.cs` را با `IDesignTimeModel` بنویس (الگوی `IdempotencyRecordModelTests`):
  - هر ستون `OrderReadRow` و `OrderItemReadRow` در جدول مدل نوشتن وجود دارد، با همان نوع ستون و همان Nullability؛ ستون‌های Owned type (`Shipping_*`، `Billing_*`، `TotalAmount`، `Currency`، `UnitPrice_*`) هم سنجیده می‌شوند
  - مجموعه ستون‌های هر ردیف همان فهرست data-model.md §6 است
  - ردیف‌ها به View نگاشت شده‌اند و `GetTableName()` آن‌ها `null` است
  - Self-test: همان مقایسه روی یک مدل کوچک تستی با نوع ستون متفاوت، ناهماهنگی را گزارش می‌کند
- [x] T013 [P] `DA/Queries/OrderReadRow.cs` و `DA/Queries/OrderItemReadRow.cs` را بساز: `internal sealed`، فقط نوع‌های ساده، `Status` از نوع `string`، Navigation فقط `OrderReadRow.Items`. ستون‌ها: `data-model.md` §6 `OrderReadRow` و `OrderItemReadRow`
- [x] T014 [P] `DA/Queries/Configuration/OrderReadRowConfiguration.cs` و `DA/Queries/Configuration/OrderItemReadRowConfiguration.cs` را بساز: `ToView` با Schema `Ordering`، کلید `Id`، رابطه با `OrderId`، و نام، نوع و طول **صریح** هر ستون برابر `DA/Configuration/OrderConfiguration.cs` و `DA/Configuration/OrderItemConfiguration.cs`. `ApplyConfigurationsFromAssembly` آن‌ها را پیدا می‌کند
- [x] T015 `dotnet ef migrations has-pending-model-changes` (مسیرها در CLAUDE.md) باید «بدون تغییر» بدهد. هر تغییر یعنی نگاشت `DA/Queries/Configuration/` اشتباه است؛ Migration نساز
- [x] T016 [P] `T.Int/OrdersApi/OrdersApi.cs` را بساز، کمک‌متدهای مشترک تست‌های HTTP این فیچر:
  - ساخت سفارش از Domain و ذخیره با `OrderingDbContext`، با `CustomerId`، `CreatedAt` و اقلام دلخواه
  - تعیین وضعیت با SQL خام (مثل `OrderConcurrencyTests`)
  - ارسال GET، لغو و تأیید، با بدنه و `If-Match` اختیاری (`TryAddWithoutValidation`، تا مقدار بدقالب هم فرستاده شود)
  - Snapshot از `Status`، `Version` و همه ردیف‌های Outbox در یک Scope تازه، برای مقایسه قبل و بعد
- [x] T017 [P] `T.Int/Infrastructure/CapturingCommandInterceptor.cs` را بساز: `DbCommandInterceptor` که متن دستورهای SQL را نگه می‌دارد، برای استفاده با `WithTestHooks`

**Checkpoint گروه 3**: کل Solution سبز، Migration جدیدی نیست. پیشنهاد Commit: `feat(ordering): read rows for queries, checked against the write model`

---

## Phase 3 (گروه 4): User Story 1 - دیدن جزئیات یک سفارش (Priority: P1) 🎯 MVP

**Goal**: `GET /api/orders/{id}` با همه فیلدهای FR-001 و `ETag`، از مسیر `IQueryBus`.

**Independent Test**: سفارش دوقلمی با مقدار متفاوت در هر فیلد ذخیره و از HTTP خوانده می‌شود؛ همه فیلدها درست و سفارش بدون تغییر است.

### تست‌ها (اول، قرمز)

- [x] T018 [P] [US1] `T.App/GetOrderByIdQueryValidatorTests.cs`: `Guid.Empty` → خطا با `PropertyName` برابر `Id` و پیام فارسی؛ شناسه معتبر قبول
- [x] T019 [P] [US1] `T.Arch/QueryHandlerDependencyTests.cs` (SC-001، R3): اسمبلی `Framework.Application` را هم بارگذاری کن
  - هیچ کلاس `IQueryHandler<,>` به `Order`، `OrderItem` یا `IOrderRepository` وابسته نیست
  - مجموعه Query Handlerها خالی نیست
  - Self-test: همان قاعده روی `OrderRepository` شکست می‌خورد
- [x] T020 [P] [US1] در `T.Api/CompositionRootTests.cs`: `IQueryBus` از نوع `AutofacQueryBus` است؛ زنجیره Handler جزئیات دقیقاً `ValidationQueryHandlerDecorator` → `GetOrderByIdQueryHandler` است
- [x] T021 [P] [US1] `T.Api/Http/GetOrderEndpointTests.cs`، و در `T.Api/Http/ApiTestFactory.cs` یک `IQueryBus` اسکریپتی که Queryها را ثبت می‌کند:
  - 200 با نام فیلدهای قرارداد (`OrderDetails` در contracts/orders.openapi.yaml)، `ETag` برابر `"<version>"` با علامت نقل، و بدون `version` در بدنه
  - شناسه بدقالب → 400 `validation` زیر کلید `id` با پیام فارسی، و Query فرستاده نمی‌شود
- [x] T022 [P] [US1] در `T.Api/Http/OpenApiDocumentTests.cs`: عمل `GetOrderById` با `x-internal`، توضیح FR-020، پارامتر `id` با `format: uuid`، هدر پاسخ `ETag`، و پاسخ‌های 200، 400، 404 و 500
- [x] T023 [P] [US1] `T.Int/OrdersApi/GetOrderTests.cs`:
  - سفارش دوقلمی با مقدار **متفاوت** در هر فیلد و هر دو آدرس: هر فیلد از ستون درست آمده (لایه Integration شرایط ردیف‌های خواندنی)؛ جمع `lineTotal`ها برابر `totalAmount`؛ `ETag: "1"`
  - `Location` پاسخ ثبت سفارش از HTTP همان سفارش را برمی‌گرداند
  - `province` ثبت‌نشده → رشته خالی
  - شناسه ناموجود → 404 `not-found` با `traceId`؛ شناسه بدقالب → 400
  - هر 11 مقدار `OrderStatus` با همان وضعیت خوانده می‌شود (FR-008)
  - کل جزئیات با **یک** دستور SQL خوانده می‌شود (`CapturingCommandInterceptor`)، تا `ETag` و بدنه از یک لحظه باشند (R4)

### پیاده‌سازی

- [x] T024 [P] [US1] `App/DTOs/Orders/OrderDetailsDTO.cs`، `App/DTOs/Orders/OrderAddressDTO.cs` و `App/DTOs/Orders/OrderDetailsItemDTO.cs` را به شکل `sealed record` بساز؛ فیلدها و قیدها طبق `data-model.md` §2: `OrderDetailsDTO.Status`، `OrderDetailsDTO.CreatedAt`، `OrderDetailsDTO.Version`، `OrderAddressDTO.Province`، `OrderDetailsItemDTO.LineTotal`
- [x] T025 [US1] `App/Features/Orders/Queries/GetOrderByIdQuery.cs` و `App/Features/Orders/Queries/GetOrderByIdQueryValidator.cs` را بساز؛ قید طبق `data-model.md` `GetOrderByIdQuery.OrderId`. خطا با `OverridePropertyName("Id")` گزارش می‌شود تا کلید آن در پاسخ `id` باشد
- [x] T026 [US1] `DA/Queries/GetOrderByIdQueryHandler.cs` را بساز: `public sealed`، `context.Set<OrderReadRow>().AsNoTracking()` با `Select` مستقیم به DTO، اقلام به ترتیب `Id`، `LineTotal` در SQL، و `OrderNotFoundException` اگر ردیفی نبود
- [x] T027 [US1] در `DA/IoC/OrderingPersistenceModule.cs` اسمبلی DataAccess را برای `IQueryHandler<,>` با `InstancePerLifetimeScope` Scan کن، هم‌الگو با Scan فرمان‌ها در `CqrsModule`
- [x] T028 [P] [US1] کمک‌کلاس‌های HTTP را در `Api/Http/` بساز (R4، R10):
  - `Api/Http/OrderETag.cs`: `Format(long version)` که `"<version>"` با علامت نقل می‌دهد
  - `Api/Http/RequestFormat.cs`: تبدیل `string?` به `Guid` که خطاهای قالب یک درخواست را جمع می‌کند و در پایان یک `ValidationException` با پیام فارسی می‌دهد
- [x] T029 [US1] `Api/Endpoints/Orders/OrderDetailsResponse.cs` (بدون `version`) را بساز و `GET /{id}` را در `Api/Endpoints/Orders/OrdersEndpoints.cs` اضافه کن: `id` از نوع `string` و بدون قید `:guid`، ارسال از `IQueryBus`، نوشتن `ETag`، و `WithName`، `WithSummary`، `WithDescription`، `InternalEndpointAttribute` و `Produces*` طبق قرارداد (پیش‌نیاز: T025، T028)
- [x] T030 [US1] `Api/OpenApi/OrderContractTransformer.cs` را بساز و در `Api/Program.cs` ثبت کن: قالب پارامتر `id` و هدر پاسخ `ETag`. این‌ها را تولیدکننده نمی‌داند، چون پارامتر به شکل `string` گرفته می‌شود

**Checkpoint گروه 4**: کل Solution سبز؛ US1 مستقل کار می‌کند. Mutation check: جابه‌جایی نگاشت دو آدرس در ردیف خواندنی → T023 قرمز. پیشنهاد Commit: `feat(ordering-api): GET /api/orders/{id} with ETag`

---

## Phase 4 (گروه 5): User Story 2 - فهرست سفارش‌های یک مشتری (Priority: P1)

**Goal**: `GET /api/orders?customerId=&page=&pageSize=`، جدیدترین اول، با تعداد کل و Index ترکیبی.

**Independent Test**: چند سفارش برای یک مشتری و یکی برای مشتری دیگر؛ فهرست فقط سفارش‌های مشتری اول را به ترتیب و با تعداد کل درست می‌دهد.

### Index (اول از همه؛ Commit اول)

این سه Task به همین ترتیب و قبل از T031 انجام می‌شوند، تا ریسک Migration پیش از بقیه گروه روشن شود. برنامه شکست T045 در [Dependencies](#dependencies--execution-order) است.

- [x] T044a [US2] `T.Int/OrdersCustomerListIndexTests.cs` را بنویس (اول قرمز): `IX_Orders_CustomerId_CreatedAt_Id` در دیتابیس واقعی وجود دارد، ترتیب و جهت ستون‌های آن برابر data-model.md §7 است، و `pg_index.indisvalid = true`
  - **پیش‌شرط:** `git status` تمیز باشد؛ گروه 4 و سندهای Spec 002 Commit شده باشند. اگر تمیز نیست، متوقف شو و گزارش بده
  - Index در مدل Concurrently اعلام شده است (`IsCreatedConcurrently()`، از `IDesignTimeModel`). این از مدل سنجیده می‌شود، چون PostgreSQL روش ساخت Index را نگه نمی‌دارد
- [x] T044 [US2] Index را در `DA/Configuration/OrderConfiguration.cs` اعلام کن: `HasIndex` با `IsDescending(false, true, true)` و `IsCreatedConcurrently()` (data-model.md §7). تا T045 تست‌های Integration به‌خاطر تغییر ثبت‌نشده مدل قرمز می‌مانند
- [x] T045 [US2] با `/add-migration AddOrdersCustomerListIndex` فایل `DA/Migrations/<timestamp>_AddOrdersCustomerListIndex.cs` را بساز:
  - SQL فقط یک `CREATE INDEX CONCURRENTLY` با `suppressTransaction: true` دارد؛ `Down` همان Index را حذف می‌کند
  - Migration روی دیتابیس محلی اجرا **نمی‌شود**
  - اجرای واقعی `MigrateAsync` با این دستور هنوز آزموده نشده است (plan.md، ریسک‌ها). اگر در Fixture شکست خورد یا معلق ماند، متوقف شو و گزارش بده؛ `CONCURRENTLY` را بدون نظر مالک حذف نکن
  - **معیار موفقیت** (هر سه لازم است):
    1. Fixture با `MigrateAsync` بالا می‌آید و معلق نمی‌ماند
    2. همه تست‌هایی که پیش از گروه 5 سبز بودند سبز می‌مانند. از گروه 5 تا اینجا فقط تست T044a نوشته شده است
    3. `pg_index.indisvalid = true` برای `IX_Orders_CustomerId_CreatedAt_Id` (T044a سبز می‌شود)

### تست‌ها (اول، قرمز)

- [x] T031 [P] [US2] `T.App/GetCustomerOrdersQueryValidatorTests.cs`: مرزهای `data-model.md` `GetCustomerOrdersQuery.CustomerId`، `GetCustomerOrdersQuery.Page` و `GetCustomerOrdersQuery.PageSize`؛ همه خطاها در یک نتیجه و با پیام فارسی
- ~~T032 [P] [US2] `T.DA/CustomerOrdersIndexModelTests.cs`: Index مدل برابر data-model.md §7 است (نام، ترتیب ستون‌ها، جهت نزولی) و Concurrently اعلام شده است~~ حذف شد: T044a همین را می‌سنجد
- [x] T033 [P] [US2] در `T.Api/CompositionRootTests.cs`: زنجیره Handler فهرست دقیقاً `ValidationQueryHandlerDecorator` → `GetCustomerOrdersQueryHandler` است
- [x] T034 [P] [US2] `T.Api/Http/GetCustomerOrdersEndpointTests.cs`:
  - بدون `page` و `pageSize` → Query با 1 و 20
  - `customerId`، `page` و `pageSize` هر سه بدقالب → هر سه خطا در **یک** پاسخ 400، زیر نام خودشان
  - `abc`، رشته خالی و عدد بزرگ‌تر از `int` → 400؛ عدد منفی از تبدیل عبور می‌کند و به Validator می‌رسد
  - `customerId` نیامده → Query با `Guid.Empty` (Validator آن را رد می‌کند)
- [x] T035 [US2] در `T.Api/Http/ProblemDetailsMappingTests.cs`، تست `Wrong_method_is_a_405_problem_with_a_traceId` را از `GET` به `DELETE` تغییر بده: `GET /api/orders` دیگر 405 نیست
- [x] T036 [P] [US2] در `T.Api/Http/OpenApiDocumentTests.cs`: عمل `GetCustomerOrders` با `x-internal`، هشدار ناامن بودن `customerId` تا فاز 5، `customerId` الزامی، حد و پیش‌فرض `page` و `pageSize`، و پاسخ‌های 200، 400 و 500
- [x] T037 [P] [US2] `T.Int/OrdersApi/GetCustomerOrdersTests.cs`:
  - سناریوهای 1 تا 6 Story 2، با سفارش یک مشتری دیگر در دیتابیس
  - SC-005: 25 سفارش، چند تا با `CreatedAt` یکسان؛ با هر `pageSize` از 1 تا 100 همه بدون تکرار و به ترتیب. ترتیب مورد انتظار شناسه‌ها را با مقایسه Ordinal رشته `Guid` بساز، چون ترتیب `Guid.CompareTo` با `uuid` در PostgreSQL فرق دارد
    - یک بار هم بدون Index scan (`T.Int/Infrastructure/NoIndexScanInterceptor.cs`). یافته Mutation check: پیمایش `IX_Orders_CustomerId_CreatedAt_Id` ردیف‌ها را خودش به ترتیب `Id DESC` می‌دهد، پس بدون این حالت حذف `ThenByDescending(Id)` سبز می‌ماند. ترتیب نباید به Plan تکیه کند
  - `page=2147483647` → 200 با فهرست خالی و تعداد کل درست، نه 500
  - `itemCount` تعداد ردیف‌هاست، نه جمع `quantity`
  - SQL ثبت‌شده `count(*)` دارد و ستون‌های اقلام مثل `ProductName` را نمی‌خواند؛ صفحه بعد از آخرین فقط Query شمارش دارد
- [x] T038 [P] [US2] `T.Int/OrdersApi/ReadsHaveNoEffectTests.cs` (SC-001، FR-006): یک سفارش در هر 11 وضعیت؛ دست‌کم 20 خواندن جزئیات و فهرست؛ Snapshot وضعیت، نسخه و Outbox قبل و بعد برابر است

### پیاده‌سازی

- [x] T039 [US2] `App/DTOs/Orders/OrderSummaryDTO.cs` و `App/DTOs/Orders/OrderSummaryPageDTO.cs` را طبق `data-model.md` §2 `OrderSummaryDTO` و `OrderSummaryPageDTO` بساز
- [x] T040 [US2] `App/Features/Orders/Queries/GetCustomerOrdersQuery.cs` و `App/Features/Orders/Queries/GetCustomerOrdersQueryValidator.cs` را بساز؛ قیدها طبق `data-model.md` `GetCustomerOrdersQuery.CustomerId`، `GetCustomerOrdersQuery.Page` و `GetCustomerOrdersQuery.PageSize`. `DefaultPageSize` و `MaxPageSize` ثابت عمومی Validator هستند و پیام‌ها از روی آن‌ها ساخته می‌شوند
- [x] T041 [US2] `DA/Queries/GetCustomerOrdersQueryHandler.cs` را طبق R7 و R8 بساز: اول `count`؛ Offset با `long`؛ اگر Offset به `totalCount` رسید، بدون Query دوم فهرست خالی؛ ترتیب `CreatedAt` و سپس `Id`، هر دو نزولی؛ `Items.Count()` داخل `Select`
- [x] T042 [US2] تبدیل `string?` به `int` (Invariant، با علامت منفی) را به `Api/Http/RequestFormat.cs` اضافه کن، `Api/Endpoints/Orders/OrderSummaryPageResponse.cs` را بساز و `GET /` را با متادیتای قرارداد در `Api/Endpoints/Orders/OrdersEndpoints.cs` اضافه کن (پیش‌نیاز: T040)
- [x] T043 [US2] در `Api/OpenApi/OrderContractTransformer.cs` قالب `customerId` (الزامی)، `page` و `pageSize` را اضافه کن؛ حدها از ثابت‌های Validator می‌آیند

**Checkpoint گروه 5**: کل Solution سبز؛ `has-pending-model-changes` بدون تغییر. Mutation check: حذف ترتیب ثانویه `Id` → SC-005 قرمز. پیشنهاد دو Commit، به این ترتیب: اول `feat(ordering): index for the customer order list` و بعد `feat(ordering-api): GET /api/orders, paged list of a customer's orders`. هر دو Commit باید جدا هم سبز باشند: Commit اول فقط T044a، T044 و T045 است و بقیه گروه (T031، T033 تا T043) در Commit دوم می‌آید

---

## Phase 5 (گروه 6): User Story 3 - لغو سفارش (Priority: P1)

**Goal**: `POST /api/orders/{id}/cancel` با دلیل اختیاری، دقیقاً یک رویداد برای هر لغو، و تکرار بی‌اثر.

**Independent Test**: سفارش Pending لغو می‌شود؛ وضعیت Cancelled و دقیقاً یک `OrderCancelledDomainEvent` با همان دلیل در Outbox است.

سفارش Confirmed در تست‌ها از Domain ساخته می‌شود، پس این Story به US4 وابسته نیست.

### تست‌ها (اول، قرمز)

- [x] T046 [P] [US3] در `T.Domain/Orders/OrderTests.cs`: ردیف `(Cancelled, Cancel)` در `MaterializedOrderStateTests.Transitions` → `Cancelled`؛ و تست تازه: لغو دوم رویداد دوم نمی‌سازد و دلیل رویداد همان دلیل اول است (ADR-0011 Amendment 3)
- [x] T047 [P] [US3] در `T.Int/OrderConcurrencyTests.cs`، ردیف `Cancelled` در `Order_loaded_by_any_path_behaves_according_to_its_persisted_status` را به موفقیت بی‌اثر تغییر بده
- [x] T048 [P] [US3] `T.App/CancelOrderCommandValidatorTests.cs`: مرزهای `data-model.md` `CancelOrderCommand.OrderId` و `CancelOrderCommand.Reason`؛ 500 نویسه با فاصله اضافه در دو طرف قبول، 501 رد، متن فقط فاصله و بلندتر از 500 قبول؛ پیام فارسی
- [x] T049 [P] [US3] در `T.Api/CompositionRootTests.cs`: زنجیره Handler لغو دقیقاً `ValidationCommandHandlerDecorator` → `CancelOrderCommandHandler` است، بدون Decorator Idempotency
- [x] T050 [P] [US3] `T.Api/Http/CancelOrderEndpointTests.cs`، و نتیجه `OrderLifecycleResultDTO` در `ScriptedCommandBus` (`T.Api/Http/ApiTestFactory.cs`):
  - بدنه نیامده، `{}` و `{"reason":null}` → Command با `Reason` برابر `null`؛ JSON خراب → 400
  - بدنه بیش از 16 KB → 413، با `Content-Length` و Chunked، و Command فرستاده نمی‌شود
  - پاسخ 200 شامل `orderId` و `status`، با `ETag` نسخه نتیجه
  - شناسه بدقالب → 400 زیر `id`؛ بدون `Idempotency-Key` قبول می‌شود
- [x] T051 [P] [US3] در `T.Api/Http/OpenApiDocumentTests.cs`: عمل `CancelOrder` با `x-internal`، بدنه اختیاری، هدر پاسخ `ETag`، و پاسخ‌های 200، 400، 404، 409، 413، 422 و 500 (412 و `If-Match` در US5)
- [x] T052 [P] [US3] `T.Int/OrdersApi/CancelOrderTests.cs`، هر حالت ناموفق با Snapshot برابر قبل و بعد (FR-014):
  - Pending با دلیل و Confirmed بدون دلیل → 200، نسخه یکی بیشتر، دقیقاً یک رویداد لغو جدید با دلیل درست (FR-013)
  - دلیل خالی یا فقط فاصله → رویداد بدون دلیل؛ دلیل Trim می‌شود
  - Shipped، Completed و Rejected → 422 `business-rule`؛ ناموجود → 404؛ دلیل 501 نویسه‌ای → 400 زیر `reason`
  - هر پنج وضعیت بدون State → 500 بدون جزئیات (FR-016)
  - لغو تکراری با دلیل دیگر → 200، همان نسخه، همان یک رویداد با دلیل اول (FR-011)
  - بدنه لغو بیش از 16 KB → 413؛ وضعیت، نسخه و تعداد ردیف‌های Outbox قبل و بعد برابرند
  - شکست Commit بعد از ارسال UPDATE و INSERT (`BlockingCommitInterceptor(failAfterRelease: true)`) → 500؛ نه وضعیت عوض شده، نه رویدادی ثبت شده

### پیاده‌سازی

- [x] T053 [P] [US3] در `Domain/States/CancelledOrderState.cs`، `Cancel` را با بدنه بی‌اثر Override کن. `Order` تغییر نمی‌کند (R9)
- [x] T054 [P] [US3] `App/DTOs/Orders/OrderLifecycleResultDTO.cs`، `App/Features/Orders/Commands/CancelOrderCommand.cs` و `App/Features/Orders/Commands/CancelOrderCommandValidator.cs` را بساز؛ قیدها طبق `data-model.md` `CancelOrderCommand.OrderId` و `CancelOrderCommand.Reason`، با ثابت عمومی `MaxReasonLength`. خطای شناسه مثل T025 زیر `Id` است. `ExpectedVersion` در US5 اضافه می‌شود
- [x] T055 [US3] `App/Features/Orders/Commands/CancelOrderCommandHandler.cs` را بساز: بارگذاری، `OrderNotFoundException`، `order.Cancel` با دلیل Trimشده یا `null`، `CommitAsync`، و ساخت نتیجه **بعد از** Commit (data-model.md §3)
- [x] T056 [US3] `Api/Endpoints/Orders/CancelOrderRequest.cs` و `Api/Endpoints/Orders/OrderLifecycleResponse.cs` را بساز و `POST /{id}/cancel` را با بدنه `CancelOrderRequest?`، سقف 16 KB با `RequestSizeLimitAttribute`، `ETag` و متادیتای قرارداد در `Api/Endpoints/Orders/OrdersEndpoints.cs` اضافه کن؛ هدر `ETag` را در `Api/OpenApi/OrderContractTransformer.cs` برای این عمل هم بگذار (پیش‌نیاز: T054، T055)

**Checkpoint گروه 6**: کل Solution سبز؛ US3 مستقل کار می‌کند. پیشنهاد Commit: `feat(ordering-api): cancel an order, repeating a cancel is a no-op`

---

## Phase 6 (گروه 7): User Story 4 - تأیید دستی سفارش در انتظار (Priority: P2)

**Goal**: `POST /api/orders/{id}/confirm` با دقیقاً یک رویداد و تکرار بی‌اثر.

**Independent Test**: سفارش Pending تأیید می‌شود؛ وضعیت Confirmed و دقیقاً یک `OrderConfirmedDomainEvent` در Outbox است.

### تست‌ها (اول، قرمز)

- [x] T057 [P] [US4] در `T.Domain/Orders/OrderTests.cs`: `Confirmed_order_cannot_be_confirmed_again` را با نام و انتظار جدید بازنویسی کن (بدون Exception و بدون رویداد دوم) و ردیف `(Confirmed, Confirm)` در `Transitions` را `Confirmed` بگذار
- [x] T058 [P] [US4] `T.App/ConfirmOrderCommandValidatorTests.cs`: مرز `data-model.md` `ConfirmOrderCommand.OrderId` با پیام فارسی
- [x] T059 [P] [US4] در `T.Api/CompositionRootTests.cs`: زنجیره Handler تأیید دقیقاً `ValidationCommandHandlerDecorator` → `ConfirmOrderCommandHandler` است
- [x] T060 [P] [US4] `T.Api/Http/ConfirmOrderEndpointTests.cs`: 200 بدون بدنه با `ETag` و بدنه قرارداد؛ شناسه بدقالب → 400 زیر `id`
- [x] T061 [P] [US4] در `T.Api/Http/OpenApiDocumentTests.cs`: عمل `ConfirmOrder` با `x-internal`، بدون `requestBody`، هدر پاسخ `ETag`، و پاسخ‌های 200، 400، 404، 409، 422 و 500
- [x] T062 [P] [US4] `T.Int/OrdersApi/ConfirmOrderTests.cs`، هر حالت ناموفق با Snapshot برابر قبل و بعد:
  - Pending → 200، نسخه یکی بیشتر، دقیقاً یک رویداد تأیید جدید
  - Cancelled، Shipped، Completed و Rejected → 422؛ ناموجود → 404؛ هر پنج وضعیت بدون State → 500
  - تأیید تکراری → 200، همان نسخه، بدون رویداد دوم
  - از HTTP: تأیید و سپس لغو بدون دلیل → 200 (Story 3، سناریو 2 از بیرون)

### پیاده‌سازی

- [x] T063 [P] [US4] در `Domain/States/ConfirmedOrderState.cs`، `Confirm` را با بدنه بی‌اثر Override کن
- [x] T064 [US4] `App/Features/Orders/Commands/ConfirmOrderCommand.cs`، `App/Features/Orders/Commands/ConfirmOrderCommandValidator.cs` و `App/Features/Orders/Commands/ConfirmOrderCommandHandler.cs` را هم‌الگو با لغو بساز؛ قید طبق `data-model.md` `ConfirmOrderCommand.OrderId` (پیش‌نیاز: T054)
- [x] T065 [US4] `POST /{id}/confirm` را بدون بدنه، با `OrderLifecycleResponse`، `ETag` و متادیتای قرارداد در `Api/Endpoints/Orders/OrdersEndpoints.cs` اضافه کن و عمل را به `Api/OpenApi/OrderContractTransformer.cs` بیفزا (پیش‌نیاز: T056، T064)

**Checkpoint گروه 7**: کل Solution سبز. پیشنهاد Commit: `feat(ordering-api): confirm an order, repeating a confirm is a no-op`

---

## Phase 7 (گروه 8): User Story 5 - دو تغییر هم‌زمان روی یک سفارش (Priority: P2)

**Goal**: `If-Match` اختیاری روی لغو و تأیید (412)، و اثبات قطعی 409 برای تغییر هم‌زمان. تفاوت این دو: [plan.md](plan.md#پیششرط-412-در-برابر-تعارض-همزمانی-409).

**Independent Test**: لغو و تأیید واقعاً هم‌زمان روی یک سفارش Pending: یکی 200، دیگری 409، و یک رویداد متناظر با برنده.

### تست‌ها (اول، قرمز)

- [x] T066 [P] [US5] در `T.App/CancelOrderCommandValidatorTests.cs` و `T.App/ConfirmOrderCommandValidatorTests.cs`: مرزهای `data-model.md` `CancelOrderCommand.ExpectedVersion` و `ConfirmOrderCommand.ExpectedVersion`؛ `null` قبول است
- [x] T067 [P] [US5] `T.Api/Http/IfMatchTests.cs`، برای هر دو Endpoint:
  - `"3"` → Command با `ExpectedVersion` برابر 3؛ بدون هدر → `null`
  - `W/"3"`، `*`، `"1", "2"`، دو هدر جدا، `3`، `"abc"`، `"0"`، `"01"`، عدد بزرگ‌تر از `long` و مقدار خالی → 400 زیر کلید `If-Match` با پیام فارسی، و Command فرستاده نمی‌شود
  - شناسه و `If-Match` هر دو بدقالب → هر دو خطا در یک پاسخ
- [x] T068 [P] [US5] در `T.Api/Http/OpenApiDocumentTests.cs`: هر دو عمل هدر اختیاری `If-Match` با الگوی قرارداد و پاسخ 412 دارند
- [x] T069 [P] [US5] `T.Int/OrdersApi/PreconditionTests.cs` (FR-017)، با Snapshot قبل و بعد:
  - نسخه درست → 200؛ بدون هدر روی سفارش تغییرکرده → لغو انجام می‌شود
  - سفارش Confirmed (نسخه 2)، لغو با `"1"` → 412، بدون هیچ اثر
  - سفارش Cancelled (نسخه 2)، لغو با `"1"` → 200، `ETag: "2"`، بدون رویداد دوم؛ همین برای تأیید
  - سفارش Cancelled (نسخه 2)، تأیید با `"2"` → 422، و با `"1"` → 412 (بررسی 5 قبل از 6)
  - قالب نادرست روی سفارشی که در وضعیت هدف است → 400
- [x] T070 [P] [US5] `T.Int/OrdersApi/ConcurrentLifecycleTests.cs` (SC-003، FR-015، R12) با `BlockingCommitInterceptor` و `LockWaits`:
  - 10 تکرار مستقل، نیمی با شروع لغو و نیمی با شروع تأیید: اولی 200، دومی 409 `concurrency-conflict`؛ وضعیت نهایی و تنها رویداد جدید با برنده می‌خوانند؛ خواندن بعدی وضعیت جدید را نشان می‌دهد
  - هر دو درخواست با `If-Match: "1"` → دومی **409**، نه 412
  - دو لغو هم‌زمان → یکی 200 و دیگری 409؛ تکرار آن → 200 بی‌اثر
  - سفارش را از `Factory` اصلی بساز، نه Host دارای Interceptor: Interceptor **اولین** Commit را نگه می‌دارد. هر تکرار Host تازه می‌خواهد

تست‌های 409 بدون `If-Match` از اول سبزند، چون Concurrency token از قبل وجود دارد. ارزش آن‌ها را با Mutation check نشان بده (Checkpoint).

### پیاده‌سازی

- [x] T071 [P] [US5] `ExpectedVersion` از نوع `long?` را به `App/Features/Orders/Commands/CancelOrderCommand.cs`، `App/Features/Orders/Commands/ConfirmOrderCommand.cs` و Validatorهای آن‌ها اضافه کن؛ قید طبق `data-model.md` `CancelOrderCommand.ExpectedVersion` و `ConfirmOrderCommand.ExpectedVersion`
- [x] T072 [US5] در `App/Features/Orders/Commands/CancelOrderCommandHandler.cs` و `App/Features/Orders/Commands/ConfirmOrderCommandHandler.cs`، بعد از بارگذاری و قبل از تغییر: اگر سفارش در وضعیت هدف نیست و `ExpectedVersion` با `order.Version` نمی‌خواند، `OrderVersionMismatchException` بده (ADR-0011 Amendment 3 بند 7)
- [x] T073 [P] [US5] خواندن `If-Match` را به `Api/Http/OrderETag.cs` اضافه کن: ثابت نام هدر و تبدیل با الگوی R4، با `\z` و نه `$` در انتهای الگو
- [x] T074 [US5] نام هدر را به `HeaderFields` در `Api/ErrorHandling/ValidationExceptionHandler.cs` اضافه کن و `If-Match` را در هر دو Endpoint در `Api/Endpoints/Orders/OrdersEndpoints.cs` به `ExpectedVersion` تبدیل کن؛ خطای آن با خطای شناسه در یک `ValidationException` جمع می‌شود (پیش‌نیاز: T071، T073)
- [x] T075 [US5] هدر `If-Match` را در `Api/OpenApi/OrderContractTransformer.cs` مستند و پاسخ 412 را به متادیتای دو Endpoint در `Api/Endpoints/Orders/OrdersEndpoints.cs` اضافه کن (پیش‌نیاز: T074)
- [x] T076 [P] [US5] در `T.Int/Infrastructure/LockWaits.cs`، پیام شکست را عمومی کن؛ الان فقط از «idempotency key» می‌گوید

**Checkpoint گروه 8**: کل Solution سبز؛ سه اجرای پشت‌سرهم T070 پایدار. Mutation check: حذف موقت `IsConcurrencyToken()` → T070 قرمز؛ جابه‌جایی بررسی وضعیت هدف و نسخه در Handler → T069 قرمز. فایل‌ها بعد از هر Mutation کامل برگردند و Build دوباره انجام شود. پیشنهاد Commit: `feat(ordering-api): optional If-Match on cancel and confirm, concurrency tests`

---

## Phase 8 (گروه 9): Polish & Cross-Cutting

- [x] T077 [P] `T.Int/OrdersApi/ErrorContractTests.cs` (SC-004): برای 400، 404، 409، 412، 413، 422 و 500 از HTTP، همان بررسی `T.Int/PlaceOrderApi/ErrorContractTests.cs` (`type`، `title`، `status`، `traceId`، بدون نشت جزئیات داخلی)؛ بررسی مشترک را در `T.Int/Infrastructure/ProblemAssert.cs` بگذار تا کپی نشود
- [x] T078 [P] مسیر نه‌مرحله‌ای [quickstart.md](quickstart.md) §3 را به `Api/Ordering.WebApi.http` اضافه کن، با ارجاع به پاسخ درخواست ثبت تا شناسه دستی کپی نشود (SC-006)
- [x] T079 [P] قواعد را در `.claude/rules/` و `.claude/skills/` به‌روز کن:
  - `.claude/rules/api.md`: ردیف‌های 404 و 412، `IQueryBus` در کنار `ICommandBus`، `ETag` و `If-Match`، و گرفتن شناسه و عدد به شکل `string?`
  - `.claude/rules/application.md`: `AutofacQueryBus`، `ValidationQueryHandlerDecorator`، و محل Query Handlerها
  - `.claude/rules/ef-core.md`: ردیف‌های خواندنی، پوشه Configuration جدا، و تغییر هم‌زمان ستون در دو مدل
  - `.claude/rules/domain.md`: گذار بی‌اثر به وضعیت فعلی (Amendment 3)
  - `.claude/skills/add-endpoint/SKILL.md`: شرط توقف «Query without a query side» دیگر برقرار نیست
- [x] T080 [P] `CLAUDE.md`: بخش‌های Current state، Open items و Layout را به‌روز کن (پنج Endpoint، Query side موجود، قدم بعدی T6)
- [x] T081 [P] `docs/CHECKPOINT.md`، `docs/ROADMAP.md` (آیتم‌های 1.2، 1.5 و 1.6) و `docs/plans/phase-1.md` (T5) را به‌روز کن. در CHECKPOINT، بند «`Ordering.DataAccess` از هیچ نوع `Ordering.ApplicationService` استفاده نمی‌کند» دیگر درست نیست
- [x] T082 [P] جفت DataAccess → ApplicationService را به `Rule_detects_a_real_dependency_on_an_inner_layer` در `T.Arch/LayerDependencyTests.cs` اضافه و کامنت کهنه آن را اصلاح کن
- [x] T083 [P] اقدامات انجام‌شده را در `docs/adr/0006-cqrs-command-query-handlers.md`، `docs/adr/0011-order-lifecycle-state-pattern.md` (Amendment 3)، `docs/adr/0017-api-error-contract-problem-details.md` (Amendment 2) و `docs/adr/0018-spec-driven-development-with-spec-kit.md` تیک بزن؛ متن تصمیم تغییر نمی‌کند
- [x] T084 اعتبارسنجی نهایی طبق `specs/002-order-queries-lifecycle/quickstart.md`:
  - Build بدون Warning، همه تست‌ها با Docker سبز، و `has-pending-model-changes` بدون تغییر
  - مقایسه `/openapi/v1.json` با [orders.openapi.yaml](contracts/orders.openapi.yaml)؛ اختلاف‌ها رفع یا در قرارداد ثبت شوند
  - بررسی دستی SC-006 **الزامی** است: دقیقاً طبق [quickstart.md §3](quickstart.md#3-بررسی-دستی-sc-006)، روی PostgreSQL موقت همان بخش، نه user-secrets و نه دیتابیس محلی
  - خلاصه فایل‌های تغییرکرده برای مالک، بدون Commit

**Checkpoint گروه 9**: پیشنهاد دو Commit: `test(ordering-api): error contract of the order endpoints` و `docs: order queries, cancel and confirm (T5)`

✅ انجام شد (2026-12-24):
- Build بدون Warning؛ 520 تست با Docker سبز؛ `has-pending-model-changes` بدون تغییر.
- T077: بررسی مشترک در `ProblemAssert`؛ تست Spec 001 هم از آن استفاده می‌کند. برای 409، `RaceAsync` از `ConcurrentLifecycleTests` به `OrdersApi` منتقل شد تا کپی نشود.
- T084، بررسی دستی روی PostgreSQL موقت (`127.0.0.1:55432`، بدون Volume): هر نُه مرحله مطابق انتظار. Outbox در پایان دقیقاً یک رویداد ثبت، یک تأیید و یک لغو داشت. Migration `AddOrdersCustomerListIndex` هنگام Startup اجرا شد.
- مقایسه OpenAPI: اختلافی در مسیرها، پارامترها، پاسخ‌ها و هدرها نیست. اختلاف‌های Schema در سرآیند [orders.openapi.yaml](contracts/orders.openapi.yaml) ثبت شد.

Commit اول: تست‌ها، یعنی T077 و T082:
- `T.Int/Infrastructure/ProblemAssert.cs` (جدید)
- `T.Int/OrdersApi/ErrorContractTests.cs` (جدید)
- `T.Int/OrdersApi/OrdersApi.cs`
- `T.Int/OrdersApi/ConcurrentLifecycleTests.cs`
- `T.Int/PlaceOrderApi/ErrorContractTests.cs`
- `T.Arch/LayerDependencyTests.cs`

Commit دوم: مستندات و نمونه HTTP، یعنی T078 تا T081، T083 و T084:
- `Api/Ordering.WebApi.http`
- `.claude/rules/api.md`، `application.md`، `ef-core.md` و `domain.md`؛ `.claude/skills/add-endpoint/SKILL.md`
- `CLAUDE.md`، `docs/CHECKPOINT.md`، `docs/ROADMAP.md` و `docs/plans/phase-1.md`
- `docs/adr/0006-*.md`، `0011-*.md`، `0017-*.md` و `0018-*.md`
- `specs/002-order-queries-lifecycle/contracts/orders.openapi.yaml` و همین `tasks.md`

---

## Dependencies & Execution Order

```text
Setup ─► گروه 1 ─┐
      ─► گروه 2 ─┼─► US1 (گروه 4) ─► US2 (گروه 5) ─┐
      ─► گروه 3 ─┘        │                         ├─► Polish (گروه 9)
                          └─► US3 (گروه 6) ─► US4 (گروه 7) ─► US5 (گروه 8) ─┘
```

- **گروه‌های 1 تا 3** از هم مستقل‌اند.
- **US1** به هر سه وابسته است.
- **US2** به US1 وابسته است: Scan کردن Query Handlerها (T027)، `RequestFormat` (T028) و Transformer (T030).
- **داخل گروه 5**: T044a، سپس T044، سپس T045، و بعد بقیه گروه از T031. این سه Task فقط به گروه‌های قبلی وابسته‌اند.
- **اگر T045 شکست بخورد** (معیار موفقیت در خود T045): `git stash push -u -m "group5-index-attempt"`؛ چیزی حذف نمی‌شود؛ تنها تست گروه 5، یعنی T044a، هم در Stash است، پس Solution سبز است؛ گروه 5 متوقف می‌شود و تصمیم با مالک است؛ گروه‌های 6 تا 8 ادامه پیدا می‌کنند و گروه 9 منتظر می‌ماند.
- **US3** به US1 فقط برای `OrderETag`، `RequestFormat` (T028) و Transformer (T030) وابسته است، نه به رفتار خواندن. به US2 وابسته نیست.
- **US4** به انواع مشترک US3 (T054، T056) وابسته است.
- **US5** به US3 و US4 وابسته است، چون هر دو تغییر را لازم دارد.
- **داخل هر گروه** (در گروه 5، بعد از Index): تست، سپس نوع‌ها، سپس Handler، سپس Endpoint و OpenAPI.

ترتیب Commit پیشنهادی همان شماره گروه‌هاست.

## Parallel Opportunities

| گروه | تست‌ها با هم | پیاده‌سازی با هم |
|---|---|---|
| 1 | — | T004، T005 |
| 2 | T007، T008 | T009، T010 |
| 3 | — | T013، T014؛ T016، T017 |
| 4 (US1) | T018 تا T023 | T024، T028 |
| 5 (US2) | T031، T033، T034، T036 تا T038 | — (T044a، T044 و T045 پشت‌سرهم و قبل از همه تست‌های این ردیف) |
| 6 (US3) | T046 تا T052 | T053، T054 |
| 7 (US4) | T057 تا T062 | T063 با T064 |
| 8 (US5) | T066 تا T070 | T071، T073، T076 |
| 9 | T077 تا T083 | — |

xUnit تست‌های Integration را سریالی اجرا می‌کند (یک Collection)؛ موازی بودن فقط برای نوشتن آن‌هاست.

### Parallel Example: US1

```text
Task: "T018 [US1] GetOrderByIdQueryValidatorTests in tests/Services/Ordering/Ordering.ApplicationService.Tests/"
Task: "T019 [US1] QueryHandlerDependencyTests in tests/Services/Ordering/Ordering.ArchitectureTests/"
Task: "T021 [US1] GetOrderEndpointTests in tests/Services/Ordering/Ordering.WebApi.Tests/Http/"
Task: "T023 [US1] GetOrderTests in tests/Services/Ordering/Ordering.IntegrationTests/OrdersApi/"
```

### Parallel Example: US2 تا US5

```text
US2: T031 (T.App)، T034 (T.Api)، T037 و T038 (T.Int)
US3: T046 (T.Domain)، T048 (T.App)، T050 (T.Api)، T052 (T.Int)
US4: T057 (T.Domain)، T058 (T.App)، T060 (T.Api)، T062 (T.Int)
US5: T066 (T.App)، T067 (T.Api)، T069 و T070 (T.Int)
```

## Implementation Strategy

- **MVP**: Setup، گروه‌های 1 تا 3 و US1. سفارشی که Spec 001 می‌سازد از `Location` خودش خواندنی می‌شود.
- **تحویل تدریجی**: بعد از MVP، ‏US2، US3، US4 و US5 هر کدام یک گروه با Build و تست سبز.
- **اجرا**: `/speckit-implement` گروه‌به‌گروه، نه یکجا. مالک بعد از هر گروه Review می‌کند.
- **قبل از شروع**: `/speckit-analyze` (ADR-0018، بند 3).

## پوشش نیازمندی‌ها

| نیازمندی | Taskهای تست |
|---|---|
| FR-001، FR-002، FR-008 | T021، T023 |
| FR-003، FR-004، FR-005، SC-005 | T031، T034، T037؛ Index فهرست: T044a |
| FR-006، FR-007، SC-001 | T019، T038 |
| FR-009 | T046، T052 |
| FR-012 (با سقف بدنه، 413) | T048، T050، T052، T077 |
| FR-010 | T057، T062 |
| FR-011 | T046، T047، T052، T057، T062، T069 |
| FR-013، FR-014، FR-016، SC-002 | T052، T062، T069، T070 |
| FR-015، SC-003 | T070 |
| FR-017 (با `ETag` در پاسخ لغو و تأیید) | T021، T050، T051، T060، T061، T067، T069 |
| FR-018 | T003، T021، T034، T067 |
| FR-019، SC-004 | T007، T077 |
| FR-020 | T022، T036، T051، T061، T068 |
| SC-006 | T078، T084 |

## Notes

- بدون Commit، Push یا Merge، مگر با درخواست صریح مالک؛ بدون Attribution ابزار.
- پیام‌های اعتبارسنجی فارسی؛ پیام Exceptionها انگلیسی.
- گروه 5 (جدا کردن ریسک Migration) و گروه 9 (جدا بودن تست از مستندات) عمداً دو Commit دارند، چون هدف بند 4 در ADR-0018 قابل Review بودن هر Commit است.
- نبودن `sku` در پاسخ جزئیات سؤال باز plan.md است و مانع نیست. اگر مالک آن را خواست، Spec، قرارداد، `OrderItemReadRow` و T024 با هم عوض می‌شوند.
