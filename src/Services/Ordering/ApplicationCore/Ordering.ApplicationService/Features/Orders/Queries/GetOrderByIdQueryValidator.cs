using FluentValidation;

namespace Ordering.ApplicationService.Features.Orders.Queries;

public sealed class GetOrderByIdQueryValidator : AbstractValidator<GetOrderByIdQuery>
{
    // The caller sends the id as the route parameter "id", so errors name that instead of the query's property.
    private const string IdField = "Id";

    public GetOrderByIdQueryValidator()
    {
        RuleFor(x => x.OrderId)
            .NotEmpty()
            .WithMessage("شناسه سفارش الزامی است.")
            .OverridePropertyName(IdField);
    }
}
