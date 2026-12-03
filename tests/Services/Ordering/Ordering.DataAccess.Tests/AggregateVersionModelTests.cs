using Framework.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess.Interceptors;

namespace Ordering.DataAccess.Tests;

/// <summary>
/// <see cref="AggregateVersionInterceptor"/> silently skips an aggregate root that has no concurrency-token
/// <c>Version</c>, which would leave that aggregate without any concurrency protection and no failing test.
/// This walks the real model, so a new aggregate is covered as soon as it is mapped.
/// </summary>
public class AggregateVersionModelTests
{
    [Fact]
    public void Every_aggregate_root_has_a_long_Version_concurrency_token()
    {
        using var provider = DataAccessContainer.Build();
        using var scope = provider.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Model;

        var roots = AggregateRoots(model);
        Assert.NotEmpty(roots);   // guards against the check passing vacuously
        Assert.Contains(roots, t => t.ClrType == typeof(Ordering.Domain.Models.Orders.Entities.Order));

        Assert.Empty(Violations(model));
    }

    [Fact]
    public void Check_reports_an_aggregate_root_without_Version()
    {
        using var context = new ModelWithUnversionedAggregate();

        var violations = Violations(context.Model);

        Assert.Contains(violations, v => v.Contains(nameof(UnversionedAggregate)));
    }

    private static IReadOnlyList<IEntityType> AggregateRoots(IModel model) =>
        model.GetEntityTypes()
            .Where(t => !t.IsOwned() && typeof(IAggregateRoot).IsAssignableFrom(t.ClrType))
            .ToList();

    private static IReadOnlyList<string> Violations(IModel model)
    {
        var violations = new List<string>();

        foreach (var root in AggregateRoots(model))
        {
            var version = root.FindProperty(AggregateVersionInterceptor.VersionPropertyName);

            if (version is null)
                violations.Add($"{root.ClrType.Name}: no '{AggregateVersionInterceptor.VersionPropertyName}' property");
            else if (version.ClrType != typeof(long))
                violations.Add($"{root.ClrType.Name}: '{version.Name}' is {version.ClrType.Name}, expected Int64");
            else if (!version.IsConcurrencyToken)
                violations.Add($"{root.ClrType.Name}: '{version.Name}' is not configured with IsConcurrencyToken()");
        }

        return violations;
    }

    private sealed class UnversionedAggregate : AggregateRoot<Guid>
    {
    }

    private sealed class ModelWithUnversionedAggregate : DbContext
    {
        public ModelWithUnversionedAggregate()
            : base(new DbContextOptionsBuilder<ModelWithUnversionedAggregate>()
                .UseNpgsql("Host=unused;Database=unused")
                .Options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<UnversionedAggregate>().HasKey(a => a.Id);
    }
}
