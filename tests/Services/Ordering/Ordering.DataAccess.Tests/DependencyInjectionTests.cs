using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess.Ef;

namespace Ordering.DataAccess.Tests;

public class DependencyInjectionTests
{
    [Fact]
    public void OrderingDbContext_can_be_resolved_from_container()
    {
        // No database is contacted: building the context only builds its options.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:OrderingDatabase"] = "Host=localhost;Database=unused;Username=unused"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddOrderingDataAccessEf(configuration);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        var dbContext = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();

        Assert.NotNull(dbContext);
    }
}
