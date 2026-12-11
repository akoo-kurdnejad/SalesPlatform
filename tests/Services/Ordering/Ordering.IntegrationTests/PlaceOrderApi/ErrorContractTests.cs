using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Ordering.IntegrationTests.Infrastructure;
using static Ordering.IntegrationTests.PlaceOrderApi.PlaceOrderRequests;

namespace Ordering.IntegrationTests.PlaceOrderApi;

/// <summary>
/// SC-003 (FR-012, FR-013): every error category reachable over HTTP has the same machine-readable shape, a traceId,
/// and no internal details. 409 and unsupported order status cannot be produced from this endpoint; they are covered
/// in Ordering.WebApi.Tests (T040).
/// </summary>
public class ErrorContractTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private static readonly string[] Leaks = ["   at ", "Exception", "Npgsql", "Ordering.", "\"Orders\""];

    public static TheoryData<string, int, string> Categories => new()
    {
        { "invalid-input", 400, "urn:salesplatform:problem:validation" },
        { "business-rule", 422, "urn:salesplatform:problem:business-rule" },
        { "key-reused", 422, "urn:salesplatform:problem:idempotency-key-reused" },
        { "storage-failure", 500, "urn:salesplatform:problem:internal-error" }
    };

    [Theory]
    [MemberData(nameof(Categories))]
    public async Task Error_has_the_problem_shape_a_traceId_and_no_internal_details(string category, int status, string type)
    {
        var logs = new CapturingLoggerProvider();
        var failing = new FailingSaveChangesInterceptor();
        await using var host = Factory.WithTestHooks(logs, failing);
        var client = host.CreateClient();

        var (key, body) = await ArrangeAsync(category, client, failing);
        using var response = await PostAsync(client, key, body);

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

        if (status == 500)
        {
            // FR-013: support can find the full exception by the traceId the caller got.
            Assert.Contains(logs.Entries, e =>
                e.Level == LogLevel.Error && e.Exception is SimulatedStorageFailureException && e.Message.Contains(traceId!));
        }
    }

    /// <summary>Prepares the state for one category and returns the request that produces it.</summary>
    private static async Task<(string Key, JsonNode Body)> ArrangeAsync(
        string category, HttpClient client, FailingSaveChangesInterceptor failing)
    {
        switch (category)
        {
            case "invalid-input":
                return ("contract-400", WithItems(null, Item(quantity: 0)));

            case "business-rule":
                return ("contract-422", WithItems(null, Item(currency: "IRR"), Item(currency: "USD")));

            case "key-reused":
            {
                // Let the first save through on purpose: consume the interceptor's single failure with a throwaway order.
                using (await PostAsync(client, "contract-consume", Valid())) { }
                Assert.True(failing.HasFailed);

                var body = Valid();
                using (var first = await PostAsync(client, "contract-reused", body))
                    Assert.Equal(HttpStatusCode.Created, first.StatusCode);
                body["items"]![0]!["quantity"] = 5;
                return ("contract-reused", body);
            }

            case "storage-failure":
                return ("contract-500", Valid());

            default:
                throw new ArgumentOutOfRangeException(nameof(category), category, null);
        }
    }
}
