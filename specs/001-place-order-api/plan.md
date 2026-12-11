# Implementation Plan: ثبت سفارش از طریق API با محافظت در برابر ثبت تکراری

**Branch**: `feature/phase1-t3-place-order-api` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/001-place-order-api/spec.md` (Clarified 2026-12-04)

**Scope**: phase 1، T3 (Endpoint و نگاشت خطا) و T4 (Idempotency)، [docs/plans/phase-1.md](../../docs/plans/phase-1.md).
**ADRهای این Feature** (همه Accepted، 2026-12-04):
- [ADR-0013](../../docs/adr/0013-idempotent-commands.md): Idempotency
- [ADR-0017](../../docs/adr/0017-api-error-contract-problem-details.md): قرارداد خطای HTTP و Minimal API
- [ADR-0011 Amendment 2](../../docs/adr/0011-order-lifecycle-state-pattern.md): `UnsupportedOrderStatusException`

## Summary

یک Endpoint داخلی `POST /api/orders` ساخته می‌شود که سفارش را از طریق `ICommandBus` ثبت می‌کند، و ثبت تکراری با هدر
اجباری `Idempotency-Key` ناممکن می‌شود.

- **Endpoint**: Minimal API (`MapGroup` و `TypedResults`). فقط Request را به Command تبدیل و Bus را صدا می‌زند.
  - پاسخ `201 Created` با `Location`.
  - در OpenAPI با `x-internal: true` و توضیح فارسی «داخلی» علامت می‌خورد.
- **خطاها**: `IExceptionHandler` + `ProblemDetails`، با یک `type` URN ثابت برای هر دسته و `traceId` در همه پاسخ‌ها:
  - 400 ورودی نامعتبر
  - 422 قاعده کسب‌وکار
  - 422 استفاده نادرست از کلید، با `type` جدا
  - 409 تعارض هم‌زمانی
  - 500 بدون جزئیات
- **Idempotency** (ADR-0013):
  - Decorator عام در Framework.Application روی `IIdempotentCommand`. زنجیره: Validation، سپس Idempotency، سپس Handler.
  - سابقه کلید `(CustomerId, Key, Fingerprint, ResultId, CreatedAt)` در همان `SaveChanges` سفارش و Outbox ذخیره می‌شود.
  - درخواست هم‌زمان با همان کلید روی PK منتظر اولی می‌ماند. `23505` ترجمه می‌شود و سابقه از Scope تازه خوانده می‌شود.
  - Replay همان 201 را برمی‌گرداند، به‌علاوه `Idempotent-Replayed: true`.
- **Domain**:
  - Invariant «یک ردیف برای هر محصول و تنوع» در `Order.Create` (FR-018).
  - `UnsupportedOrderStatusException` جدا که 500 می‌شود.

جزئیات تصمیم‌ها: [research.md](research.md). مدل: [data-model.md](data-model.md). قرارداد: [contracts/](contracts/).

## Technical Context

**Language/Version**: C# 14 / .NET 10

**Primary Dependencies**:
- ASP.NET Core 10 (Minimal API، `IExceptionHandler`، `AddProblemDetails`، `Microsoft.AspNetCore.OpenApi`)
- EF Core 10 + Npgsql
- Autofac (`CqrsModule`، Decorator generic)
- FluentValidation
- **بدون Package جدید**. Fingerprint با `System.Text.Json` و `SHA256` از BCL.

**Storage**: PostgreSQL 17 (schema `Ordering`). یک جدول جدید `IdempotencyRecords` و یک Migration (`AddIdempotencyRecords`).

**Testing**:
- xUnit.
- Ordering.IntegrationTests: Testcontainers `postgres:17-alpine`، Respawn، `WebApplicationFactory` و `HttpClient` واقعی.
  Story 1 تا 6 و SC-001 تا SC-004 اینجا تست می‌شوند.
- Domain.Tests و ApplicationService.Tests، بدون DB.
- WebApi.Tests (CompositionRoot).
- Framework.Application.Tests (Fingerprint و Decorator با Fake).
- ArchitectureTests.

**Target Platform**: Linux container / Windows dev. سرویس ASP.NET Core.

**Project Type**: Web service (Ordering microservice) و کتابخانه Shared Kernel (`src/Framework`).

**Performance Goals**: **Deferred به فاز 6** (SC-005؛ Load test با k6). در این فاز فقط مسیر Replay بدون اجرای Handler تضمین می‌شود.

**Constraints**:
- اتمیک‌بودن سفارش، Outbox و کلید (FR-003، FR-009، SC-002).
- دقیقاً یک سفارش برای هر `(CustomerId, Key)`، حتی در هم‌زمانی (SC-001).
- انتظار درخواست هم‌زمان حداکثر تا Command timeout پیش‌فرض Npgsql (30 ثانیه).
- هیچ جزئیات داخلی در پاسخ 500 (FR-013).

**Scale/Scope**:
- یک Endpoint، یک جدول، حدود 8 نوع جدید در Framework.Application.
- تغییرات کوچک در Domain (یک Invariant و یک Exception) و WebApi (Endpoint، Exception handlerها، OpenAPI transformer).
- در هر سفارش حداکثر 50 قلم (FR-017).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

مرجع: [.specify/memory/constitution.md](../../.specify/memory/constitution.md) v1.0.0.

### بررسی اولیه (قبل از Research)

| # | اصل | وضعیت | شرح |
|---|---|---|---|
| I | Clean Architecture و جهت وابستگی | ✅ Pass | Endpoint در WebApi؛ Decorator و Abstractionها در Framework.Application؛ پیاده‌سازی Store و ترجمه `23505` در DataAccess؛ Domain فقط Invariant و Exception می‌گیرد. Application به EF یا Npgsql ارجاع نمی‌دهد (Architecture test). |
| II | DDD و مرز DTO | ✅ Pass | `PlaceOrderRequest` (WebApi) به `PlaceOrderCommand` و سپس به Value Object در Handler؛ هیچ DTO وارد Domain نمی‌شود. FR-018 به‌عنوان Invariant در Aggregate هم هست. `IdempotencyRecord` موجودیت Persistence است، نه Domain. |
| III | CQRS از مسیر `ICommandBus`؛ Cross-cutting با Decorator | ✅ Pass | Endpoint فقط `DispatchAsync`؛ Idempotency یک Decorator است. نکته: Endpoint برای هدر Replay، `IdempotencyContext.WasReplayed` (Scoped) را می‌خواند. این وابستگی مجاز WebApi به Application است، نه دورزدن Bus. |
| IV | DB جدا و Outbox | ✅ Pass | سابقه در DB خود Ordering و در همان تراکنش Outbox. Replay ردیف Outbox نمی‌سازد. Publish مستقیم وجود ندارد. |
| V | Framework کوچک | ⚠️ Pass با توجیه | namespace جدید `Framework.Application.Idempotency` (حدود 8 نوع). Cross-cutting عام و بدون دانش BC است، مثل `ValidationCommandHandlerDecorator`، و Payment و Basket آن را لازم دارند. وابستگی جدیدی به Framework.Application اضافه نمی‌شود. جدول و `ResultId` (FK به Orders) در سرویس می‌مانند. → [Complexity Tracking](#complexity-tracking) |
| VI | ADR قبل از پیاده‌سازی | ✅ Pass (پس از تصمیم مالک، 2026-12-04) | در بررسی اولیه ❌ مشروط بود: Idempotency (ADR-0013 در وضعیت Proposed) و قرارداد خطا و Minimal API (بدون ADR). اکنون ADR-0013 و ADR-0017 Accepted هستند و نوع Exception با ADR-0011 Amendment 2 ثبت شده (بند «تعارض‌ها» پایین). |
| Q1 | هر رفتار با تست | ✅ Pass | هر FR و SC به تست نگاشت شده ([quickstart.md](quickstart.md)). |
| Q2 | رفتار DB فقط روی Postgres واقعی | ✅ Pass | Unique، انتظار تراکنش، اتمیک‌بودن، FK Cascade و Migration در Ordering.IntegrationTests. بدون InMemory. |
| Q3 | Architecture tests سبز | ✅ Pass | قواعد موجود برقرار؛ نام‌های Framework بدون نام BC. |
| S1 | قیمت از کلاینت فقط در Endpoint «داخلی» | ✅ Pass | در Spec (Assumptions) و OpenAPI (`x-internal: true` و توضیح) ثبت شده. Enforcement واقعی، یعنی عدم دسترسی کلاینت عمومی، تا Gateway و Identity (فاز 5) **وجود ندارد**. ریسک پذیرفته‌شده است، چون سرویس هنوز بیرون Expose نمی‌شود. |
| S2 | Secret در ریپو نیست | ✅ Pass | تغییری در Connection string نیست؛ Testcontainers رمز تصادفی دارد. |
| G | Git و زبان | ✅ Pass | Branch جدا، بدون Commit؛ Spec، Plan و ADR فارسی؛ پیام Validation فارسی و `DomainException` انگلیسی. |

### تعارض‌ها و اقدام لازم (صریح)

تصمیم‌های مالک برای Gate: 2026-12-04. هر بند وضعیت «حل‌شده» دارد، با مرجع.

1. **اصل VI: دو تصمیم معماری بدون ADR پذیرفته‌شده.** ✅ حل‌شده
   - (الف) **Idempotency**: [ADR-0013](../../docs/adr/0013-idempotent-commands.md) → **Accepted**، با یک افزوده در تصمیم:
     اگر `IdempotencyContext` سابقه در انتظار دارد و تعداد Aggregate rootهای `Added` **دقیقاً 1 نیست**، `UnitOfWork` یک
     `InvalidOperationException` صریح می‌دهد و چیزی ذخیره نمی‌کند (بدون انتخاب حدسی). نتیجه HTTP: 500.
     **تست آن در Tasks می‌آید** (Integration روی Postgres: صفر و دو Aggregate `Added` → Exception و صفر ردیف).
   - (ب) **شکل Endpoint (Minimal API) و قرارداد خطا** → ADR جدید
     [ADR-0017](../../docs/adr/0017-api-error-contract-problem-details.md) (**Accepted**):
     ProblemDetails، URNهای `urn:salesplatform:problem:*`، نگاشت Exception به Status، `traceId` در همه پاسخ‌ها، Minimal API.
     به ADR-0006 ارجاع می‌دهد و ADR-0006 ویرایش **نشده** است (Amendment برای ADR-0006 لازم نیست).
2. **ADR-0006، بخش «اقدامات»** («`DomainException` ← 409/422»): ✅ حل‌شده در ADR-0017.
   422 برای `DomainException` و `BusinessRuleValidationException`؛ 409 فقط برای `DbUpdateConcurrencyException`.
   تیک‌زدن اقدامات ADR-0006 بعد از پیاده‌سازی انجام می‌شود (ویرایش وضعیت اقدام، نه محتوای تصمیم).
3. **phase-1.md، T4، در برابر Spec** (409 و پاک‌سازی 24 ساعته): ✅ حل‌شده.
   [phase-1.md](../../docs/plans/phase-1.md) طبق Spec به‌روز شد: انتظار به‌جای 409، نگهداری به اندازه عمر سفارش،
   با ارجاع به ADR-0013 و ADR-0017. T3 هم به ADR-0017 ارجاع می‌دهد.
4. **ADR-0011 و phase-1 T1** (`DomainException` برای Status بدون State): ✅ حل‌شده با
   [ADR-0011 Amendment 2](../../docs/adr/0011-order-lifecycle-state-pattern.md): `UnsupportedOrderStatusException`
   (غیر `DomainException`) در `OrderState.From`، با نتیجه 500. متن اصلی و Amendment 1 دست نخورده‌اند.
5. **Spec FR-012 در برابر Plan** (دسته پنجم 409): تعارض نیست، **اضافه** است. در ADR-0017 ثبت شده، در این Endpoint رخ نمی‌دهد
   و در OpenAPI همین Endpoint نیامده است. برای T5.
6. **CLAUDE.md**: اسکریپت به‌روزرسانی Context عامل در Spec Kit 1.4.7 این پروژه وجود ندارد. فقط بخش «Current state»
   (Feature فعال و ADRهای آن) به‌روز شد. Open items («`Controllers/` is empty»، «No exception→ProblemDetails mapping»،
   «`DbUpdateConcurrencyException` is not mapped») و توصیف `OrderState.From` **بعد از پیاده‌سازی** به‌روز می‌شوند (Task).

**نتیجه Gate: باز** ✅ (2026-12-04). همه تصمیم‌های معماری این Feature ADR پذیرفته‌شده دارند و هیچ تخلف توجیه‌نشده‌ای نمانده است.
مرحله بعد: `/speckit-tasks`، شامل تست `InvalidOperationException` در `UnitOfWork` (بند 1-الف).

### بررسی مجدد (بعد از Phase 1 Design و تصمیم‌های مالک)

| بررسی | نتیجه |
|---|---|
| data-model: `IdempotencyRecord` در DataAccess، نه Domain (I، II) | ✅ |
| data-model: Invariant FR-018 در Aggregate و Validator (II) | ✅ |
| contracts: قیمت از کلاینت، `x-internal` و توضیح (S1) | ✅ |
| contracts: هیچ جزئیات داخلی در 500 (FR-013)؛ URNها همان ADR-0017 | ✅ |
| Framework: انواع جدید بدون نام BC (Ordering، Order، Customer…)؛ `IdempotencyScope` به‌جای `CustomerId` (V) | ✅. نام‌ها در data-model بخش 5 بررسی شد. |
| Framework.Application: بدون Package جدید (V) | ✅ |
| تست: هر سناریو جای مشخص دارد (Q1، Q2)؛ + تست `InvalidOperationException` در `UnitOfWork` | ✅ quickstart.md؛ تست جدید در Tasks |
| VI: ADR-0013 و ADR-0017 Accepted؛ ADR-0011 Amendment 2 | ✅ |

## Project Structure

### Documentation (this feature)

```text
specs/001-place-order-api/
├── spec.md                         # Clarified
├── plan.md                         # این فایل
├── research.md                     # Phase 0: تصمیم‌ها R1 تا R12
├── data-model.md                   # Phase 1
├── quickstart.md                   # Phase 1: سناریوهای اعتبارسنجی
├── contracts/
│   ├── place-order.openapi.yaml    # قرارداد POST /api/orders
│   └── problem-types.md            # URNهای ProblemDetails
├── checklists/requirements.md
└── tasks.md                        # Phase 2 (/speckit-tasks؛ هنوز ساخته نشده)

docs/adr/0013-idempotent-commands.md               # ADR جدید (Accepted)
docs/adr/0017-api-error-contract-problem-details.md # ADR جدید (Accepted)
docs/adr/0011-order-lifecycle-state-pattern.md     # + Amendment 2
docs/adr/README.md                     # فهرست به‌روز شد
```

### Source Code (repository root)

```text
src/Framework/Framework.Application/
├── Idempotency/                                   # جدید
│   ├── IIdempotentCommand.cs
│   ├── IdempotencyFingerprint.cs
│   ├── IdempotencyContext.cs                      # Scoped: Pending + WasReplayed
│   ├── IIdempotencyStore.cs                       # + IdempotencyEntry
│   ├── IdempotentCommandHandlerDecorator.cs
│   ├── IdempotencyKeyConflictException.cs
│   └── IdempotencyKeyReusedException.cs
└── Autofac/CqrsModule.cs                          # ثبت Decorator (قبل از Validation) + IdempotencyContext

src/Services/Ordering/
├── ApplicationCore/Ordering.Domain/Models/Orders/
│   ├── Entities/Order.cs                          # Invariant FR-018 در Create
│   ├── States/OrderState.cs                       # From → UnsupportedOrderStatusException
│   └── Exception/UnsupportedOrderStatusException.cs   # جدید
├── ApplicationCore/Ordering.ApplicationService/Features/Orders/Commands/
│   ├── PlaceOrderCommand.cs                       # + IdempotencyKey، IIdempotentCommand
│   └── PlaceOrderCommandValidator.cs              # کلید، FR-017، FR-018
├── Infrastructure/Ordering.DataAccess/
│   ├── Base/UnitOfWork.cs                         # سابقه در انتظار + ترجمه 23505
│   ├── Idempotency/IdempotencyRecord.cs           # جدید
│   ├── Idempotency/IdempotencyStore.cs            # جدید (FindCommittedAsync با IServiceScopeFactory)
│   ├── Configurations/IdempotencyRecordConfiguration.cs   # جدید (مسیر دقیق مطابق پوشه Configuration موجود)
│   ├── IoC/OrderingPersistenceModule.cs           # ثبت Store
│   └── Migrations/<ts>_AddIdempotencyRecords.cs   # جدید
└── EndPoints/Ordering.WebApi/
    ├── Program.cs                                 # حذف AddControllers/MapControllers؛ ProblemDetails، Handlerها، MapOrdersEndpoints
    ├── Controllers/                               # حذف (خالی)
    ├── Endpoints/Orders/OrdersEndpoints.cs        # جدید: MapGroup("/api/orders")
    ├── Endpoints/Orders/PlaceOrderRequest.cs      # جدید (+ PlaceOrderResponse)
    ├── ErrorHandling/*ExceptionHandler.cs         # جدید: Validation، BadRequest، Idempotency، Domain، Concurrency، Fallback
    ├── ErrorHandling/ProblemTypes.cs              # جدید: URNها
    ├── OpenApi/InternalEndpointTransformer.cs     # جدید: x-internal
    └── Ordering.WebApi.http                       # نمونه POST

tests/Framework/Framework.Application.Tests/Idempotency/   # Fingerprint، Decorator با Fake store
tests/Services/Ordering/
├── Ordering.Domain.Tests/Orders/                  # FR-018 Invariant؛ Unsupported → نوع جدید
├── Ordering.ApplicationService.Tests/             # Validator: کلید، 50 قلم، 1..1000، تکراری
├── Ordering.WebApi.Tests/CompositionRootTests.cs  # زنجیره Decorator؛ ثبت Exception handlerها
└── Ordering.IntegrationTests/
    ├── PlaceOrderApi/*Tests.cs                    # Story 1 تا 6، SC-001 تا SC-004، FR-014 (HTTP واقعی)
    ├── Infrastructure/FailingSaveChangesInterceptor.cs   # SC-002، Story 6.3 (فقط در Factory تست)
    ├── OrderConcurrencyTests.cs                   # Unsupported → نوع جدید؛ Ctor جدید Command
    └── PlaceOrderIntegrationTests.cs              # Ctor جدید Command
```

**Structure Decision**: ساختار موجود Clean Architecture سرویس Ordering و Framework حفظ می‌شود. پروژه جدیدی ساخته
نمی‌شود. پوشه‌های جدید (`Endpoints/`، `ErrorHandling/`، `OpenApi/`، `Idempotency/`) داخل پروژه‌های موجودند. تست‌های HTTP
در همان Ordering.IntegrationTests (یک Container، CLAUDE.md: پروژه یا Collection دوم Postgres ممنوع).

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| رشد Framework.Application با namespace `Idempotency` (اصل V: «Framework کوچک») | Idempotency یک Cross-cutting عام است، هم‌رده Validation decorator. Payment (فاز 4) و Basket Checkout همان را لازم دارند. | پیاده‌سازی در Ordering.ApplicationService: سرویس بعدی نسخه موازی می‌ساخت، که اصل V صریحاً منع می‌کند. |
| اتصال `ResultId` در `UnitOfWork` با یافتن «تنها Aggregate root جدید» | سابقه باید در **همان** `SaveChanges` باشد (اتمیک)، و شناسه سفارش فقط در Change tracker در دسترس است. اگر تعداد دقیقاً 1 نباشد، `InvalidOperationException` صریح (ADR-0013)، با تست. | دو `SaveChanges` در تراکنش صریح، با ExecutionStrategy؛ یا آلوده‌کردن Handlerها با `Complete(id)` (ADR-0013، گزینه‌های C و A). |
| Endpoint علاوه بر Bus، `IdempotencyContext` را می‌خواند (اصل III) | هدر `Idempotent-Replayed` باید بدون تغییر نوع نتیجه Command (`Guid`) معلوم شود. | تغییر نتیجه به `IdempotentResult<Guid>`: قرارداد `ICommand<Guid>` و Handler را برای یک هدر اطلاعاتی عوض می‌کرد. |
