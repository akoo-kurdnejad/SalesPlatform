using FluentValidation;

namespace Ordering.ApplicationService.Features.Orders.Commands;

/// <summary>
/// Limits of a cancel (data-model.md §3, R11). The reason is measured after trimming, because that is what is stored: a long
/// run of spaces is the same as no reason, not an error.
/// </summary>
public sealed class CancelOrderCommandValidator : AbstractValidator<CancelOrderCommand>
{
    public const int MaxReasonLength = 500;

    // The caller sends the id as the route parameter "id", so errors name that instead of the command's property.
    private const string IdField = "Id";

    public CancelOrderCommandValidator()
    {
        RuleFor(x => x.OrderId)
            .NotEmpty()
            .WithMessage("شناسه سفارش الزامی است.")
            .OverridePropertyName(IdField);

        RuleFor(x => x.Reason)
            .Must(reason => reason is null || reason.Trim().Length <= MaxReasonLength)
            .WithMessage($"دلیل لغو حداکثر {MaxReasonLength} نویسه است.");
    }
}
