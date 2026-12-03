using Autofac;
using Autofac.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess.Ef;
using Ordering.DataAccess.IoC;

namespace Ordering.DataAccess.Tests;

/// <summary>
/// Builds the DataAccess part of the container the same way the WebApi composition root does:
/// <see cref="DataAccessEFSetupDependency.AddOrderingDataAccessEf"/> on the service collection plus
/// <see cref="OrderingPersistenceModule"/> on Autofac (which registers the EF interceptors).
/// No database is contacted: resolving a DbContext only builds its options.
/// </summary>
internal static class DataAccessContainer
{
    public static AutofacServiceProvider Build()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:OrderingDatabase"] = "Host=localhost;Database=unused;Username=unused"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddOrderingDataAccessEf(configuration);

        var builder = new ContainerBuilder();
        builder.Populate(services);
        builder.RegisterModule(new OrderingPersistenceModule());

        return new AutofacServiceProvider(builder.Build());
    }
}
