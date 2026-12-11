using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.DataAccess.Idempotency;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.ValueObjects;

namespace Ordering.DataAccess.Ef.Configurations;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    /// <summary>
    /// The (CustomerId, Key) primary key. <c>UnitOfWork</c> recognises a concurrent duplicate key by this name in the
    /// 23505 error, so it must not change.
    /// </summary>
    internal const string PrimaryKeyName = "PK_IdempotencyRecords";

    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyRecords", "Ordering");

        builder.HasKey(r => new { r.CustomerId, r.Key })
               .HasName(PrimaryKeyName);

        builder.Property(r => r.Key)
               .HasMaxLength(64)
               .IsRequired();

        // "v1:" + 64 hex characters today; room for a longer prefix of a later version.
        builder.Property(r => r.Fingerprint)
               .HasMaxLength(80)
               .IsRequired();

        builder.Property(r => r.ResultId)
               .HasConversion(id => id.Value, value => new OrderId(value))
               .IsRequired();

        builder.Property(r => r.CreatedAt)
               .IsRequired();

        // No navigation from Order: the record is not part of the aggregate. Deleting the order deletes its key (FR-015).
        builder.HasOne<Order>()
               .WithMany()
               .HasForeignKey(r => r.ResultId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
