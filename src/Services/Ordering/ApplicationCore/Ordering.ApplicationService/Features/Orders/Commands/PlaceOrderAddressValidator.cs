using FluentValidation;
using Ordering.ApplicationService.DTOs.Orders;

namespace Ordering.ApplicationService.Features.Orders.Commands
{
    /// <summary>
    /// Shared rules for shipping and billing addresses. Max lengths mirror the DB columns in OrderConfiguration.
    /// </summary>
    public sealed class PlaceOrderAddressValidator : AbstractValidator<PlaceOrderAddressDTO>
    {
        public PlaceOrderAddressValidator()
        {
            RuleFor(x => x.Country)
                .NotEmpty().WithMessage("کشور الزامی است.")
                .MaximumLength(100).WithMessage("نام کشور نباید بیشتر از ۱۰۰ کاراکتر باشد.");

            RuleFor(x => x.Province)
                .MaximumLength(100).WithMessage("نام استان نباید بیشتر از ۱۰۰ کاراکتر باشد.");

            RuleFor(x => x.City)
                .NotEmpty().WithMessage("شهر الزامی است.")
                .MaximumLength(100).WithMessage("نام شهر نباید بیشتر از ۱۰۰ کاراکتر باشد.");

            RuleFor(x => x.Street)
                .NotEmpty().WithMessage("نشانی خیابان الزامی است.")
                .MaximumLength(250).WithMessage("نشانی خیابان نباید بیشتر از ۲۵۰ کاراکتر باشد.");

            RuleFor(x => x.PostalCode)
                .NotEmpty().WithMessage("کد پستی الزامی است.")
                .MaximumLength(20).WithMessage("کد پستی نباید بیشتر از ۲۰ کاراکتر باشد.");
        }
    }
}
