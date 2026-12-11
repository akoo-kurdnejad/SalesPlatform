using System.Globalization;
using FluentValidation;

namespace Ordering.ApplicationService.Features.Orders.Commands
{
    public sealed class PlaceOrderCommandValidator : AbstractValidator<PlaceOrderCommand>
    {
        // FR-017: size limits of one order.
        public const int MaxItems = 50;
        public const int MaxQuantity = 1000;

        // FR-016: errors name the HTTP header the caller sent, not the command property.
        public const string IdempotencyKeyField = "Idempotency-Key";

        public PlaceOrderCommandValidator()
        {
            // FR-004 / FR-016: 1 to 64 characters from [A-Za-z0-9_-]. \z (not $) so a trailing newline is rejected too.
            RuleFor(x => x.IdempotencyKey)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithMessage("کلید یکتای درخواست (Idempotency-Key) الزامی است.")
                .Matches(@"^[A-Za-z0-9_-]{1,64}\z")
                .WithMessage("کلید یکتای درخواست (Idempotency-Key) باید ۱ تا ۶۴ نویسه از حروف انگلیسی، رقم، خط تیره یا زیرخط باشد.")
                .OverridePropertyName(IdempotencyKeyField);

            RuleFor(x => x.CustomerId)
                .NotEmpty()
                .WithMessage("شناسه مشتری الزامی است.");

            RuleFor(x => x.ShippingAddress)
                .NotNull()
                .WithMessage("آدرس ارسال الزامی است.")
                .SetValidator(new PlaceOrderAddressValidator());

            // Billing address is optional (defaults to shipping), but must be valid when provided.
            When(x => x.BillingAddress is not null, () =>
            {
                RuleFor(x => x.BillingAddress!)
                    .SetValidator(new PlaceOrderAddressValidator());
            });

            RuleFor(x => x.Items)
                .Cascade(CascadeMode.Stop)
                .NotNull()
                .WithMessage("سفارش باید حداقل یک قلم کالا داشته باشد.")
                .Must(items => items.Count > 0)
                .WithMessage("سفارش باید حداقل یک قلم کالا داشته باشد.")
                .Must(items => items.Count <= MaxItems)
                .WithMessage($"سفارش نمی‌تواند بیشتر از {ToPersianDigits(MaxItems)} قلم کالا داشته باشد.");

            // Per-line rules run only for a list within the size limit: an oversized order gets one error on Items
            // instead of one per line, and the validator does no per-line work for an unbounded list.
            When(x => x.Items is not null && x.Items.Count <= MaxItems, () =>
            {
                // FR-018: the same product + variant twice is invalid input; the error points at the repeated line.
                RuleFor(x => x.Items).Custom((items, context) =>
                {
                    var seen = new HashSet<(Guid ProductId, Guid ProductVariantId)>();
                    for (var i = 0; i < items.Count; i++)
                    {
                        var item = items[i];
                        if (item is not null && !seen.Add((item.ProductId, item.ProductVariantId)))
                        {
                            context.AddFailure(
                                $"{nameof(PlaceOrderCommand.Items)}[{i}]",
                                "این محصول با همین تنوع قبلاً در سفارش آمده است؛ تعداد را در یک قلم وارد کنید.");
                        }
                    }
                });

                RuleForEach(x => x.Items)
                    .NotNull()
                    .WithMessage("قلم کالا نمی‌تواند خالی باشد.")
                    .ChildRules(item =>
                    {
                        item.RuleFor(i => i.ProductId)
                            .NotEmpty()
                            .WithMessage("شناسه محصول الزامی است.");

                        item.RuleFor(i => i.ProductVariantId)
                            .NotEmpty()
                            .WithMessage("شناسه تنوع محصول الزامی است.");

                        item.RuleFor(i => i.ProductName)
                            .NotEmpty()
                            .WithMessage("نام محصول الزامی است.")
                            .MaximumLength(200)
                            .WithMessage("نام محصول نباید بیشتر از ۲۰۰ کاراکتر باشد.");

                        item.RuleFor(i => i.Sku)
                            .NotEmpty()
                            .WithMessage("کد SKU الزامی است.")
                            .MaximumLength(100)
                            .WithMessage("کد SKU نباید بیشتر از ۱۰۰ کاراکتر باشد.");

                        item.RuleFor(i => i.UnitPriceAmount)
                            .GreaterThanOrEqualTo(0)
                            .WithMessage("مبلغ واحد نمی‌تواند منفی باشد.");

                        item.RuleFor(i => i.Currency)
                            .NotEmpty()
                            .WithMessage("واحد ارز الزامی است.")
                            .Length(3)
                            .WithMessage("کد ارز باید ۳ کاراکتر باشد.");

                        item.RuleFor(i => i.Quantity)
                            .GreaterThan(0)
                            .WithMessage("تعداد باید بزرگ‌تر از صفر باشد.")
                            .LessThanOrEqualTo(MaxQuantity)
                            .WithMessage($"تعداد هر قلم نمی‌تواند بیشتر از {ToPersianDigits(MaxQuantity)} باشد.");
                    });
            });
        }

        private static string ToPersianDigits(int value) =>
            string.Concat(value.ToString(CultureInfo.InvariantCulture).Select(c => (char)('۰' + (c - '0'))));
    }
}
