# Data Model: خواندن سفارش‌ها و لغو و تأیید سفارش

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-17

هیچ جدول یا ستون جدیدی نیست. مدل سفارش در [spec 001](../001-place-order-api/data-model.md) است؛ اینجا فقط موارد جدید آمده‌اند.

## 1. Queryها (ApplicationService، `Features/Orders/Queries`)

| Query | فیلدها | نتیجه |
|---|---|---|
| `GetOrderByIdQuery` | `Guid OrderId` | `OrderDetailsDTO`، یا `OrderNotFoundException` |
| `GetCustomerOrdersQuery` | `Guid CustomerId`، `int Page`، `int PageSize` | `OrderSummaryPageDTO` |

قواعد Validator (پیام‌ها فارسی):

| فیلد | قاعده |
|---|---|
| `OrderId`، `CustomerId` | خالی (`Guid.Empty`) نباشد؛ `customerId` نیامده هم همین خطا را می‌گیرد |
| `Page` | حداقل 1؛ پیش‌فرض 1 |
| `PageSize` | 1 تا `MaxPageSize` = 100؛ پیش‌فرض `DefaultPageSize` = 20 |

## 2. DTOهای خواندن (ApplicationService، `DTOs/Orders`)

**`OrderDetailsDTO`**

| فیلد | نوع | منبع |
|---|---|---|
| `OrderId`، `CustomerId` | `Guid` | `Orders` |
| `Status` | `string` | مقدار ذخیره‌شده، بدون تبدیل به Enum (FR-008) |
| `CreatedAt` | `DateTimeOffset` (UTC) | `Orders` |
| `TotalAmount`، `Currency` | `decimal`، `string` | `Orders` |
| `ShippingAddress`، `BillingAddress` | `OrderAddressDTO` | ستون‌های `Shipping_*` و `Billing_*` |
| `Items` | فهرست `OrderDetailsItemDTO` | `OrderItems`، به ترتیب `Id` (ثابت، ولی نه ترتیب ثبت) |
| `Version` | `long` | برای `ETag`؛ در بدنه پاسخ نمی‌آید |

- **`OrderAddressDTO`**: `Country`، `Province` (می‌تواند رشته خالی باشد)، `City`، `Street`، `PostalCode`.
- **`OrderDetailsItemDTO`**: `ProductId`، `ProductVariantId`، `ProductName`، `UnitPrice`، `Currency`، `Quantity`، `LineTotal`.
  - `LineTotal` در SQL حساب می‌شود (`UnitPrice × Quantity`)، همان قاعده `OrderItem.TotalPrice`. تست Integration برابری مجموع آن‌ها با `TotalAmount` را بررسی می‌کند.

**`OrderSummaryPageDTO`**: `Page`، `PageSize`، `TotalCount`، و `Items` از نوع `OrderSummaryDTO`:
`OrderId`، `Status`، `TotalAmount`، `Currency`، `ItemCount` (با `COUNT` در SQL)، `CreatedAt`.

## 3. Commandها (ApplicationService، `Features/Orders/Commands`)

| Command | فیلدها | نتیجه |
|---|---|---|
| `CancelOrderCommand` | `Guid OrderId`، `string? Reason`، `long? ExpectedVersion` | `OrderLifecycleResultDTO` |
| `ConfirmOrderCommand` | `Guid OrderId`، `long? ExpectedVersion` | `OrderLifecycleResultDTO` |

- هیچ‌کدام `IIdempotentCommand` نیستند.
- `OrderLifecycleResultDTO`: `OrderId`، `Status`، `Version`. بعد از Commit خوانده می‌شود، پس نسخه جدید را دارد.
- Validator: `OrderId` خالی نباشد؛ `ExpectedVersion` اگر آمده، حداقل 1؛ `Reason` بعد از Trim حداکثر `MaxReasonLength` = 500.

مراحل هر دو Handler:
1. بارگذاری با `IOrderRepository.GetByIdAsync`؛ نبود → `OrderNotFoundException`.
2. سفارش در وضعیت هدف **نیست**، `ExpectedVersion` آمده و با `order.Version` برابر نیست → `OrderVersionMismatchException`.
   در وضعیت هدف، `ExpectedVersion` نادیده گرفته می‌شود.
3. `order.Cancel(reason)` یا `order.Confirm()`: در وضعیت هدف بی‌اثر؛ انتقال نامجاز → `DomainException`. دلیل خالی `null` می‌شود.
4. `IUnitOfWork.CommitAsync`. در حالت بی‌اثر چیزی برای ذخیره نیست و نسخه ثابت می‌ماند.

## 4. گذار وضعیت‌ها (Domain)

سلول‌های **پررنگ** رفتار جدید ADR-0011 Amendment 3 هستند. بقیه تغییر نمی‌کنند.

| وضعیت فعلی | Cancel | Confirm |
|---|---|---|
| Pending | → Cancelled + رویداد | → Confirmed + رویداد |
| Confirmed | → Cancelled + رویداد | **بی‌اثر، بدون رویداد** |
| Cancelled | **بی‌اثر، بدون رویداد** | `DomainException` (422) |
| Shipped، Completed، Rejected | `DomainException` (422) | `DomainException` (422) |
| پنج وضعیت بدون کلاس State | `UnsupportedOrderStatusException` (500) | `UnsupportedOrderStatusException` (500) |

## 5. Exceptionها (ApplicationService، `Exceptions`)

| Exception | Status | توضیح |
|---|---|---|
| `OrderNotFoundException` | 404 | از `DomainException` مشتق نمی‌شود |
| `OrderVersionMismatchException` | 412 | از `DomainException` مشتق نمی‌شود |

## 6. ردیف‌های خواندنی (DataAccess، `Queries`، همه `internal`)

| نوع | نگاشت | ستون‌ها |
|---|---|---|
| `OrderReadRow` | `ToView("Orders", "Ordering")` | `Id`، `CustomerId`، `Status`، `CreatedAt`، `TotalAmount`، `Currency`، `Version`، ده ستون آدرس |
| `OrderItemReadRow` | `ToView("OrderItems", "Ordering")` | `Id`، `OrderId`، `ProductId`، `ProductVariantId`، `ProductName`، `Quantity`، `UnitPrice_Amount`، `UnitPrice_Currency` |

- Configurationها در پوشه جدا: `Queries/Configuration/`. نوع و طول هر ستون صریح و برابر با مدل نوشتن است ([شرایط](plan.md#شرایط-ردیفهای-خواندنی)).
- رابطه یک‌به‌چند با `OrderId`. فقط نوع‌های ساده؛ هیچ نوعی از Domain.
- فقط با `AsNoTracking` خوانده می‌شوند. View واقعی در دیتابیس ساخته نمی‌شود.

## 7. Index جدید

| نام | جدول | ستون‌ها |
|---|---|---|
| `IX_Orders_CustomerId_CreatedAt_Id` | `Ordering.Orders` | `CustomerId`، `CreatedAt DESC`، `Id DESC` |

Migration جدا، فقط برای این Index، با `CREATE INDEX CONCURRENTLY` و `suppressTransaction: true`. در این مرحله ساخته نشده است: `/add-migration AddOrdersCustomerListIndex`.
