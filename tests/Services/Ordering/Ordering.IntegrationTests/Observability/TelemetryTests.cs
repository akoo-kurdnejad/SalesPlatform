using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Ordering.IntegrationTests.Infrastructure;
using Serilog.Events;
using static Ordering.IntegrationTests.PlaceOrderApi.PlaceOrderRequests;

namespace Ordering.IntegrationTests.Observability;

/// <summary>
/// ADR-0014 on a real PostgreSQL: the database span belongs to the HTTP request that caused it, and personal data
/// (address, cancel reason, request body, SQL parameter values, connection string) reaches neither a log nor a span.
/// </summary>
public class TelemetryTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private const string OrdersPath = PlaceOrderApi.PlaceOrderRequests.Path;

    [Fact]
    public async Task Database_spans_are_children_of_the_http_span_of_the_request()
    {
        var logs = new CapturingLogSink();
        var spans = new ConcurrentCollection<Activity>();
        await using var host = Factory.WithTelemetry(logs, spans);
        var (traceId, traceparent) = Traces.NewParent();

        using (var response = await host.CreateClient().SendAsync(Post("telemetry-db-span", Valid()).WithParent(traceparent)))
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var server = await Traces.ServerSpanAsync(spans, traceId);
        var database = spans.Where(s => s.Source.Name == "Npgsql" && s.TraceId == server.TraceId).ToList();
        Assert.NotEmpty(database);
        Assert.All(database, span =>
        {
            Assert.Equal(server.SpanId, span.ParentSpanId);
            Assert.Equal(ActivityKind.Client, span.Kind);
        });
    }

    [Fact]
    public async Task Health_check_with_an_unsampled_caller_trace_has_no_spans_not_even_database_spans()
    {
        // ADR-0014 §2 and §6: an unsampled caller trace is decided by the ratio (1 here), but /health is filtered, and its
        // database spans have a local unsampled parent, which still drops them.
        var logs = new CapturingLogSink();
        var spans = new ConcurrentCollection<Activity>();
        await using var host = Factory.WithTelemetry(logs, spans);
        var client = host.CreateClient();
        var (healthTrace, healthParent) = Traces.NewParent(sampled: false);

        using (var health = await client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/health").WithParent(healthParent)))
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        // A request after it with the same kind of parent: once its spans are here, those of the health check would be too.
        var (laterTrace, laterParent) = Traces.NewParent(sampled: false);
        using (var later = await client.SendAsync(Post("telemetry-health-later", Valid()).WithParent(laterParent)))
            Assert.Equal(HttpStatusCode.Created, later.StatusCode);
        var server = await Traces.ServerSpanAsync(spans, laterTrace);
        Assert.Contains(spans, s => s.Source.Name == "Npgsql" && s.TraceId == server.TraceId);

        Assert.DoesNotContain(spans, s => s.TraceId.ToHexString() == healthTrace);
    }

    [Fact]
    public async Task Personal_data_is_neither_logged_nor_tagged()
    {
        var marker = $"{Guid.NewGuid():N}"[..10];
        var street = $"Street-{marker}";
        var city = $"City-{marker}";
        var reason = $"Reason-{marker}";
        var logs = new CapturingLogSink();
        var spans = new ConcurrentCollection<Activity>();
        // Lower than Development, so whatever EF Core, Npgsql or ASP.NET Core could log at all is in the capture.
        await using var host = Factory.WithTelemetry(logs, spans, new Dictionary<string, string?>
        {
            ["Serilog:MinimumLevel:Default"] = "Debug",
            ["Serilog:MinimumLevel:Override:Microsoft.AspNetCore"] = "Debug",
            ["Serilog:MinimumLevel:Override:Microsoft.EntityFrameworkCore"] = "Debug",
            ["Serilog:MinimumLevel:Override:Microsoft.EntityFrameworkCore.Database.Command"] = "Debug"
        });
        var client = host.CreateClient();
        var body = Valid();
        body["shippingAddress"]!["street"] = street;
        body["shippingAddress"]!["city"] = city;

        var traces = new List<string>();
        Guid orderId;
        var (placeTrace, placeParent) = Traces.NewParent();
        using (var placed = await client.SendAsync(Post("telemetry-pii", body).WithParent(placeParent)))
        {
            Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
            orderId = await OrderIdAsync(placed);
        }
        traces.Add(placeTrace);

        var (cancelTrace, cancelParent) = Traces.NewParent();
        using (var cancel = new HttpRequestMessage(HttpMethod.Post, $"{OrdersPath}/{orderId}/cancel")
               {
                   Content = new StringContent(JsonSerializer.Serialize(new { reason }), Encoding.UTF8, "application/json")
               })
        using (var cancelled = await client.SendAsync(cancel.WithParent(cancelParent)))
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        traces.Add(cancelTrace);

        var (readTrace, readParent) = Traces.NewParent();
        using (var read = await client.SendAsync(new HttpRequestMessage(HttpMethod.Get, $"{OrdersPath}/{orderId}").WithParent(readParent)))
            Assert.Contains(reason, await read.Content.ReadAsStringAsync());   // the response has it; telemetry must not
        traces.Add(readTrace);

        foreach (var traceId in traces)
            await Traces.ServerSpanAsync(spans, traceId);
        Assert.Contains(spans, s => s.Source.Name == "Npgsql");
        Assert.Contains(logs.Events, e => e.Level == LogEventLevel.Debug);   // the lower levels were really on

        var written = logs.Events.SelectMany(LogTexts).Concat(spans.SelectMany(SpanTexts)).ToList();
        foreach (var secret in new[] { street, city, reason, PostgresFixture.Password, Fixture.ConnectionString, "Password=" })
            Assert.DoesNotContain(written, text => text.Contains(secret, StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> LogTexts(LogEvent e)
    {
        yield return e.MessageTemplate.Text;
        yield return e.RenderMessage();
        foreach (var property in e.Properties)
            yield return $"{property.Key}={property.Value}";
        if (e.Exception is not null)
            yield return e.Exception.ToString();
    }

    private static IEnumerable<string> SpanTexts(Activity span)
    {
        yield return span.DisplayName;
        yield return span.StatusDescription ?? "";
        foreach (var tag in span.TagObjects)
            yield return $"{tag.Key}={tag.Value}";
        foreach (var item in span.Baggage)
            yield return $"{item.Key}={item.Value}";
        foreach (var spanEvent in span.Events)
        {
            yield return spanEvent.Name;
            foreach (var tag in spanEvent.Tags)
                yield return $"{tag.Key}={tag.Value}";
        }
    }
}
