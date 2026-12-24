using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess.Queries;

namespace Ordering.DataAccess.Tests;

/// <summary>
/// The read rows describe columns that the write model already describes. These tests compare the two descriptions without a
/// database, including the owned types (addresses, money). Two swapped columns of the same type are only found by the
/// integration test that reads a stored order back.
/// </summary>
public class ReadRowModelTests
{
    private static readonly string[] OrderColumns =
    [
        "Id", "CustomerId", "Status", "CreatedAt", "TotalAmount", "Currency", "Version", "ClosureReason",
        "Shipping_Country", "Shipping_Province", "Shipping_City", "Shipping_Street", "Shipping_PostalCode",
        "Billing_Country", "Billing_Province", "Billing_City", "Billing_Street", "Billing_PostalCode"
    ];

    private static readonly string[] OrderItemColumns =
    [
        "Id", "OrderId", "ProductId", "ProductVariantId", "ProductName", "Quantity", "UnitPrice_Amount", "UnitPrice_Currency"
    ];

    public static TheoryData<Type, string, string[]> Rows => new()
    {
        { typeof(OrderReadRow), "Orders", OrderColumns },
        { typeof(OrderItemReadRow), "OrderItems", OrderItemColumns }
    };

    private static IModel OrderingModel()
    {
        using var provider = DataAccessContainer.Build();
        using var scope = provider.CreateScope();
        return DesignTimeModel(scope.ServiceProvider.GetRequiredService<OrderingDbContext>());
    }

    private static IModel DesignTimeModel(DbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static IEntityType RowType(IModel model, Type row) =>
        model.FindEntityType(row) ?? throw new InvalidOperationException($"{row.Name} is not part of the model.");

    [Theory]
    [MemberData(nameof(Rows))]
    public void Row_is_mapped_to_a_view_named_like_the_table_and_to_no_table(Type row, string table, string[] columns)
    {
        var type = RowType(OrderingModel(), row);

        Assert.Equal(table, type.GetViewName());
        Assert.Equal("Ordering", type.GetViewSchema());
        Assert.Null(type.GetTableName());   // otherwise a migration would try to create or change the table
        Assert.Equal(columns.Order(StringComparer.Ordinal), RowColumns(type).Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void Every_column_of_a_row_matches_the_write_model(Type row, string table, string[] columns)
    {
        var model = OrderingModel();

        // The comparison must really see the owned types, or their columns would be reported as missing for the wrong reason.
        Assert.Superset(columns.ToHashSet(), TableColumns(model, table, "Ordering").Keys.ToHashSet());
        Assert.Empty(Mismatches(model, row));
    }

    [Fact]
    public void Comparison_reports_a_different_type_a_different_nullability_and_a_missing_column()
    {
        using var context = new DriftedContext();

        Assert.Equal(
            [
                "Note: read NULL, write NOT NULL",
                "Removed: not in the write model",
                "Status: read text, write character varying(32)"
            ],
            Mismatches(DesignTimeModel(context), typeof(DriftedContext.ReadRow)));
    }

    // ---- comparison ----------------------------------------------------------------------------------------------

    private sealed record Column(string? Type, bool IsNullable);

    /// <summary>Differences between a read row and the table with the same name, ordered by column name.</summary>
    private static List<string> Mismatches(IModel model, Type row)
    {
        var type = RowType(model, row);
        var written = TableColumns(model, type.GetViewName()!, type.GetViewSchema());
        var mismatches = new List<string>();

        foreach (var (name, read) in RowColumns(type).OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            if (!written.TryGetValue(name, out var write))
            {
                mismatches.Add($"{name}: not in the write model");
                continue;
            }

            if (read.Type != write.Type)
                mismatches.Add($"{name}: read {read.Type}, write {write.Type}");
            if (read.IsNullable != write.IsNullable)
                mismatches.Add($"{name}: read {Null(read)}, write {Null(write)}");
        }

        return mismatches;

        static string Null(Column column) => column.IsNullable ? "NULL" : "NOT NULL";
    }

    private static Dictionary<string, Column> RowColumns(IEntityType type) =>
        Columns([type], StoreObjectIdentifier.View(
            type.GetViewName() ?? throw new InvalidOperationException($"{type.ClrType.Name} is not mapped to a view."),
            type.GetViewSchema()));

    /// <summary>All columns of a table, whichever entity type maps them: an owned type shares the table of its owner.</summary>
    private static Dictionary<string, Column> TableColumns(IModel model, string table, string? schema) =>
        Columns(
            model.GetEntityTypes().Where(t => t.GetTableName() == table && t.GetSchema() == schema),
            StoreObjectIdentifier.Table(table, schema));

    private static Dictionary<string, Column> Columns(IEnumerable<IEntityType> types, StoreObjectIdentifier store) =>
        types.SelectMany(t => t.GetProperties())
            .Select(p => (Name: p.GetColumnName(store), Column: new Column(p.GetColumnType(store), p.IsColumnNullable(store))))
            .Where(c => c.Name is not null)
            .GroupBy(c => c.Name!)   // the key column is mapped by the owner and by each owned type
            .ToDictionary(g => g.Key, g => g.First().Column);

    /// <summary>A small model whose read row has drifted away from its table, to prove that the comparison notices.</summary>
    private sealed class DriftedContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder options) =>
            options.UseNpgsql("Host=localhost;Database=unused;Username=unused");

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<WriteRow>(b =>
            {
                b.ToTable("Things", "Sample");
                b.Property(r => r.Status).HasMaxLength(32);
            });
            modelBuilder.Entity<ReadRow>().ToView("Things", "Sample");
        }

        private sealed class WriteRow
        {
            public Guid Id { get; init; }
            public required string Status { get; init; }
            public required string Note { get; init; }
        }

        public sealed class ReadRow
        {
            public Guid Id { get; init; }
            public required string Status { get; init; }
            public string? Note { get; init; }
            public int Removed { get; init; }
        }
    }
}
