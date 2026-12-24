using FluentValidation;
using Ordering.Domain.Models.Orders.Entities;

namespace Ordering.ApplicationService.Features.Orders.Commands;

/// <summary>
/// Limits of a cancel (data-model.md §3, R11). The reason is measured after trimming, because that is what is stored: a long
/// run of spaces is the same as no reason, not an error. The order enforces the same limit itself (ADR-0011 Amendment 4); this
/// validator is there so that an HTTP caller gets a 400 under "reason" instead of a 422.
/// </summary>
public sealed class CancelOrderCommandValidator : AbstractValidator<CancelOrderCommand>
{
    public const int MaxReasonLength = Order.MaxClosureReasonLength;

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
