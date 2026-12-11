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
        new("order-2026_12-10", Guid.NewGuid(), ValidAddress(), null, [ValidItem()]);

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

    // FR-017: at most 50 lines per order.
    [Fact]
    public void Fifty_items_are_allowed()
    {
        var items = Enumerable.Range(0, 50).Select(_ => ValidItem()).ToList();

        var result = _validator.Validate(ValidCommand() with { Items = items });

        Assert.True(result.IsValid, string.Join(" | ", result.Errors));
    }

    [Fact]
    public void More_than_fifty_items_fails_validation_on_items()
    {
        var items = Enumerable.Range(0, 51).Select(_ => ValidItem()).ToList();

        var result = _validator.Validate(ValidCommand() with { Items = items });

        var error = Assert.Single(result.Errors);
        Assert.Equal(nameof(PlaceOrderCommand.Items), error.PropertyName);
        AssertPersian(error.ErrorMessage);
        Assert.Contains("۵۰", error.ErrorMessage);
    }

    [Fact]
    public void More_than_fifty_items_reports_only_the_size_error_even_when_lines_are_invalid_or_repeated()
    {
        // An oversized order is rejected as a whole: per-line and duplicate rules do not run, so the caller gets
        // one error instead of up to 51 (and the validator does no per-line work for an unbounded list).
        var items = Enumerable.Range(0, 51).Select(_ => ValidItem()).ToList();
        items[0] = items[0] with { Quantity = 0 };
        items[1] = items[1] with { Currency = "" };
        items[3] = items[2];

        var result = _validator.Validate(ValidCommand() with { Items = items });

        var error = Assert.Single(result.Errors);
        Assert.Equal(nameof(PlaceOrderCommand.Items), error.PropertyName);
    }

    // FR-017: quantity 1..1000.
    [Theory]
    [InlineData(1, true)]
    [InlineData(1000, true)]
    [InlineData(0, false)]
    [InlineData(1001, false)]
    public void Quantity_must_be_between_1_and_1000(int quantity, bool valid)
    {
        var result = _validator.Validate(ValidCommand() with { Items = [ValidItem() with { Quantity = quantity }] });

        Assert.Equal(valid, result.IsValid);
        if (!valid)
        {
            var error = Assert.Single(result.Errors);
            Assert.Equal("Items[0].Quantity", error.PropertyName);
            AssertPersian(error.ErrorMessage);
            if (quantity > 0)
                Assert.Contains("۱۰۰۰", error.ErrorMessage);
        }
    }

    // FR-018: the same product + variant twice in one request is invalid input (no silent merge).
    [Fact]
    public void Same_product_and_variant_twice_fails_validation_on_the_repeated_item()
    {
        var first = ValidItem();
        var repeated = ValidItem() with { ProductId = first.ProductId, ProductVariantId = first.ProductVariantId, Quantity = 3 };

        var result = _validator.Validate(ValidCommand() with { Items = [first, ValidItem(), repeated] });

        var error = Assert.Single(result.Errors);
        Assert.Equal("Items[2]", error.PropertyName);
        AssertPersian(error.ErrorMessage);
    }

    [Fact]
    public void Same_product_in_different_variants_is_allowed()
    {
        var first = ValidItem();
        var otherVariant = ValidItem() with { ProductId = first.ProductId };

        var result = _validator.Validate(ValidCommand() with { Items = [first, otherVariant] });

        Assert.True(result.IsValid, string.Join(" | ", result.Errors));
    }

    // SC-004: one response lists every invalid field.
    [Fact]
    public void All_input_errors_are_reported_together()
    {
        var first = ValidItem();
        var command = ValidCommand() with
        {
            CustomerId = Guid.Empty,
            Items = [first with { Quantity = 1001 }, first],
        };

        var result = _validator.Validate(command);

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(PlaceOrderCommand.CustomerId));
        Assert.Contains(result.Errors, e => e.PropertyName == "Items[0].Quantity");
        Assert.Contains(result.Errors, e => e.PropertyName == "Items[1]");
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("a b")]
    [InlineData("a.b")]
    [InlineData("کلید")]
    [InlineData("a\tb")]
    [InlineData("key\n")]
    public void Malformed_idempotency_key_fails_on_the_header_name(string? key)
    {
        var result = _validator.Validate(ValidCommand() with { IdempotencyKey = key! });

        var error = Assert.Single(result.Errors);
        Assert.Equal(IdempotencyKeyField, error.PropertyName);
        AssertPersian(error.ErrorMessage);
    }

    [Fact]
    public void Idempotency_key_longer_than_64_characters_fails()
    {
        var result = _validator.Validate(ValidCommand() with { IdempotencyKey = new string('k', 65) });

        var error = Assert.Single(result.Errors);
        Assert.Equal(IdempotencyKeyField, error.PropertyName);
        AssertPersian(error.ErrorMessage);
    }

    [Theory]
    [InlineData("k")]
    [InlineData("AZaz09_-")]
    [InlineData("3f2b8c1e-5d4a-4b7e-9c2d-1a2b3c4d5e6f")]
    public void Well_formed_idempotency_key_passes(string key)
    {
        var result = _validator.Validate(ValidCommand() with { IdempotencyKey = key });

        Assert.True(result.IsValid, string.Join(" | ", result.Errors));
    }

    [Fact]
    public void Idempotency_key_of_exactly_64_allowed_characters_passes()
    {
        var key = string.Concat(Enumerable.Repeat("aZ9_-", 13))[..64];

        var result = _validator.Validate(ValidCommand() with { IdempotencyKey = key });

        Assert.True(result.IsValid, string.Join(" | ", result.Errors));
    }

    // FR-016: the error names the HTTP header the caller sent, not the command property.
    private const string IdempotencyKeyField = "Idempotency-Key";

    private static void AssertPersian(string message) =>
        Assert.True(message.Any(c => c is >= '؀' and <= 'ۿ'), $"Expected a Persian message: '{message}'");
}
