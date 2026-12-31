using System.Globalization;

namespace Ordering.WebApi.Observability;

/// <summary>
/// What ADR-0014 reads from configuration. Invalid values stop the startup instead of silently turning telemetry off.
/// </summary>
internal sealed record ObservabilitySettings(Uri? OtlpEndpoint, double TraceSamplingRatio)
{
    /// <summary>The standard OpenTelemetry name; from appsettings or the environment. Without it nothing is exported.</summary>
    public const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>Share of new traces (without a sampled parent) that are recorded, 0 to 1. Missing: 1.</summary>
    public const string SamplingRatioKey = "Observability:TraceSamplingRatio";

    public static ObservabilitySettings From(IConfiguration configuration)
    {
        var endpoint = configuration[OtlpEndpointKey];
        Uri? otlpEndpoint = null;
        if (!string.IsNullOrWhiteSpace(endpoint)
            && (!Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out otlpEndpoint)
                || otlpEndpoint.Scheme is not ("http" or "https")))
        {
            throw new InvalidOperationException($"{OtlpEndpointKey} must be an absolute http or https URI.");
        }

        var ratioText = configuration[SamplingRatioKey];
        var ratio = 1.0;
        if (!string.IsNullOrWhiteSpace(ratioText)
            // "NaN" parses, and NaN fails every comparison, so "is < 0 or > 1" alone would let it through.
            && (!double.TryParse(ratioText, NumberStyles.Float, CultureInfo.InvariantCulture, out ratio)
                || double.IsNaN(ratio) || ratio is < 0 or > 1))
        {
            throw new InvalidOperationException($"{SamplingRatioKey} must be a number from 0 to 1.");
        }

        return new ObservabilitySettings(otlpEndpoint, ratio);
    }
}
