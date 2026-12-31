using System.Reflection;
using Npgsql;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Formatting.Compact;
using Serilog.Sinks.OpenTelemetry;

namespace Ordering.WebApi.Observability;

/// <summary>
/// ADR-0014: traces and metrics with OpenTelemetry, logs with Serilog, all three to one OTLP endpoint.
/// Without <see cref="ObservabilitySettings.OtlpEndpointKey"/> nothing is exported, but spans still exist, so problem
/// responses and log records keep their trace id. Stays in the WebApi until a second service needs it (phase 3).
/// </summary>
internal static class ObservabilityExtensions
{
    public const string ServiceName = "ordering-api";

    private const string DevelopmentConsoleTemplate =
        "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj} {TraceId}{NewLine}{Exception}";

    private static readonly PathString HealthPath = "/health";

    public static WebApplicationBuilder AddOrderingObservability(this WebApplicationBuilder builder)
    {
        var settings = ObservabilitySettings.From(builder.Configuration);
        var environment = builder.Environment;
        var version = typeof(ObservabilityExtensions).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

        // Serilog replaces the logger factory: levels come from the "Serilog" section, not from "Logging".
        // ReadFrom.Services also picks up ILogEventSink services (tests capture logs that way).
        // builder.Logging.AddOpenTelemetry stays off on purpose: every record would reach the collector twice.
        builder.Services.AddSerilog((services, logger) =>
        {
            logger.ReadFrom.Configuration(builder.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext();

            if (environment.IsDevelopment())
                logger.WriteTo.Console(outputTemplate: DevelopmentConsoleTemplate);
            else
                logger.WriteTo.Console(new RenderedCompactJsonFormatter());

            if (settings.OtlpEndpoint is { } endpoint)
            {
                logger.WriteTo.OpenTelemetry(options =>
                {
                    options.Endpoint = endpoint.AbsoluteUri.TrimEnd('/');
                    options.Protocol = OtlpProtocol.Grpc;
                    options.ResourceAttributes = new Dictionary<string, object>
                    {
                        ["service.name"] = ServiceName,
                        ["service.version"] = version,
                        ["deployment.environment.name"] = environment.EnvironmentName
                    };
                });
            }
        }, preserveStaticLogger: true);   // one logger per host: test hosts run side by side

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(ServiceName, serviceVersion: version)
                .AddAttributes([new("deployment.environment.name", environment.EnvironmentName)]))
            .WithTracing(tracing =>
            {
                tracing
                    .SetSampler(CreateSampler(settings.TraceSamplingRatio))
                    // No span for /health; its database spans have a local unsampled parent and are dropped too.
                    .AddAspNetCoreInstrumentation(options => options.Filter = context => !IsHealthCheck(context.Request))
                    .AddHttpClientInstrumentation()
                    .AddNpgsql();
                if (settings.OtlpEndpoint is { } endpoint)
                    tracing.AddOtlpExporter(options => Configure(options, endpoint));
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddMeter("System.Runtime", "Npgsql");   // built into .NET 9+ and Npgsql 8+; no extra package
                if (settings.OtlpEndpoint is { } endpoint)
                    metrics.AddOtlpExporter(options => Configure(options, endpoint));
            });

        return builder;
    }

    /// <summary>
    /// One log entry per request with method, path, status and duration; no query string, no body. Not for /health.
    /// First in the pipeline, so it logs the status the exception handler wrote: 5xx at Error, everything else at Information.
    /// </summary>
    public static IApplicationBuilder UseOrderingRequestLogging(this IApplicationBuilder app)
    {
        // Without an explicit logger the middleware writes to the static Log.Logger, which is only the bootstrap logger here.
        var logger = app.ApplicationServices.GetRequiredService<Serilog.ILogger>();
        return app.UseWhen(context => !IsHealthCheck(context.Request),
            branch => branch.UseSerilogRequestLogging(options => options.Logger = logger));
    }

    /// <summary>
    /// ParentBased with the ratio as root, and the ratio also for a <b>remote unsampled</b> parent (ADR-0014 §2): a caller that
    /// sends a trace context with flags 00 but records nothing itself (the HTTP client of Visual Studio, for one) would
    /// otherwise switch tracing off even with ratio 1. The trace id stays the caller's.
    /// Every other case keeps its default; above all a local unsampled parent still drops its children, which is how the
    /// database spans of the filtered /health request disappear.
    /// </summary>
    internal static Sampler CreateSampler(double ratio)
    {
        var byRatio = new TraceIdRatioBasedSampler(ratio);
        return new ParentBasedSampler(byRatio, remoteParentNotSampled: byRatio);
    }

    private static bool IsHealthCheck(HttpRequest request) => request.Path.StartsWithSegments(HealthPath);

    private static void Configure(OtlpExporterOptions options, Uri endpoint)
    {
        options.Endpoint = endpoint;
        options.Protocol = OtlpExportProtocol.Grpc;
    }
}
