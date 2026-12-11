using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess.Ef.Configurations;
using Ordering.DataAccess.Idempotency;
using Ordering.Domain.Models.Orders.Entities;

namespace Ordering.DataAccess.Tests;

/// <summary>
/// The EF model of <see cref="IdempotencyRecord"/> (data-model.md §4), checked without a database.
/// The primary key name matters at runtime: <c>UnitOfWork</c> recognises a concurrent duplicate key by it.
/// </summary>
public class IdempotencyRecordModelTests
{
    private static IEntityType RecordType(IModel model) =>
        model.FindEntityType(typeof(IdempotencyRecord))
            ?? throw new InvalidOperationException("IdempotencyRecord is not part of the model.");

    private static IModel Model()
    {
        using var provider = DataAccessContainer.Build();
        using var scope = provider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<OrderingDbContext>().GetService<IDesignTimeModel>().Model;
    }

    [Fact]
    public void Table_is_IdempotencyRecords_in_the_Ordering_schema()
    {
        var type = RecordType(Model());

        Assert.Equal("IdempotencyRecords", type.GetTableName());
        Assert.Equal("Ordering", type.GetSchema());
    }

    [Fact]
    public void Primary_key_is_customer_and_key_with_a_fixed_name()
    {
        var key = RecordType(Model()).FindPrimaryKey()!;

        Assert.Equal(
            [nameof(IdempotencyRecord.CustomerId), nameof(IdempotencyRecord.Key)],
            key.Properties.Select(p => p.Name));
        Assert.Equal("PK_IdempotencyRecords", key.GetName());
        Assert.Equal("PK_IdempotencyRecords", IdempotencyRecordConfiguration.PrimaryKeyName);
    }

    [Fact]
    public void Columns_have_the_documented_types_and_are_required()
    {
        var type = RecordType(Model());

        Assert.Equal("uuid", Column(type, nameof(IdempotencyRecord.CustomerId)));
        Assert.Equal("character varying(64)", Column(type, nameof(IdempotencyRecord.Key)));
        Assert.Equal("character varying(80)", Column(type, nameof(IdempotencyRecord.Fingerprint)));
        Assert.Equal("uuid", Column(type, nameof(IdempotencyRecord.ResultId)));
        Assert.Equal("timestamp with time zone", Column(type, nameof(IdempotencyRecord.CreatedAt)));

        Assert.All(type.GetProperties(), p => Assert.False(p.IsNullable, $"{p.Name} must be NOT NULL"));
    }

    [Fact]
    public void ResultId_references_the_order_and_is_deleted_with_it()
    {
        var foreignKey = Assert.Single(RecordType(Model()).GetForeignKeys());

        Assert.Equal(typeof(Order), foreignKey.PrincipalEntityType.ClrType);
        Assert.Equal([nameof(IdempotencyRecord.ResultId)], foreignKey.Properties.Select(p => p.Name));
        Assert.Equal(DeleteBehavior.Cascade, foreignKey.DeleteBehavior);

        // The record is not part of the Order aggregate: the order has no navigation to it.
        Assert.Null(foreignKey.PrincipalToDependent);
    }

    private static string? Column(IEntityType type, string property) =>
        type.FindProperty(property)!.GetColumnType();
}
