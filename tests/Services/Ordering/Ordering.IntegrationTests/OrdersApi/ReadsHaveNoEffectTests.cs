using System.Net;
using Ordering.Domain.Models.Orders.Enums;
using static Ordering.IntegrationTests.OrdersApi.OrdersApi;

namespace Ordering.IntegrationTests.OrdersApi;

/// <summary>SC-001, FR-006: reading an order or a list never changes an order, its version or the outbox, in any stored status.</summary>
public class ReadsHaveNoEffectTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    [Fact]
    public async Task Repeated_detail_and_list_reads_leave_every_order_and_the_outbox_unchanged()
    {
        var customerId = Guid.NewGuid();
        var statuses = Enum.GetValues<OrderStatus>();
        var ids = new List<Guid>();
        for (var i = 0; i < statuses.Length; i++)
        {
            var id = await StoreAsync(Factory, NewOrder(customerId, DateTimeOffset.UtcNow.AddMinutes(-i)));
            await SetStatusAsync(Factory, id, statuses[i]);
            ids.Add(id);
        }

        var before = new Dictionary<Guid, OrderSnapshot>();
        foreach (var id in ids)
            before[id] = await SnapshotAsync(Factory, id);

        var client = Factory.CreateClient();
        var reads = 0;
        for (var round = 0; round < 2; round++)
        {
            foreach (var id in ids)
            {
                using var details = await GetOrderAsync(client, $"{id}");
                Assert.Equal(HttpStatusCode.OK, details.StatusCode);
                reads++;
            }

            foreach (var query in new[] { $"customerId={customerId}", $"customerId={customerId}&page=2&pageSize=5" })
            {
                using var list = await ListOrdersAsync(client, query);
                Assert.Equal(HttpStatusCode.OK, list.StatusCode);
                reads++;
            }
        }

        Assert.True(reads >= 20);
        Assert.Equal(11, ids.Count);
        foreach (var id in ids)
            await AssertUnchangedAsync(Factory, id, before[id]);
    }
}
