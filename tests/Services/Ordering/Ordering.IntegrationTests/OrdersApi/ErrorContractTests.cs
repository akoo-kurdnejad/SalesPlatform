using System.Text.Json;
using Microsoft.Extensions.Logging;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.Exception;
using Ordering.IntegrationTests.Infrastructure;
using static Ordering.IntegrationTests.OrdersApi.OrdersApi;

namespace Ordering.IntegrationTests.OrdersApi;

/// <summary>
/// SC-004 (FR-019): every error category the read, cancel and confirm endpoints can return over HTTP has the same
/// machine-readable shape, a traceId, and no internal details: no stack trace, no namespace, and neither the order id nor
/// its status. The check itself is shared with the place-order endpoint (<see cref="ProblemAssert"/>).
/// </summary>
public class ErrorContractTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    public static TheoryData<string, int, string> Categories => new()
    {
        { "invalid-input", 400, "urn:salesplatform:problem:validation" },
        { "not-found", 404, "urn:salesplatform:problem:not-found" },
        { "concurrent-change", 409, "urn:salesplatform:problem:concurrency-conflict" },
        { "stale-if-match", 412, "urn:salesplatform:problem:precondition-failed" },
        { "body-too-large", 413, "urn:salesplatform:problem:payload-too-large" },
        { "business-rule", 422, "urn:salesplatform:problem:business-rule" },
        { "status-without-behaviour", 500, "urn:salesplatform:problem:internal-error" }
    };

    [Theory]
    [MemberData(nameof(Categories))]
    public async Task Error_has_the_problem_shape_a_traceId_and_no_internal_details(string category, int status, string type)
    {
        var id = await StoreAsync(Factory, NewOrder());
        var logs = new CapturingLoggerProvider();
        await using var host = Factory.WithTestHooks(logs);

        using var response = await SendAsync(category, host.CreateClient(), id);

        string[] notEchoed = category == "status-without-behaviour"
            ? [id.ToString(), nameof(OrderStatus.StockReserved)]
            : [id.ToString()];
        var traceId = await ProblemAssert.HasContractShapeAsync(response, status, type, notEchoed);

        if (status == 500)
        {
            // Support can find the full exception by the traceId the caller got.
            Assert.Contains(logs.Entries, e =>
                e.Level == LogLevel.Error && e.Exception is UnsupportedOrderStatusException && e.Message.Contains(traceId));
        }
    }

    /// <summary>Prepares the state for one category and sends the request that produces it.</summary>
    private async Task<HttpResponseMessage> SendAsync(string category, HttpClient client, Guid id)
    {
        switch (category)
        {
            case "invalid-input":
                return await GetOrderAsync(client, "not-a-guid");

            case "not-found":
                return await GetOrderAsync(client, $"{Guid.NewGuid()}");

            case "concurrent-change":
            {
                var (won, lost) = await RaceAsync(Fixture,
                    c => CancelAsync(c, $"{id}"),
                    c => ConfirmAsync(c, $"{id}"));
                won.Dispose();
                return lost;
            }

            case "stale-if-match":
                return await CancelAsync(client, $"{id}", null, "\"2\"");   // the order is at version 1

            case "body-too-large":
                return await CancelAsync(client, $"{id}", JsonSerializer.Serialize(new { reason = new string('a', 17 * 1024) }));

            case "business-rule":
                await SetStatusAsync(Factory, id, OrderStatus.Shipped);
                return await CancelAsync(client, $"{id}");

            case "status-without-behaviour":
                await SetStatusAsync(Factory, id, OrderStatus.StockReserved);
                return await ConfirmAsync(client, $"{id}");

            default:
                throw new ArgumentOutOfRangeException(nameof(category), category, null);
        }
    }
}
