using Ordering.ApplicationService.Features.Orders.Commands;

namespace Ordering.ApplicationService.Tests;

/// <summary>Limits of a cancel request (data-model.md §3, R11): the reason is measured after trimming.</summary>
public class CancelOrderCommandValidatorTests
{
    private const string MissingId = "شناسه سفارش الزامی است.";
    private const string ReasonTooLong = "دلیل لغو حداکثر 500 نویسه است.";

    private readonly CancelOrderCommandValidator _validator = new();

    [Fact]
    public void Reason_limit_is_500() => Assert.Equal(500, CancelOrderCommandValidator.MaxReasonLength);

    [Fact]
    public void Reason_limit_is_the_one_the_order_enforces()
    {
        // ADR-0011 Amendment 4: the validator answers 400 before the aggregate would refuse the same reason with 422.
        Assert.Equal(Ordering.Domain.Models.Orders.Entities.Order.MaxClosureReasonLength, CancelOrderCommandValidator.MaxReasonLength);
    }

    public static TheoryData<string?> AcceptedReasons => new()
    {
        null,
        "",
        "Customer changed their mind.",
        new string('a', 500),
        "   " + new string('a', 500) + "  \t",   // 500 after trimming
        new string(' ', 600),                    // only spaces: the same as no reason
        "\t\r\n"
    };

    [Theory]
    [MemberData(nameof(AcceptedReasons))]
    public void Reason_up_to_500_characters_after_trimming_passes(string? reason) =>
        Assert.True(_validator.Validate(new CancelOrderCommand(Guid.NewGuid(), reason)).IsValid);

    [Theory]
    [InlineData(501, 0)]
    [InlineData(501, 3)]
    [InlineData(5000, 0)]
    public void Reason_longer_than_500_after_trimming_is_reported_in_Persian(int length, int padding)
    {
        var reason = new string(' ', padding) + new string('a', length) + new string(' ', padding);

        var result = _validator.Validate(new CancelOrderCommand(Guid.NewGuid(), reason));

        var error = Assert.Single(result.Errors);
        Assert.Equal(nameof(CancelOrderCommand.Reason), error.PropertyName);
        Assert.Equal(ReasonTooLong, error.ErrorMessage);
    }

    [Fact]
    public void Empty_id_is_reported_on_the_route_parameter_in_Persian()
    {
        var result = _validator.Validate(new CancelOrderCommand(Guid.Empty, null));

        var error = Assert.Single(result.Errors);
        Assert.Equal("Id", error.PropertyName);   // the caller knows it as "id", not "orderId"
        Assert.Equal(MissingId, error.ErrorMessage);
    }

    [Fact]
    public void All_errors_come_in_one_result()
    {
        var result = _validator.Validate(new CancelOrderCommand(Guid.Empty, new string('a', 501), ExpectedVersion: 0));

        Assert.Equal(
            [("Id", MissingId), ("Reason", ReasonTooLong), ("If-Match", ExpectedVersionTooSmall)],
            result.Errors.Select(e => (e.PropertyName, e.ErrorMessage)));
    }

    // ---- ExpectedVersion (US5, data-model.md §3): optional, at least 1 when sent ------------------------------------

    private const string ExpectedVersionTooSmall = "نسخه اعلام‌شده در If-Match باید حداقل 1 باشد.";

    [Theory]
    [InlineData(null)]
    [InlineData(1L)]
    [InlineData(2L)]
    [InlineData(long.MaxValue)]
    public void Expected_version_absent_or_at_least_1_passes(long? expectedVersion) =>
        Assert.True(_validator.Validate(new CancelOrderCommand(Guid.NewGuid(), null, expectedVersion)).IsValid);

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(long.MinValue)]
    public void Expected_version_below_1_is_reported_on_the_If_Match_header_in_Persian(long expectedVersion)
    {
        var result = _validator.Validate(new CancelOrderCommand(Guid.NewGuid(), null, expectedVersion));

        var error = Assert.Single(result.Errors);
        Assert.Equal("If-Match", error.PropertyName);   // the caller sent a header, not a property
        Assert.Equal(ExpectedVersionTooSmall, error.ErrorMessage);
    }
}
