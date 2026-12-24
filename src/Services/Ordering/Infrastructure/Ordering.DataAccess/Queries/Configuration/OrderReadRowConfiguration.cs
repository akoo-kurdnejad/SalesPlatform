using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ordering.DataAccess.Queries.Configuration;

/// <summary>
/// Maps <see cref="OrderReadRow"/> onto the existing <c>Orders</c> table. <c>ToView</c> keeps it out of migrations; no
/// database view exists. Names and types are written out and must equal those in <c>OrderConfiguration</c>.
/// </summary>
internal sealed class OrderReadRowConfiguration : IEntityTypeConfiguration<OrderReadRow>
{
    public void Configure(EntityTypeBuilder<OrderReadRow> builder)
    {
        builder.ToView("Orders", "Ordering");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Id).HasColumnName("Id").HasColumnType("uuid");
        builder.Property(r => r.CustomerId).HasColumnName("CustomerId").HasColumnType("uuid");
        builder.Property(r => r.Status).HasColumnName("Status").HasColumnType("character varying(32)");
        builder.Property(r => r.CreatedAt).HasColumnName("CreatedAt").HasColumnType("timestamp with time zone");
        builder.Property(r => r.TotalAmount).HasColumnName("TotalAmount").HasColumnType("numeric(18,2)");
        builder.Property(r => r.Currency).HasColumnName("Currency").HasColumnType("character varying(10)");
        builder.Property(r => r.Version).HasColumnName("Version").HasColumnType("bigint");
        builder.Property(r => r.ClosureReason).HasColumnName("ClosureReason").HasColumnType("character varying(500)");

        builder.Property(r => r.ShippingCountry).HasColumnName("Shipping_Country").HasColumnType("character varying(100)");
        builder.Property(r => r.ShippingProvince).HasColumnName("Shipping_Province").HasColumnType("character varying(100)");
        builder.Property(r => r.ShippingCity).HasColumnName("Shipping_City").HasColumnType("character varying(100)");
        builder.Property(r => r.ShippingStreet).HasColumnName("Shipping_Street").HasColumnType("character varying(250)");
        builder.Property(r => r.ShippingPostalCode).HasColumnName("Shipping_PostalCode").HasColumnType("character varying(20)");

        builder.Property(r => r.BillingCountry).HasColumnName("Billing_Country").HasColumnType("character varying(100)");
        builder.Property(r => r.BillingProvince).HasColumnName("Billing_Province").HasColumnType("character varying(100)");
        builder.Property(r => r.BillingCity).HasColumnName("Billing_City").HasColumnType("character varying(100)");
        builder.Property(r => r.BillingStreet).HasColumnName("Billing_Street").HasColumnType("character varying(250)");
        builder.Property(r => r.BillingPostalCode).HasColumnName("Billing_PostalCode").HasColumnType("character varying(20)");

        builder.HasMany(r => r.Items)
               .WithOne()
               .HasForeignKey(i => i.OrderId);
    }
}
