using System.Text.Json;

namespace Ordering.IntegrationTests.Infrastructure;

/// <summary>
/// The error contract every endpoint shares (ADR-0017): a problem+json body with <c>type</c>, <c>title</c>, <c>status</c> and
/// <c>traceId</c>, and nothing that shows how the service is built.
/// </summary>
internal static class ProblemAssert
{
    /// <summary>Text that only shows up when internals leak: a stack trace, exception or driver names, namespaces, table names.</summary>
    private static readonly string[] Leaks = ["   at ", "Exception", "Npgsql", "Ordering.", "\"Orders\""];

    /// <summary>Asserts the contract shape and returns the <c>traceId</c>.</summary>
    /// <param name="alsoAbsent">Request-specific values that must not be echoed either, e.g. the order id.</param>
    public static async Task<string> HasContractShapeAsync(
        HttpResponseMessage response, int status, string type, params string[] alsoAbsent)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == status, $"Expected {status}, got {(int)response.StatusCode}: {text}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var problem = JsonDocument.Parse(text);
        var root = problem.RootElement;
        Assert.Equal(type, root.GetProperty("type").GetString());
        Assert.Equal(status, root.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("title").GetString()));
        var traceId = root.GetProperty("traceId").GetString();
        Assert.False(string.IsNullOrWhiteSpace(traceId));

        foreach (var leak in Leaks)
            Assert.DoesNotContain(leak, text, StringComparison.Ordinal);
        foreach (var value in alsoAbsent)
            Assert.DoesNotContain(value, text, StringComparison.OrdinalIgnoreCase);

        return traceId!;
    }
}
