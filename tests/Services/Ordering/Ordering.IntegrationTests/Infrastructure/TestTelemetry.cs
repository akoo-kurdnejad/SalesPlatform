using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using Serilog.Core;
using Serilog.Events;

namespace Ordering.IntegrationTests.Infrastructure;

/// <summary>
/// Keeps every Serilog event of a test host. Registered as an <see cref="ILogEventSink"/> service, which the host picks up
/// with <c>ReadFrom.Services</c>; an <c>ILoggerProvider</c> would see nothing, because Serilog replaces the logger factory.
/// </summary>
public sealed class CapturingLogSink : ILogEventSink
{
    public ConcurrentQueue<LogEvent> Events { get; } = new();

    public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);

    /// <summary>The events written while the request with this W3C trace id ran.</summary>
    public IEnumerable<LogEvent> ForTrace(string traceId) =>
        Events.Where(e => e.TraceId?.ToHexString() == traceId);
}

/// <summary>A thread-safe collection for the in-memory exporters, which add from the threads that end the spans.</summary>
public sealed class ConcurrentCollection<T> : ICollection<T>
{
    private readonly List<T> _items = [];

    public int Count { get { lock (_items) return _items.Count; } }

    public bool IsReadOnly => false;

    public void Add(T item) { lock (_items) _items.Add(item); }

    public void Clear() { lock (_items) _items.Clear(); }

    public bool Contains(T item) { lock (_items) return _items.Contains(item); }

    public void CopyTo(T[] array, int arrayIndex) { lock (_items) _items.CopyTo(array, arrayIndex); }

    public bool Remove(T item) { lock (_items) return _items.Remove(item); }

    /// <summary>Enumerates a copy, so the exporter can keep adding.</summary>
    public IEnumerator<T> GetEnumerator() { lock (_items) return _items.ToList().GetEnumerator(); }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

internal static class Traces
{
    /// <summary>
    /// A W3C parent the caller sends, so a test knows the trace id of its request in advance. Unsampled (flags <c>00</c>) is
    /// what a client sends that has a trace context but records nothing itself, such as the HTTP client of Visual Studio.
    /// </summary>
    public static (string TraceId, string Header) NewParent(bool sampled = true)
    {
        var traceId = ActivityTraceId.CreateRandom().ToHexString();
        return (traceId, $"00-{traceId}-{ActivitySpanId.CreateRandom().ToHexString()}-{(sampled ? "01" : "00")}");
    }

    public static HttpRequestMessage WithParent(this HttpRequestMessage request, string traceparent)
    {
        request.Headers.Add("traceparent", traceparent);
        return request;
    }

    /// <summary>
    /// The server span of a request. It ends after the response has reached the client, so this waits for it.
    /// </summary>
    public static async Task<Activity> ServerSpanAsync(IEnumerable<Activity> spans, string traceId)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < until)
        {
            var span = spans.FirstOrDefault(a => a.Kind == ActivityKind.Server && a.TraceId.ToHexString() == traceId);
            if (span is not null)
                return span;
            await Task.Delay(20);
        }
        throw new TimeoutException($"No server span with trace id {traceId} was exported.");
    }

    /// <summary>Waits until a log event matches; request logs are written after the response as well.</summary>
    public static async Task<LogEvent> LogAsync(CapturingLogSink logs, Func<LogEvent, bool> match)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < until)
        {
            var found = logs.Events.FirstOrDefault(match);
            if (found is not null)
                return found;
            await Task.Delay(20);
        }
        throw new TimeoutException("The expected log event was not written.");
    }
}
