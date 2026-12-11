using System.Net;
using System.Text.Json;
using Ordering.IntegrationTests.Infrastructure;
using Ordering.IntegrationTests.Idempotency;
using static Ordering.IntegrationTests.PlaceOrderApi.PlaceOrderRequests;

namespace Ordering.IntegrationTests.PlaceOrderApi;

/// <summary>SC-002: the order, its event and its key are stored together or not at all.</summary>
public class StorageFailureTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    [Fact]
    public async Task Failed_save_stores_nothing_and_the_same_key_succeeds_afterwards()
    {
        var failing = new FailingSaveChangesInterceptor();
        var body = Valid();

        await using (var host = Factory.WithTestHooks(interceptors: failing))
        {
            using var failed = await PostAsync(host.CreateClient(), "sc002-failure", body);

            Assert.True(failing.HasFailed);
            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
            using var problem = JsonDocument.Parse(await failed.Content.ReadAsStringAsync());
            Assert.Equal("urn:salesplatform:problem:internal-error", problem.RootElement.GetProperty("type").GetString());
        }

        Assert.Equal(new RowCounts(0, 0, 0), await CountRowsAsync(Factory));

        // FR-009: nothing was kept for the key, so the retry is a normal first request.
        using var retried = await PostAsync(Factory.CreateClient(), "sc002-failure", body);
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.False(WasReplayed(retried));
        Assert.Equal(new RowCounts(1, 1, 1), await CountRowsAsync(Factory));
    }
}
