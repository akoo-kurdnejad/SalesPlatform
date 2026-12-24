using System.Globalization;

namespace Ordering.WebApi.Http;

/// <summary>
/// The version of an order as a strong entity tag: <c>"3"</c>, quotes included. Every change of the aggregate increases the
/// version, so equal tags mean equal content.
/// </summary>
internal static class OrderETag
{
    /// <summary>Format of the tag, for the OpenAPI document.</summary>
    public const string Pattern = "^\"[1-9][0-9]{0,18}\"$";

    public static string Format(long version) => string.Create(CultureInfo.InvariantCulture, $"\"{version}\"");
}
