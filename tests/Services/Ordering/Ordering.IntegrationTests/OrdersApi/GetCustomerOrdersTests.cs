using System.Net;
using System.Text.Json;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.IntegrationTests.Infrastructure;
using Xunit.Abstractions;
using static Ordering.IntegrationTests.OrdersApi.OrdersApi;

namespace Ordering.IntegrationTests.OrdersApi;

/// <summary>US2: a customer's orders over real HTTP, page by page, newest first (FR-003 to FR-005, SC-005).</summary>
public class GetCustomerOrdersTests(PostgresFixture fixture, ITestOutputHelper output) : PostgresTestBase(fixture)
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private sealed record Page(int Number, int PageSize, int TotalCount, List<JsonElement> Items)
    {
        public List<Guid> OrderIds => [.. Items.Select(i => i.GetProperty("orderId").GetGuid())];
    }

    private async Task<Page> ListAsync(string query, HttpClient? client = null)
    {
        using var response = await ListOrdersAsync(client ?? Factory.CreateClient(), query);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Expected 200, got {(int)response.StatusCode}: {text}");

        var body = JsonDocument.Parse(text).RootElement;
        return new Page(
            body.GetProperty("page").GetInt32(),
            body.GetProperty("pageSize").GetInt32(),
            body.GetProperty("totalCount").GetInt32(),
            [.. body.GetProperty("items").EnumerateArray()]);
    }

    /// <summary>Newest first, then the larger id. PostgreSQL compares a uuid like its text form, unlike <see cref="Guid.CompareTo(Guid)"/>.</summary>
    private static List<Guid> NewestFirst(IEnumerable<Order> orders) =>
    [
        .. orders
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id.Value.ToString(), StringComparer.Ordinal)
            .Select(o => o.Id.Value)
    ];

    /// <summary>Three orders of one customer, an hour apart, plus one order of another customer that is newer than all of them.</summary>
    private async Task<(Guid CustomerId, List<Guid> NewestFirst)> ThreeOrdersAndAStrangerAsync()
    {
        var customerId = Guid.NewGuid();
        Order[] orders = [.. Enumerable.Range(0, 3).Select(i => NewOrder(customerId, Start.AddHours(i)))];
        await StoreAsync(Factory, [.. orders, NewOrder(createdAt: Start.AddDays(1))]);
        return (customerId, NewestFirst(orders));
    }

    [Fact]
    public async Task First_page_has_the_two_newest_orders_and_the_total()
    {
        var (customerId, newestFirst) = await ThreeOrdersAndAStrangerAsync();

        var page = await ListAsync($"customerId={customerId}&page=1&pageSize=2");

        Assert.Equal((1, 2, 3), (page.Number, page.PageSize, page.TotalCount));
        Assert.Equal(newestFirst[..2], page.OrderIds);
    }

    [Fact]
    public async Task Second_page_has_the_oldest_order_and_the_same_total()
    {
        var (customerId, newestFirst) = await ThreeOrdersAndAStrangerAsync();

        var page = await ListAsync($"customerId={customerId}&page=2&pageSize=2");

        Assert.Equal((2, 2, 3), (page.Number, page.PageSize, page.TotalCount));
        Assert.Equal(newestFirst[2..], page.OrderIds);
    }

    [Fact]
    public async Task Customer_without_orders_gets_an_empty_page_and_a_zero_total()
    {
        await ThreeOrdersAndAStrangerAsync();

        var page = await ListAsync($"customerId={Guid.NewGuid()}");

        Assert.Equal((1, 20, 0), (page.Number, page.PageSize, page.TotalCount));
        Assert.Empty(page.Items);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(2147483647)]   // the offset no longer fits in an int: still an empty page, not a 500
    public async Task Page_after_the_last_is_empty_with_the_right_total(int pageNumber)
    {
        var (customerId, _) = await ThreeOrdersAndAStrangerAsync();

        var page = await ListAsync($"customerId={customerId}&page={pageNumber}&pageSize=2");

        Assert.Equal((pageNumber, 2, 3), (page.Number, page.PageSize, page.TotalCount));
        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task Last_possible_page_of_the_largest_size_is_empty_with_the_right_total()
    {
        var (customerId, _) = await ThreeOrdersAndAStrangerAsync();

        var page = await ListAsync($"customerId={customerId}&page=2147483647&pageSize=100");

        Assert.Equal(3, page.TotalCount);
        Assert.Empty(page.Items);
    }

    [Theory]
    [InlineData("page=0&pageSize=0", new[] { "customerId", "page", "pageSize" })]
    [InlineData("customerId={c}&page=0", new[] { "page" })]
    [InlineData("customerId={c}&page=-5&pageSize=101", new[] { "page", "pageSize" })]
    [InlineData("customerId={c}&pageSize=0", new[] { "pageSize" })]
    [InlineData("customerId=00000000-0000-0000-0000-000000000000", new[] { "customerId" })]
    [InlineData("customerId=not-a-uuid&page=1", new[] { "customerId" })]
    public async Task Invalid_input_is_a_400_with_a_Persian_message_per_field(string query, string[] fields)
    {
        using var response = await ListOrdersAsync(Factory.CreateClient(), query.Replace("{c}", $"{Guid.NewGuid()}"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("urn:salesplatform:problem:validation", problem.GetProperty("type").GetString());
        var errors = problem.GetProperty("errors").EnumerateObject().ToList();
        Assert.Equal(fields, errors.Select(e => e.Name));
        Assert.All(errors, e => Assert.Contains(Assert.Single(e.Value.EnumerateArray()).GetString()!, c => c is >= 'آ' and <= 'ی'));
    }

    [Fact]
    public async Task Without_page_and_page_size_the_first_20_are_returned()
    {
        var customerId = Guid.NewGuid();
        Order[] orders = [.. Enumerable.Range(0, 21).Select(i => NewOrder(customerId, Start.AddMinutes(i)))];
        await StoreAsync(Factory, orders);

        var page = await ListAsync($"customerId={customerId}");

        Assert.Equal((1, 20, 21), (page.Number, page.PageSize, page.TotalCount));
        Assert.Equal(NewestFirst(orders)[..20], page.OrderIds);
    }

    [Fact]
    public async Task Summary_fields_come_from_the_order_and_itemCount_counts_rows_not_quantities()
    {
        var customerId = Guid.NewGuid();
        var order = NewOrder(customerId, Start, Item(10m, 5, "A"), Item(20m, 5, "B"), Item(30m, 5, "C"));
        var id = await StoreAsync(Factory, order);
        await SetStatusAsync(Factory, id, Domain.Models.Orders.Enums.OrderStatus.Shipped);

        var item = Assert.Single((await ListAsync($"customerId={customerId}")).Items);

        Assert.Equal(id, item.GetProperty("orderId").GetGuid());
        Assert.Equal("Shipped", item.GetProperty("status").GetString());
        Assert.Equal(300m, item.GetProperty("totalAmount").GetDecimal());
        Assert.Equal("IRR", item.GetProperty("currency").GetString());
        Assert.Equal(3, item.GetProperty("itemCount").GetInt32());
        Assert.Equal(Start, item.GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(["orderId", "status", "totalAmount", "currency", "itemCount", "createdAt"], item.EnumerateObject().Select(p => p.Name));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SC_005_every_page_size_returns_all_25_orders_once_and_in_order(bool withoutIndexScans)
    {
        // Three orders share each CreatedAt: only the id can order them, and any other order would make pages overlap.
        // A scan of IX_Orders_CustomerId_CreatedAt_Id already returns rows by id, so without index scans PostgreSQL sorts
        // them itself: only then does a missing "Id DESC" in ORDER BY show (the planner may choose either plan in production).
        var customerId = Guid.NewGuid();
        Order[] orders = [.. Enumerable.Range(0, 25).Select(i => NewOrder(customerId, Start.AddMinutes(i / 3)))];
        await StoreAsync(Factory, [.. orders, NewOrder(createdAt: Start)]);
        var expected = NewestFirst(orders);
        await using var host = withoutIndexScans ? Factory.WithTestHooks(interceptors: new NoIndexScanInterceptor()) : null;
        var client = host?.CreateClient() ?? Factory.CreateClient();

        for (var pageSize = 1; pageSize <= 100; pageSize++)
        {
            var seen = new List<Guid>();
            for (var number = 1; ; number++)
            {
                var page = await ListAsync($"customerId={customerId}&page={number}&pageSize={pageSize}", client);
                Assert.Equal(25, page.TotalCount);
                if (page.Items.Count == 0)
                    break;
                Assert.True(page.Items.Count <= pageSize);
                seen.AddRange(page.OrderIds);
            }

            Assert.True(expected.SequenceEqual(seen), $"pageSize {pageSize}: got {seen.Count} ids, not the 25 in order.");
        }
    }

    [Fact]
    public async Task A_page_is_one_count_and_one_list_command_without_item_columns()
    {
        var customerId = Guid.NewGuid();
        await StoreAsync(Factory, NewOrder(customerId, Start, Item(), Item()), NewOrder(customerId, Start.AddHours(1)));
        var capture = new CapturingCommandInterceptor();
        await using var host = Factory.WithTestHooks(interceptors: capture);

        var page = await ListAsync($"customerId={customerId}&page=1&pageSize=20", host.CreateClient());

        Assert.Equal(2, page.Items.Count);
        foreach (var command in capture.Commands)
            output.WriteLine(command + Environment.NewLine);
        Assert.Equal(2, capture.Commands.Count);
        var (count, list) = (capture.Commands[0], capture.Commands[1]);
        Assert.Contains("count(*)", count);
        Assert.DoesNotContain("\"OrderItems\"", count);
        Assert.Contains("count(*)", list);                  // itemCount, in SQL
        Assert.DoesNotContain("\"ProductName\"", list);     // no item is loaded
        Assert.DoesNotContain("\"Shipping_", list);         // nor the rest of the order
    }

    [Fact]
    public async Task Page_after_the_last_runs_only_the_count()
    {
        var customerId = Guid.NewGuid();
        await StoreAsync(Factory, NewOrder(customerId));
        var capture = new CapturingCommandInterceptor();
        await using var host = Factory.WithTestHooks(interceptors: capture);

        var page = await ListAsync($"customerId={customerId}&page=2&pageSize=1", host.CreateClient());

        Assert.Equal(1, page.TotalCount);
        Assert.Empty(page.Items);
        Assert.Contains("count(*)", Assert.Single(capture.Commands));
    }
}
