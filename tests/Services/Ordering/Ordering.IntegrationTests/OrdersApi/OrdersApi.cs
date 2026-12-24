using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.Creation;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.ValueObjects;
using Ordering.IntegrationTests.Infrastructure;

namespace Ordering.IntegrationTests.OrdersApi;

/// <summary>
/// Shared steps of the read, cancel and confirm tests: store an order through the write model, call the endpoints with any
/// (also malformed) input, and compare what is stored before and after a request.
/// </summary>
internal static class OrdersApi
{
    public const string Path = "/api/orders";
    public const string IfMatchHeader = "If-Match";

    // ---- stored orders -------------------------------------------------------------------------------------------

    public static OrderItemInput Item(decimal unitPrice = 100m, int quantity = 1, string productName = "Keyboard") =>
        new(ProductId.New(), ProductVariantId.New(), productName, "kb-01", Money.Create(unitPrice, "IRR"), Quantity.Create(quantity));

    /// <summary>A new Pending order that is not stored yet. Without items it gets one.</summary>
    public static Order NewOrder(Guid? customerId = null, DateTimeOffset? createdAt = null, params OrderItemInput[] items) =>
        Order.Create(
            new CustomerId(customerId ?? Guid.NewGuid()),
            Address.Create("Iran", "Tehran", "Tehran", "Valiasr St.", "1234567890"),
            null,
            items.Length == 0 ? [Item()] : items,
            createdAt ?? DateTimeOffset.UtcNow);

    /// <summary>Stores the orders with their domain events and returns the id of the first one.</summary>
    public static async Task<Guid> StoreAsync(OrderingApiFactory factory, params Order[] orders)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        db.Orders.AddRange(orders);
        await db.SaveChangesAsync();
        return orders[0].Id.Value;
    }

    /// <summary>Sets the status with raw SQL: the domain cannot reach most statuses yet. Version and outbox stay as they are.</summary>
    public static async Task SetStatusAsync(OrderingApiFactory factory, Guid orderId, OrderStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var rows = await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "Ordering"."Orders" SET "Status" = {status.ToString()} WHERE "Id" = {orderId}""");
        Assert.Equal(1, rows);
    }

    // ---- requests ------------------------------------------------------------------------------------------------

    /// <param name="orderId">A string, so that a test can send a malformed id.</param>
    public static Task<HttpResponseMessage> GetOrderAsync(HttpClient client, string orderId) =>
        client.GetAsync($"{Path}/{orderId}");

    /// <param name="query">The raw query string without "?", e.g. <c>customerId=...&amp;page=2</c>.</param>
    public static Task<HttpResponseMessage> ListOrdersAsync(HttpClient client, string query) =>
        client.GetAsync($"{Path}?{query}");

    /// <param name="json">The raw body; <c>null</c> sends no body at all.</param>
    /// <param name="ifMatch">One header line per value; none sends no header.</param>
    public static Task<HttpResponseMessage> CancelAsync(HttpClient client, string orderId, string? json = null, params string[] ifMatch) =>
        PostAsync(client, $"{Path}/{orderId}/cancel", json, ifMatch);

    /// <inheritdoc cref="CancelAsync"/>
    public static Task<HttpResponseMessage> ConfirmAsync(HttpClient client, string orderId, params string[] ifMatch) =>
        PostAsync(client, $"{Path}/{orderId}/confirm", null, ifMatch);

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string? json, string[] ifMatch)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (json is not null)
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");

        // Without validation: the typed header would refuse the malformed values the API has to answer with 400.
        foreach (var value in ifMatch)
            Assert.True(request.Headers.TryAddWithoutValidation(IfMatchHeader, value));

        return await client.SendAsync(request);
    }

    // ---- two changes at the same time ----------------------------------------------------------------------------

    /// <summary>
    /// Sends <paramref name="first"/> on a new host, holds its commit, sends <paramref name="second"/>, and releases the commit
    /// only when PostgreSQL shows the second waiting on the order's row lock. Returns both responses; the caller disposes them.
    /// Store the order through the main factory first: the interceptor holds the <b>first</b> commit of the new host.
    /// </summary>
    public static async Task<(HttpResponseMessage First, HttpResponseMessage Second)> RaceAsync(
        PostgresFixture fixture, Func<HttpClient, Task<HttpResponseMessage>> first, Func<HttpClient, Task<HttpResponseMessage>> second)
    {
        var hold = new BlockingCommitInterceptor(failAfterRelease: false);
        await using var host = fixture.Factory.WithTestHooks(interceptors: hold);

        var firstRequest = first(host.CreateClient());
        Task<HttpResponseMessage>? secondRequest = null;
        try
        {
            var held = await Task.WhenAny(hold.Holding, firstRequest, Task.Delay(TimeSpan.FromSeconds(30)));
            if (held == firstRequest)
                await firstRequest;   // surfaces the request's own exception
            Assert.True(held == hold.Holding, "Timed out waiting for the first request to hold its commit, or it finished first.");

            secondRequest = second(host.CreateClient());
            await LockWaits.WaitForAsync(fixture.ConnectionString, expected: 1, [secondRequest]);
        }
        finally
        {
            hold.Release();
        }

        return (await firstRequest, await secondRequest);
    }

    // ---- what is stored ------------------------------------------------------------------------------------------

    /// <summary>Status, version and closure reason of the order plus <b>all</b> outbox rows, read in a fresh scope.</summary>
    public static async Task<OrderSnapshot> SnapshotAsync(OrderingApiFactory factory, Guid orderId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var id = new OrderId(orderId);
        var order = await db.Orders.AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => new { o.Status, o.Version, o.ClosureReason })
            .SingleAsync();
        var outbox = await db.OutboxMessages.AsNoTracking().OrderBy(m => m.Id).ToListAsync();
        return new OrderSnapshot(order.Status, order.Version, order.ClosureReason, outbox);
    }

    /// <summary>The order and the outbox are exactly as in <paramref name="before"/>.</summary>
    public static async Task AssertUnchangedAsync(OrderingApiFactory factory, Guid orderId, OrderSnapshot before)
    {
        var after = await SnapshotAsync(factory, orderId);
        Assert.Equal(before.Status, after.Status);
        Assert.Equal(before.Version, after.Version);
        Assert.Equal(before.ClosureReason, after.ClosureReason);
        Assert.Equal(before.Outbox, after.Outbox);   // OutboxMessage is a record: compares every column
    }
}

/// <summary>Compare two of them with <see cref="OrdersApi.AssertUnchangedAsync"/>; record equality would compare the list by reference.</summary>
internal sealed record OrderSnapshot(OrderStatus Status, long Version, string? ClosureReason, IReadOnlyList<OutboxMessage> Outbox);
