using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Ordering.DataAccess;
using Ordering.Domain.Models.Orders.Entities;

namespace Ordering.IntegrationTests;

/// <summary>
/// The index behind the customer order list (data-model.md §7), checked in the database the real migration chain
/// built. PostgreSQL does not record whether an index was built CONCURRENTLY, so that part is checked on the model.
/// </summary>
public class OrdersCustomerListIndexTests(PostgresFixture fixture) : PostgresTestBase(fixture)
{
    private const string IndexName = "IX_Orders_CustomerId_CreatedAt_Id";

    private sealed record IndexColumn(string Name, bool Descending);

    private sealed record StoredIndex(string Table, bool IsValid, IReadOnlyList<IndexColumn> Columns);

    /// <summary>Reads the index from the catalog: its table, validity and key columns in order with their direction.</summary>
    private async Task<StoredIndex?> StoredIndexAsync()
    {
        await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand(
            """
            SELECT t.relname, i.indisvalid, a.attname, (k.opt & 1) = 1 AS descending
            FROM pg_index i
            JOIN pg_class ic ON ic.oid = i.indexrelid
            JOIN pg_namespace n ON n.oid = ic.relnamespace
            JOIN pg_class t ON t.oid = i.indrelid
            CROSS JOIN LATERAL unnest(i.indkey::int2[], i.indoption::int2[]) WITH ORDINALITY AS k(attnum, opt, ord)
            JOIN pg_attribute a ON a.attrelid = i.indrelid AND a.attnum = k.attnum
            WHERE n.nspname = 'Ordering' AND ic.relname = @name
            ORDER BY k.ord
            """, connection);
        command.Parameters.AddWithValue("name", IndexName);

        string? table = null;
        var isValid = false;
        var columns = new List<IndexColumn>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            table = reader.GetString(0);
            isValid = reader.GetBoolean(1);
            columns.Add(new IndexColumn(reader.GetString(2), reader.GetBoolean(3)));
        }

        return table is null ? null : new StoredIndex(table, isValid, columns);
    }

    [Fact]
    public async Task Index_exists_on_Orders_with_the_columns_and_directions_of_the_list_order()
    {
        var index = await StoredIndexAsync();

        Assert.NotNull(index);
        Assert.Equal("Orders", index.Table);
        Assert.Equal(
            [new IndexColumn("CustomerId", false), new IndexColumn("CreatedAt", true), new IndexColumn("Id", true)],
            index.Columns);
    }

    [Fact]
    public async Task Index_is_valid()
    {
        // A failed CREATE INDEX CONCURRENTLY leaves an invalid index behind instead of none.
        var index = await StoredIndexAsync();

        Assert.NotNull(index);
        Assert.True(index.IsValid, $"{IndexName} exists but pg_index.indisvalid is false.");
    }

    [Fact]
    public void Index_is_declared_concurrently_in_the_model()
    {
        using var scope = Factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<OrderingDbContext>().GetService<IDesignTimeModel>().Model;
        var orderType = model.FindEntityType(typeof(Order))
            ?? throw new InvalidOperationException("Order is not part of the model.");

        var index = orderType.GetIndexes().SingleOrDefault(i => i.GetDatabaseName() == IndexName);

        Assert.NotNull(index);
        Assert.True(index.IsCreatedConcurrently());
    }
}
