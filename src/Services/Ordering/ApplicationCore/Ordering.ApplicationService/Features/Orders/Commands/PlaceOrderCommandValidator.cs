using FluentValidation;

namespace Ordering.ApplicationService.Features.Orders.Commands
{
    public sealed class PlaceOrderCommandValidator : AbstractValidator<PlaceOrderCommand>
    {
        public PlaceOrderCommandValidator()
        {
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
                .WithMessage("سفارش باید حداقل یک قلم کالا داشته باشد.");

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
                        .WithMessage("تعداد باید بزرگ‌تر از صفر باشد.");
                });
        }
    }
}
