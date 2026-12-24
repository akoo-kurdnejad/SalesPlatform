using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.Models.Orders.Entities;

namespace Ordering.DataAccess.Tests;

/// <summary>The reason of a cancel or reject is one optional column on the order (ADR-0011 Amendment 4).</summary>
public class OrderClosureReasonModelTests
{
    [Fact]
    public void Closure_reason_is_an_optional_column_as_long_as_the_domain_limit()
    {
        using var provider = DataAccessContainer.Build();
        using var scope = provider.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<OrderingDbContext>().GetService<IDesignTimeModel>().Model;

        var property = model.FindEntityType(typeof(Order))!.FindProperty(nameof(Order.ClosureReason))!;
        var table = StoreObjectIdentifier.Table("Orders", "Ordering");

        Assert.Equal("ClosureReason", property.GetColumnName(table));
        Assert.True(property.IsColumnNullable(table));
        Assert.Equal(Order.MaxClosureReasonLength, property.GetMaxLength());
        Assert.Equal("character varying(500)", property.GetColumnType(table));
    }
}
