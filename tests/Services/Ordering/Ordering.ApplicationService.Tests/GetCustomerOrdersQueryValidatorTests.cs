using Ordering.ApplicationService.Features.Orders.Queries;

namespace Ordering.ApplicationService.Tests;

/// <summary>Limits of the customer order list (data-model.md §1, FR-005).</summary>
public class GetCustomerOrdersQueryValidatorTests
{
    private const string MissingCustomer = "شناسه مشتری الزامی است.";
    private const string PageTooSmall = "شماره صفحه باید حداقل 1 باشد.";
    private const string PageSizeOutOfRange = "اندازه صفحه باید بین 1 و 100 باشد.";

    private readonly GetCustomerOrdersQueryValidator _validator = new();

    [Fact]
    public void Limits_are_the_ones_of_the_contract()
    {
        Assert.Equal(1, GetCustomerOrdersQueryValidator.FirstPage);
        Assert.Equal(20, GetCustomerOrdersQueryValidator.DefaultPageSize);
        Assert.Equal(100, GetCustomerOrdersQueryValidator.MaxPageSize);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 20)]
    [InlineData(1, 100)]
    [InlineData(int.MaxValue, 100)]   // far past the last page: an empty page, not an error
    public void Values_within_the_limits_pass(int page, int pageSize) =>
        Assert.True(_validator.Validate(new GetCustomerOrdersQuery(Guid.NewGuid(), page, pageSize)).IsValid);

    [Fact]
    public void Empty_customer_id_is_reported_in_Persian()
    {
        var result = _validator.Validate(new GetCustomerOrdersQuery(Guid.Empty, 1, 20));

        var error = Assert.Single(result.Errors);
        Assert.Equal(nameof(GetCustomerOrdersQuery.CustomerId), error.PropertyName);
        Assert.Equal(MissingCustomer, error.ErrorMessage);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Page_below_1_is_reported_in_Persian(int page)
    {
        var result = _validator.Validate(new GetCustomerOrdersQuery(Guid.NewGuid(), page, 20));

        var error = Assert.Single(result.Errors);
        Assert.Equal(nameof(GetCustomerOrdersQuery.Page), error.PropertyName);
        Assert.Equal(PageTooSmall, error.ErrorMessage);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    [InlineData(int.MaxValue)]
    public void Page_size_outside_1_to_100_is_reported_in_Persian(int pageSize)
    {
        var result = _validator.Validate(new GetCustomerOrdersQuery(Guid.NewGuid(), 1, pageSize));

        var error = Assert.Single(result.Errors);
        Assert.Equal(nameof(GetCustomerOrdersQuery.PageSize), error.PropertyName);
        Assert.Equal(PageSizeOutOfRange, error.ErrorMessage);
    }

    [Fact]
    public void All_errors_come_in_one_result()
    {
        var result = _validator.Validate(new GetCustomerOrdersQuery(Guid.Empty, 0, 101));

        Assert.Equal(
            [
                (nameof(GetCustomerOrdersQuery.CustomerId), MissingCustomer),
                (nameof(GetCustomerOrdersQuery.Page), PageTooSmall),
                (nameof(GetCustomerOrdersQuery.PageSize), PageSizeOutOfRange)
            ],
            result.Errors.Select(e => (e.PropertyName, e.ErrorMessage)));
    }
}
