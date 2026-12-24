using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ordering.DataAccess.Queries.Configuration;

/// <summary>
/// Maps <see cref="OrderItemReadRow"/> onto the existing <c>OrderItems</c> table, like <see cref="OrderReadRowConfiguration"/>.
/// Names and types must equal those in <c>OrderItemConfiguration</c>.
/// </summary>
internal sealed class OrderItemReadRowConfiguration : IEntityTypeConfiguration<OrderItemReadRow>
{
    public void Configure(EntityTypeBuilder<OrderItemReadRow> builder)
    {
        builder.ToView("OrderItems", "Ordering");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Id).HasColumnName("Id").HasColumnType("uuid");
        builder.Property(r => r.OrderId).HasColumnName("OrderId").HasColumnType("uuid");
        builder.Property(r => r.ProductId).HasColumnName("ProductId").HasColumnType("uuid");
        builder.Property(r => r.ProductVariantId).HasColumnName("ProductVariantId").HasColumnType("uuid");
        builder.Property(r => r.ProductName).HasColumnName("ProductName").HasColumnType("character varying(200)");
        builder.Property(r => r.Quantity).HasColumnName("Quantity").HasColumnType("integer");
        builder.Property(r => r.UnitPriceAmount).HasColumnName("UnitPrice_Amount").HasColumnType("numeric(18,2)");
        builder.Property(r => r.UnitPriceCurrency).HasColumnName("UnitPrice_Currency").HasColumnType("character varying(10)");
    }
}
