using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ordering.WebApi.Tests.Http;
using Serilog.Events;

namespace Ordering.WebApi.Tests.Observability;

/// <summary>
/// ADR-0014 and ADR-0017 Amendment 3 through the real pipeline, without a database or a collector: the in-memory exporters
/// and the log sink of <see cref="ApiTestFactory"/> see exactly what an OTLP exporter would send.
/// Each request sends its own sampled <c>traceparent</c>, so a test finds its spans and logs among those of the other tests.
/// </summary>
public partial class ObservabilityTests(ApiTestFactory factory) : IClassFixture<ApiTestFactory>
{
    private const string RequestLoggingSource = "Serilog.AspNetCore.RequestLoggingMiddleware";

    private readonly HttpClient _client = factory.CreateClient();

    // ---- traceId in problem details (ADR-0017 Amendment 3) ---------------------------------------------------------

    [Theory]
    [InlineData("validation", HttpStatusCode.BadRequest)]
    [InlineData("not-found", HttpStatusCode.NotFound)]
    [InlineData("unexpected", HttpStatusCode.InternalServerError)]
    public async Task Problem_traceId_is_the_bare_trace_id_of_the_request(string key, HttpStatusCode status)
    {
        var (traceId, traceparent) = Traces.NewParent();

        using var response = await _client.SendAsync(PlaceOrderRequests.Post(key).WithParent(traceparent));

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(traceId, await ProblemTraceIdAsync(response));
        var server = await Traces.ServerSpanAsync(factory.Spans, traceId);
        Assert.Equal(traceId, server.TraceId.ToHexString());
    }

    [Fact]
    public async Task Without_a_caller_trace_the_problem_traceId_is_the_trace_id_of_the_server_span()
    {
        using var response = await _client.SendAsync(PlaceOrderRequests.Post("unexpected"));

        var traceId = await ProblemTraceIdAsync(response);
        Assert.Matches(BareTraceId(), traceId);
        await Traces.ServerSpanAsync(factory.Spans, traceId);
    }

    // ---- server errors against client errors ------------------------------------------------------------------------

    [Fact]
    public async Task Server_error_has_one_exception_log_at_Error_with_its_trace_id_and_an_error_span()
    {
        var (traceId, traceparent) = Traces.NewParent();

        using var response = await _client.SendAsync(PlaceOrderRequests.Post("unexpected").WithParent(traceparent));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var withException = factory.Logs.ForTrace(traceId).Where(e => e.Exception is not null).ToList();
        var logged = Assert.Single(withException);
        Assert.Equal(LogEventLevel.Error, logged.Level);
        Assert.IsType<InvalidOperationException>(logged.Exception);

        var server = await Traces.ServerSpanAsync(factory.Spans, traceId);
        Assert.Equal(ActivityStatusCode.Error, server.Status);
    }

    [Theory]
    [InlineData("validation", HttpStatusCode.BadRequest)]
    [InlineData("not-found", HttpStatusCode.NotFound)]
    [InlineData("concurrency", HttpStatusCode.Conflict)]
    [InlineData("version-mismatch", HttpStatusCode.PreconditionFailed)]
    [InlineData("business-rule", HttpStatusCode.UnprocessableEntity)]
    public async Task Client_error_is_not_logged_as_an_error_and_its_span_is_not_an_error(string key, HttpStatusCode status)
    {
        var (traceId, traceparent) = Traces.NewParent();

        using var response = await _client.SendAsync(PlaceOrderRequests.Post(key).WithParent(traceparent));

        Assert.Equal(status, response.StatusCode);
        var server = await Traces.ServerSpanAsync(factory.Spans, traceId);
        await Traces.LogAsync(factory.Logs, e => e.TraceId?.ToHexString() == traceId && IsRequestLog(e));
        Assert.DoesNotContain(factory.Logs.ForTrace(traceId), e => e.Level >= LogEventLevel.Error);
        Assert.NotEqual(ActivityStatusCode.Error, server.Status);
    }

    [Fact]
    public async Task Request_duration_metric_marks_server_errors_with_error_type_and_client_errors_without()
    {
        using (var serverError = await _client.SendAsync(PlaceOrderRequests.Post("unexpected")))
            Assert.Equal(HttpStatusCode.InternalServerError, serverError.StatusCode);
        using (var clientError = await _client.SendAsync(PlaceOrderRequests.Post("validation")))
            Assert.Equal(HttpStatusCode.BadRequest, clientError.StatusCode);

        factory.FlushMetrics();

        var points = factory.Metrics.Last(m => m.Name == "http.server.request.duration").MetricPoints
            .Select(p => Tags(p.Tags))
            .ToList();
        Assert.Contains(points, t => Status(t) == 500 && t.ContainsKey("error.type"));
        Assert.Contains(points, t => Status(t) == 400);
        Assert.DoesNotContain(points, t => Status(t) is >= 400 and < 500 && t.ContainsKey("error.type"));
    }

    // ---- health checks and request logs -----------------------------------------------------------------------------

    [Fact]
    public async Task Health_check_has_neither_spans_nor_a_request_log()
    {
        var (healthTrace, healthParent) = Traces.NewParent();
        using (var health = await _client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/health").WithParent(healthParent)))
        {
        }

        // A request after it, whose span and request log prove that everything of the health check would have arrived by now.
        var (laterTrace, laterParent) = Traces.NewParent();
        using (var later = await _client.SendAsync(
                   new HttpRequestMessage(HttpMethod.Get, $"/api/orders/{ApiTestFactory.PlacedOrderId}").WithParent(laterParent)))
            Assert.Equal(HttpStatusCode.OK, later.StatusCode);
        await Traces.ServerSpanAsync(factory.Spans, laterTrace);
        await Traces.LogAsync(factory.Logs, e => e.TraceId?.ToHexString() == laterTrace && IsRequestLog(e));

        Assert.DoesNotContain(factory.Spans, s => s.TraceId.ToHexString() == healthTrace);
        Assert.DoesNotContain(factory.Logs.Events, e => IsRequestLog(e) && Property(e, "RequestPath") == "/health");
    }

    [Fact]
    public async Task Request_is_logged_once_at_Information_without_its_query_string()
    {
        const string customerId = "6c0f9a1e-3b7d-4e25-8f41-d29a7c35b018";
        var (traceId, traceparent) = Traces.NewParent();

        using var response = await _client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/orders?customerId={customerId}&page=2&pageSize=2").WithParent(traceparent));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await Traces.LogAsync(factory.Logs, e => e.TraceId?.ToHexString() == traceId && IsRequestLog(e));
        var requestLog = Assert.Single(factory.Logs.ForTrace(traceId), IsRequestLog);
        Assert.Equal(LogEventLevel.Information, requestLog.Level);
        Assert.Equal("/api/orders", Property(requestLog, "RequestPath"));
        Assert.DoesNotContain(customerId, requestLog.RenderMessage(), StringComparison.OrdinalIgnoreCase);

        // The span keeps the query names, never the values.
        var server = await Traces.ServerSpanAsync(factory.Spans, traceId);
        Assert.DoesNotContain(server.TagObjects, t => $"{t.Value}".Contains(customerId, StringComparison.OrdinalIgnoreCase));
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------

    private static async Task<string> ProblemTraceIdAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return problem.RootElement.GetProperty("traceId").GetString()!;
    }

    private static bool IsRequestLog(LogEvent e) => Property(e, "SourceContext") == RequestLoggingSource;

    private static string? Property(LogEvent e, string name) =>
        e.Properties.TryGetValue(name, out var value) && value is ScalarValue { Value: var scalar } ? scalar?.ToString() : null;

    private static Dictionary<string, object?> Tags(OpenTelemetry.ReadOnlyTagCollection tags)
    {
        var result = new Dictionary<string, object?>();
        foreach (var tag in tags)
            result[tag.Key] = tag.Value;
        return result;
    }

    private static int? Status(Dictionary<string, object?> tags) =>
        tags.TryGetValue("http.response.status_code", out var status) ? Convert.ToInt32(status) : null;

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex BareTraceId();
}
