using System.Diagnostics;
using System.Net;
using OpenTelemetry.Trace;
using Ordering.WebApi.Observability;
using Ordering.WebApi.Tests.Http;

namespace Ordering.WebApi.Tests.Observability;

/// <summary>
/// ADR-0014 §2: a caller's unsampled trace context (flags <c>00</c>) does not decide for this service; the service's own
/// ratio does, and the trace id stays the caller's. A local unsampled parent still drops its children: that is how the
/// database spans of <c>/health</c> disappear with its filtered server span.
/// </summary>
public class SamplingTests(ApiTestFactory factory) : IClassFixture<ApiTestFactory>
{
    // ---- the sampler, for every kind of parent --------------------------------------------------------------------
    // The ratio-0 cases are checked here and not through a host: the other test hosts of this process listen to the same
    // activity sources with ratio 1, and an activity is recorded as soon as one listener samples it (see ExportTests).

    [Theory]
    [InlineData(1.0, SamplingDecision.RecordAndSample)]
    [InlineData(0.0, SamplingDecision.Drop)]
    public void Remote_unsampled_parent_is_decided_by_the_ratio(double ratio, SamplingDecision expected) =>
        Assert.Equal(expected, Decide(ratio, Parent(isRemote: true, sampled: false)));

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.0)]
    public void Remote_sampled_parent_is_always_followed(double ratio) =>
        Assert.Equal(SamplingDecision.RecordAndSample, Decide(ratio, Parent(isRemote: true, sampled: true)));

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.0)]
    public void Local_unsampled_parent_always_drops_its_children(double ratio) =>
        Assert.Equal(SamplingDecision.Drop, Decide(ratio, Parent(isRemote: false, sampled: false)));

    [Theory]
    [InlineData(1.0, SamplingDecision.RecordAndSample)]
    [InlineData(0.0, SamplingDecision.Drop)]
    public void Without_a_parent_the_ratio_decides(double ratio, SamplingDecision expected) =>
        Assert.Equal(expected, Decide(ratio, default));

    // ---- through the real pipeline (ratio 1 in ApiTestFactory) ---------------------------------------------------------

    [Fact]
    public async Task Request_with_an_unsampled_caller_trace_is_recorded_under_the_callers_trace_id()
    {
        var (traceId, traceparent) = Traces.NewParent(sampled: false);
        var client = factory.CreateClient();

        using var response = await client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/orders/{ApiTestFactory.PlacedOrderId}").WithParent(traceparent));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var server = await Traces.ServerSpanAsync(factory.Spans, traceId);
        Assert.Equal(traceId, server.TraceId.ToHexString());
        Assert.True(server.Recorded);
    }

    private static SamplingDecision Decide(double ratio, ActivityContext parent)
    {
        var traceId = parent == default ? ActivityTraceId.CreateRandom() : parent.TraceId;
        var parameters = new SamplingParameters(parent, traceId, "GET /api/orders/{id}", ActivityKind.Server);
        return ObservabilityExtensions.CreateSampler(ratio).ShouldSample(parameters).Decision;
    }

    private static ActivityContext Parent(bool isRemote, bool sampled) => new(
        ActivityTraceId.CreateRandom(),
        ActivitySpanId.CreateRandom(),
        sampled ? ActivityTraceFlags.Recorded : ActivityTraceFlags.None,
        traceState: null,
        isRemote: isRemote);
}
