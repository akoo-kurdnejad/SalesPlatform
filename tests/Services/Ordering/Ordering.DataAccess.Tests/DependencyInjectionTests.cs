using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess.Interceptors;

namespace Ordering.DataAccess.Tests;

public class DependencyInjectionTests
{
    [Fact]
    public void OrderingDbContext_can_be_resolved_from_container()
    {
        using var provider = DataAccessContainer.Build();
        using var scope = provider.CreateScope();

        var dbContext = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();

        Assert.NotNull(dbContext);
    }

    [Fact]
    public void EF_interceptors_are_registered_as_singletons()
    {
        using var provider = DataAccessContainer.Build();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        Assert.Same(
            first.ServiceProvider.GetRequiredService<OutboxDomainEventInterceptor>(),
            second.ServiceProvider.GetRequiredService<OutboxDomainEventInterceptor>());
        Assert.Same(
            first.ServiceProvider.GetRequiredService<AggregateVersionInterceptor>(),
            second.ServiceProvider.GetRequiredService<AggregateVersionInterceptor>());
    }
}
