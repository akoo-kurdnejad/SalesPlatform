using Microsoft.EntityFrameworkCore;
using Ordering.DataAccess.Idempotency;
using Ordering.DataAccess.Messaging;
using Ordering.Domain.Models.Orders.Entities;

namespace Ordering.DataAccess
{
    public class OrderingDbContext : DbContext
    {
        public OrderingDbContext(DbContextOptions<OrderingDbContext> options): base(options)
        {
        }

        public DbSet<Order> Orders => Set<Order>();
        public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
        public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

        // Internal: a persistence detail of idempotent commands, reached only through UnitOfWork and IdempotencyStore.
        internal DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Must match the explicit schema used in every IEntityTypeConfiguration and the migrations history table.
            modelBuilder.HasDefaultSchema("Ordering");
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderingDbContext).Assembly);
            base.OnModelCreating(modelBuilder);
        }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder
                .Properties<DateTimeOffset>()
                .HaveColumnType("timestamp with time zone");
        }
    }
}
