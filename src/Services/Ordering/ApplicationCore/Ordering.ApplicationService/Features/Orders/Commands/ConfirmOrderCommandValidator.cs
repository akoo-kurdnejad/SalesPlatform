using FluentValidation;

namespace Ordering.ApplicationService.Features.Orders.Commands;

public sealed class ConfirmOrderCommandValidator : AbstractValidator<ConfirmOrderCommand>
{
    // The caller sends the id as the route parameter "id", so errors name that instead of the command's property.
    private const string IdField = "Id";

    public ConfirmOrderCommandValidator()
    {
        RuleFor(x => x.OrderId)
            .NotEmpty()
            .WithMessage("شناسه سفارش الزامی است.")
            .OverridePropertyName(IdField);

        RuleFor(x => x.ExpectedVersion)
            .GreaterThanOrEqualTo(1)
            .When(x => x.ExpectedVersion is not null)
            .WithMessage(CancelOrderCommandValidator.ExpectedVersionTooSmall)
            .OverridePropertyName(CancelOrderCommandValidator.ExpectedVersionField);
    }
}
