using Ordering.ApplicationService.Features.Orders.Queries;

namespace Ordering.ApplicationService.Tests;

public class GetOrderByIdQueryValidatorTests
{
    private readonly GetOrderByIdQueryValidator _validator = new();

    [Fact]
    public void Valid_id_passes() =>
        Assert.True(_validator.Validate(new GetOrderByIdQuery(Guid.NewGuid())).IsValid);

    [Fact]
    public void Empty_id_is_reported_on_the_route_parameter_in_Persian()
    {
        var result = _validator.Validate(new GetOrderByIdQuery(Guid.Empty));

        var error = Assert.Single(result.Errors);
        Assert.Equal("Id", error.PropertyName);   // the caller knows it as "id", not "orderId"
        Assert.Equal("شناسه سفارش الزامی است.", error.ErrorMessage);
    }
}
