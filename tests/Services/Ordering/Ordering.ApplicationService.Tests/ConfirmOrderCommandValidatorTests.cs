using Ordering.ApplicationService.Features.Orders.Commands;

namespace Ordering.ApplicationService.Tests;

public class ConfirmOrderCommandValidatorTests
{
    private const string MissingId = "شناسه سفارش الزامی است.";
    private const string ExpectedVersionTooSmall = "نسخه اعلام‌شده در If-Match باید حداقل 1 باشد.";

    private readonly ConfirmOrderCommandValidator _validator = new();

    [Fact]
    public void Valid_id_passes() =>
        Assert.True(_validator.Validate(new ConfirmOrderCommand(Guid.NewGuid())).IsValid);

    [Fact]
    public void Empty_id_is_reported_on_the_route_parameter_in_Persian()
    {
        var result = _validator.Validate(new ConfirmOrderCommand(Guid.Empty));

        var error = Assert.Single(result.Errors);
        Assert.Equal("Id", error.PropertyName);   // the caller knows it as "id", not "orderId"
        Assert.Equal(MissingId, error.ErrorMessage);
    }

    // ---- ExpectedVersion (US5, data-model.md §3): optional, at least 1 when sent ------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData(1L)]
    [InlineData(2L)]
    [InlineData(long.MaxValue)]
    public void Expected_version_absent_or_at_least_1_passes(long? expectedVersion) =>
        Assert.True(_validator.Validate(new ConfirmOrderCommand(Guid.NewGuid(), expectedVersion)).IsValid);

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(long.MinValue)]
    public void Expected_version_below_1_is_reported_on_the_If_Match_header_in_Persian(long expectedVersion)
    {
        var result = _validator.Validate(new ConfirmOrderCommand(Guid.NewGuid(), expectedVersion));

        var error = Assert.Single(result.Errors);
        Assert.Equal("If-Match", error.PropertyName);   // the caller sent a header, not a property
        Assert.Equal(ExpectedVersionTooSmall, error.ErrorMessage);
    }

    [Fact]
    public void All_errors_come_in_one_result()
    {
        var result = _validator.Validate(new ConfirmOrderCommand(Guid.Empty, 0));

        Assert.Equal([("Id", MissingId), ("If-Match", ExpectedVersionTooSmall)], result.Errors.Select(e => (e.PropertyName, e.ErrorMessage)));
    }
}
