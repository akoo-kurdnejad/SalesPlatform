using FluentValidation;

namespace Ordering.ApplicationService.Features.Orders.Commands;

/// <summary>
/// Limits of a cancel (data-model.md §3, R11). The reason is measured after trimming, because that is what is stored: a long
/// run of spaces is the same as no reason, not an error.
/// </summary>
public sealed class CancelOrderCommandValidator : AbstractValidator<CancelOrderCommand>
{
    public const int MaxReasonLength = 500;

    /// <summary>The caller sends the expected version as the If-Match header, so its errors name the header.</summary>
    public const string ExpectedVersionField = "If-Match";

    internal const string ExpectedVersionTooSmall = "نسخه اعلام‌شده در If-Match باید حداقل 1 باشد.";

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

        RuleFor(x => x.ExpectedVersion)
            .GreaterThanOrEqualTo(1)
            .When(x => x.ExpectedVersion is not null)
            .WithMessage(ExpectedVersionTooSmall)
            .OverridePropertyName(ExpectedVersionField);
    }
}
