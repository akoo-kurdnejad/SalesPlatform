using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Trace;
using Ordering.WebApi.Observability;
using Ordering.WebApi.Tests.Http;

namespace Ordering.WebApi.Tests.Observability;

/// <summary>
/// ADR-0014 §2 and §4: export is switched on only by an OTLP endpoint, a missing or unreachable collector never breaks
/// a request, and the sampling ratio comes from configuration.
/// </summary>
public class ExportTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Without_an_endpoint_nothing_is_exported(string? endpoint)
    {
        var settings = ObservabilitySettings.From(Configuration(endpoint: endpoint));

        Assert.Null(settings.OtlpEndpoint);
    }

    [Fact]
    public void Endpoint_and_ratio_are_read_from_configuration()
    {
        var settings = ObservabilitySettings.From(Configuration(endpoint: "http://127.0.0.1:4317", ratio: "0.25"));

        Assert.Equal(new Uri("http://127.0.0.1:4317"), settings.OtlpEndpoint);
        Assert.Equal(0.25, settings.TraceSamplingRatio);
    }

    [Fact]
    public void Without_a_ratio_every_trace_is_sampled() =>
        Assert.Equal(1.0, ObservabilitySettings.From(Configuration()).TraceSamplingRatio);

    [Theory]
    [InlineData("1.5")]
    [InlineData("-0.1")]
    [InlineData("all")]
    [InlineData("NaN")]        // parses as a double, and NaN is neither below 0 nor above 1
    [InlineData("Infinity")]
    [InlineData("not-a-uri", true)]
    public void Invalid_settings_stop_the_startup(string value, bool isEndpoint = false)
    {
        var configuration = isEndpoint ? Configuration(endpoint: value) : Configuration(ratio: value);

        Assert.Throws<InvalidOperationException>(() => ObservabilitySettings.From(configuration));
    }

    [Fact]
    public async Task With_an_endpoint_spans_are_sent_to_it()
    {
        // A bare TCP listener stands in for the collector: an incoming connection proves the exporter is on.
        using var collector = new TcpListener(IPAddress.Loopback, 0);
        collector.Start();
        var endpoint = $"http://127.0.0.1:{((IPEndPoint)collector.LocalEndpoint).Port}";
        await using var factory = new ApiTestFactory().WithWebHostBuilder(b => b.UseSetting(ObservabilitySettings.OtlpEndpointKey, endpoint));
        var client = factory.CreateClient();

        using (var response = await client.GetAsync($"/api/orders/{ApiTestFactory.PlacedOrderId}"))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var accept = collector.AcceptTcpClientAsync();
        _ = Task.Run(() => factory.Services.GetRequiredService<TracerProvider>().ForceFlush(5_000));

        using var connection = await accept.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.True(connection.Connected);
    }

    [Fact]
    public async Task Unreachable_collector_does_not_break_or_slow_down_requests()
    {
        // Nothing listens on the port: every export fails.
        int port;
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }

        var factory = new ApiTestFactory();
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting(ObservabilitySettings.OtlpEndpointKey, $"http://127.0.0.1:{port}"));
        var client = host.CreateClient();
        var stopwatch = Stopwatch.StartNew();

        for (var i = 0; i < 5; i++)
        {
            using (var created = await client.SendAsync(PlaceOrderRequests.Post($"collector-down-{i}")))
                Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using (var failed = await client.SendAsync(PlaceOrderRequests.Post("unexpected")))
                Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        }
        _ = Task.Run(() => host.Services.GetRequiredService<TracerProvider>().ForceFlush(5_000));
        using (var afterFlush = await client.GetAsync($"/api/orders/{ApiTestFactory.PlacedOrderId}"))
            Assert.Equal(HttpStatusCode.OK, afterFlush.StatusCode);

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Requests took {stopwatch.Elapsed} with the collector down.");
    }

    [Fact]
    public async Task Unsampled_request_still_answers_with_a_bare_traceId_and_logs_it()
    {
        // Whether the span is exported cannot be asserted here: the other test hosts in this process listen to the same
        // ActivitySources with ratio 1, and an activity is recorded as soon as one listener samples it.
        // The ratio itself is covered by the settings tests above.
        var factory = new ApiTestFactory();
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting(ObservabilitySettings.SamplingRatioKey, "0"));
        var client = host.CreateClient();

        using var response = await client.SendAsync(PlaceOrderRequests.Post("unexpected"));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var traceId = problem.RootElement.GetProperty("traceId").GetString()!;

        Assert.Matches("^[0-9a-f]{32}$", traceId);
        Assert.Contains(factory.Logs.ForTrace(traceId), e => e.Exception is not null);   // the log keeps the trace id anyway
    }

    private static IConfiguration Configuration(string? endpoint = null, string? ratio = null) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ObservabilitySettings.OtlpEndpointKey] = endpoint,
                [ObservabilitySettings.SamplingRatioKey] = ratio
            })
            .Build();
}
