using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.DataAccess.Ef.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders", "Ordering");

        builder.HasKey(o => o.Id);

        builder.Property(o => o.Id)
               .HasColumnName("Id")
               .HasConversion(id => id.Value, value => new OrderId(value))
               .ValueGeneratedNever();

        builder.Property(o => o.CustomerId)
               .HasColumnName("CustomerId")
               .HasConversion(id => id.Value, value => new CustomerId(value))
               .IsRequired();

        // Status با private setter ذخیره می‌شود و منبع حقیقت وضعیت است؛ شیء State داخل Order از روی آن Lazy ساخته می‌شود (Map نمی‌شود).
        builder.Property(o => o.Status)
               .HasColumnName("Status")
               .HasConversion<string>()
               .HasMaxLength(32)
               .IsRequired();

        // Optimistic concurrency: در WHERE هر UPDATE/DELETE می‌آید. مقدار را AggregateVersionInterceptor افزایش می‌دهد،
        // حتی وقتی فقط یک OrderItem یا Owned type تغییر کرده باشد.
        builder.Property(o => o.Version)
               .HasColumnName("Version")
               .IsConcurrencyToken()
               .IsRequired();

        // Reason of a cancel or reject (ADR-0011 Amendment 4); nullable from the domain's annotation. The aggregate trims it and
        // enforces the same length, so the database limit is never the one that refuses a reason.
        builder.Property(o => o.ClosureReason)
               .HasColumnName("ClosureReason")
               .HasMaxLength(Order.MaxClosureReasonLength);

        // Money به صورت ComplexProperty / Owned
        builder.OwnsOne(o => o.TotalAmount, money =>
        {
            money.Property(m => m.Amount)
                 .HasColumnName("TotalAmount")
                 .HasColumnType("numeric(18,2)")
                 .IsRequired();

            money.Property(m => m.Currency)
                 .HasColumnName("Currency")
                 .HasMaxLength(10)
                 .IsRequired();
        });
        builder.Navigation(o => o.TotalAmount).IsRequired();

        builder.OwnsOne(o => o.ShippingAddress, addr =>
        {
            addr.Property(a => a.Country).HasColumnName("Shipping_Country").HasMaxLength(100).IsRequired();
            // Province is optional in the domain but stored as '' (Address.Create), so the column is NOT NULL.
            addr.Property(a => a.Province).HasColumnName("Shipping_Province").HasMaxLength(100).IsRequired();
            addr.Property(a => a.City).HasColumnName("Shipping_City").HasMaxLength(100).IsRequired();
            addr.Property(a => a.Street).HasColumnName("Shipping_Street").HasMaxLength(250).IsRequired();
            addr.Property(a => a.PostalCode).HasColumnName("Shipping_PostalCode").HasMaxLength(20).IsRequired();
        });
        builder.Navigation(o => o.ShippingAddress).IsRequired();

        builder.OwnsOne(o => o.BillingAddress, addr =>
        {
            addr.Property(a => a.Country).HasColumnName("Billing_Country").HasMaxLength(100).IsRequired();
            addr.Property(a => a.Province).HasColumnName("Billing_Province").HasMaxLength(100).IsRequired();
            addr.Property(a => a.City).HasColumnName("Billing_City").HasMaxLength(100).IsRequired();
            addr.Property(a => a.Street).HasColumnName("Billing_Street").HasMaxLength(250).IsRequired();
            addr.Property(a => a.PostalCode).HasColumnName("Billing_PostalCode").HasMaxLength(20).IsRequired();
        });
        builder.Navigation(o => o.BillingAddress).IsRequired();

        // Customer order list (data-model.md §7): newest first, Id breaks CreatedAt ties so pages never overlap.
        // Built CONCURRENTLY so the migration does not block writes to Orders while the index is created.
        builder.HasIndex(o => new { o.CustomerId, o.CreatedAt, o.Id })
               .HasDatabaseName("IX_Orders_CustomerId_CreatedAt_Id")
               .IsDescending(false, true, true)
               .IsCreatedConcurrently();

        builder.HasMany(o => o.Items)
               .WithOne()
               .HasForeignKey("OrderId")
               .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(o => o.Items)
               .UsePropertyAccessMode(PropertyAccessMode.Field)
               .HasField("_items");
    }
}