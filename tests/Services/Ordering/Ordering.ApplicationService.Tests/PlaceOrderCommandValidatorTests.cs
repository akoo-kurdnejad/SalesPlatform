using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Features.Orders.Commands;

namespace Ordering.ApplicationService.Tests;

public class PlaceOrderCommandValidatorTests
{
    private readonly PlaceOrderCommandValidator _validator = new();

    private static PlaceOrderAddressDTO ValidAddress() =>
        new("Iran", "Tehran", "Tehran", "Valiasr St.", "1234567890");

    private static PlaceOrderItemDTO ValidItem() =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Product", "SKU-1", 100m, "IRR", 1);

    private static PlaceOrderCommand ValidCommand() =>
        new(Guid.NewGuid(), ValidAddress(), null, [ValidItem()]);

    [Fact]
    public void Valid_command_passes()
    {
        var result = _validator.Validate(ValidCommand());

        Assert.True(result.IsValid, string.Join(" | ", result.Errors));
    }

    [Fact]
    public void Null_items_fails_validation_without_throwing()
    {
        var command = ValidCommand() with { Items = null! };

        var result = _validator.Validate(command);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(PlaceOrderCommand.Items));
    }

    [Fact]
    public void Empty_items_fails_validation()
    {
        var result = _validator.Validate(ValidCommand() with { Items = [] });

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Invalid_billing_address_fails_validation()
    {
        var command = ValidCommand() with { BillingAddress = ValidAddress() with { City = "" } };

        var result = _validator.Validate(command);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName.StartsWith("BillingAddress"));
    }

    [Fact]
    public void Missing_billing_address_is_allowed()
    {
        var result = _validator.Validate(ValidCommand() with { BillingAddress = null });

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Street_longer_than_db_column_fails_validation()
    {
        var command = ValidCommand() with { ShippingAddress = ValidAddress() with { Street = new string('x', 251) } };

        var result = _validator.Validate(command);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Null_shipping_address_fails_validation_without_throwing()
    {
        var result = _validator.Validate(ValidCommand() with { ShippingAddress = null! });

        Assert.False(result.IsValid);
    }
}
