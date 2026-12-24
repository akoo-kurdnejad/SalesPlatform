using System.Globalization;
using System.Text.RegularExpressions;
using Ordering.ApplicationService.Features.Orders.Commands;

namespace Ordering.WebApi.Http;

/// <summary>
/// The version of an order as a strong entity tag: <c>"3"</c>, quotes included. Every change of the aggregate increases the
/// version, so equal tags mean equal content.
/// </summary>
internal static partial class OrderETag
{
    /// <summary>Format of the tag, for the OpenAPI document (JSON Schema, so it ends in <c>$</c>).</summary>
    public const string Pattern = "^\"[1-9][0-9]{0,18}\"$";

    /// <summary>
    /// The optional request header of cancel and confirm (FR-017); also the key of its errors, both of a malformed tag (here)
    /// and of a version below 1 (the validators), so it is the validators' field name.
    /// </summary>
    public const string IfMatchHeader = CancelOrderCommandValidator.ExpectedVersionField;

    public static string Format(long version) => string.Create(CultureInfo.InvariantCulture, $"\"{version}\"");

    /// <summary>
    /// Reads one tag in exactly the format <see cref="Format"/> writes (R4): no weak tag, no <c>*</c>, no list, no leading
    /// zero, and the number must fit in a <see cref="long"/>. Stricter than RFC 9110 on purpose (ADR-0017 Amendment 2 item 5).
    /// </summary>
    public static bool TryParse(string? value, out long version)
    {
        version = 0;
        if (value is null)
            return false;

        var match = StrongTag().Match(value);
        return match.Success
            && long.TryParse(match.Groups["version"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out version);
    }

    // "\z", not "$": in .NET "$" also matches before a trailing newline.
    [GeneratedRegex("^\"(?<version>[1-9][0-9]{0,18})\"\\z", RegexOptions.CultureInvariant)]
    private static partial Regex StrongTag();
}
