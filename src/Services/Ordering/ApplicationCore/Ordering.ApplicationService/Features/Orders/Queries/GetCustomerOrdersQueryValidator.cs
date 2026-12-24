using FluentValidation;

namespace Ordering.ApplicationService.Features.Orders.Queries;

/// <summary>
/// Limits of the customer order list (FR-005). Every rule runs, so the caller gets all errors at once. A page far past the
/// last is valid: it is an empty page with the right total, not an error.
/// </summary>
public sealed class GetCustomerOrdersQueryValidator : AbstractValidator<GetCustomerOrdersQuery>
{
    public const int FirstPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public GetCustomerOrdersQueryValidator()
    {
        RuleFor(x => x.CustomerId)
            .NotEmpty()
            .WithMessage("شناسه مشتری الزامی است.");

        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(FirstPage)
            .WithMessage($"شماره صفحه باید حداقل {FirstPage} باشد.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, MaxPageSize)
            .WithMessage($"اندازه صفحه باید بین 1 و {MaxPageSize} باشد.");
    }
}
