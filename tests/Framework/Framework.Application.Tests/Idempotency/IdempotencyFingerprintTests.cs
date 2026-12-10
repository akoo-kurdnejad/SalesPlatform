using System.Text.RegularExpressions;
using Framework.Application.Commands;
using Framework.Application.Idempotency;

namespace Framework.Application.Tests.Idempotency;

public partial class IdempotencyFingerprintTests
{
    private sealed record Line(string Sku, decimal Price, int Quantity);

    private sealed record SampleCommand(string IdempotencyKey, Guid Owner, string? Note, IReadOnlyList<Line> Lines)
        : ICommand<Guid>, IIdempotentCommand
    {
        public Guid IdempotencyScope => Owner;
    }

    private static readonly Guid Owner = Guid.Parse("6f1c2b9e-6a1d-4c39-9f1e-2d7a5b8c0e11");

    private static SampleCommand Command(string key = "key-1", string? note = "note", params Line[] lines) =>
        new(key, Owner, note, lines.Length == 0 ? [new Line("A", 1.5m, 1), new Line("B", 10m, 2)] : lines);

    [GeneratedRegex("^v1:[0-9a-f]{64}$")]
    private static partial Regex VersionedLowercaseSha256();

    [Fact]
    public void Fingerprint_is_deterministic_versioned_and_67_characters()
    {
        var first = IdempotencyFingerprint.Compute(Command());
        var second = IdempotencyFingerprint.Compute(Command());

        Assert.Equal(first, second);
        Assert.Equal(67, first.Length);
        Assert.Matches(VersionedLowercaseSha256(), first);
    }

    [Fact]
    public void Idempotency_key_is_not_part_of_the_fingerprint() =>
        Assert.Equal(
            IdempotencyFingerprint.Compute(Command(key: "key-1")),
            IdempotencyFingerprint.Compute(Command(key: "another-key")));

    [Fact]
    public void Trailing_zeros_of_a_decimal_do_not_change_the_fingerprint() =>
        Assert.Equal(
            IdempotencyFingerprint.Compute(Command(lines: [new Line("A", 1.5m, 1)])),
            IdempotencyFingerprint.Compute(Command(lines: [new Line("A", 1.50m, 1)])));

    [Fact]
    public void A_different_amount_changes_the_fingerprint() =>
        Assert.NotEqual(
            IdempotencyFingerprint.Compute(Command(lines: [new Line("A", 1.5m, 1)])),
            IdempotencyFingerprint.Compute(Command(lines: [new Line("A", 1.51m, 1)])));

    [Fact]
    public void Line_order_is_part_of_the_fingerprint() =>
        Assert.NotEqual(
            IdempotencyFingerprint.Compute(Command(lines: [new Line("A", 1m, 1), new Line("B", 2m, 1)])),
            IdempotencyFingerprint.Compute(Command(lines: [new Line("B", 2m, 1), new Line("A", 1m, 1)])));

    [Theory]
    [InlineData("note", "Note")]
    [InlineData("note", "note ")]
    [InlineData("note", "")]
    [InlineData("", null)]
    public void Strings_are_compared_as_sent(string? left, string? right) =>
        Assert.NotEqual(
            IdempotencyFingerprint.Compute(Command(note: left)),
            IdempotencyFingerprint.Compute(Command(note: right)));

    [Fact]
    public void Property_that_provides_the_scope_is_part_of_the_fingerprint() =>
        Assert.NotEqual(
            IdempotencyFingerprint.Compute(Command()),
            IdempotencyFingerprint.Compute(Command() with { Owner = Guid.NewGuid() }));

    // Same properties and values, declared in a different order, at command level and in a nested type.
    private sealed record LineReordered(int Quantity, string Sku, decimal Price);

    private sealed record SampleCommandReordered(IReadOnlyList<LineReordered> Lines, string? Note, Guid Owner, string IdempotencyKey)
        : ICommand<Guid>, IIdempotentCommand
    {
        public Guid IdempotencyScope => Owner;
    }

    [Fact]
    public void Declaration_order_of_properties_does_not_change_the_fingerprint()
    {
        var original = Command(lines: [new Line("A", 1.5m, 1), new Line("B", 10m, 2)]);
        var reordered = new SampleCommandReordered(
            [new LineReordered(1, "A", 1.5m), new LineReordered(2, "B", 10m)], original.Note, Owner, original.IdempotencyKey);

        Assert.Equal(IdempotencyFingerprint.Compute(original), IdempotencyFingerprint.Compute(reordered));
    }

    [Fact]
    public void Null_command_is_rejected() =>
        Assert.Throws<ArgumentNullException>(() => IdempotencyFingerprint.Compute(null!));
}
