using Autofac;
using Ordering.ApplicationService.IoC;
using Ordering.DataAccess.IoC;

namespace Ordering.WebApi.Extensions
{
    public static class AutofacExtensions
    {
        public static void AddOrderingModules(this ContainerBuilder containerBuilder)
        {
            containerBuilder.RegisterModule(new OrderingApplicationModule());
            containerBuilder.RegisterModule(new OrderingPersistenceModule());
        }
    }
}
