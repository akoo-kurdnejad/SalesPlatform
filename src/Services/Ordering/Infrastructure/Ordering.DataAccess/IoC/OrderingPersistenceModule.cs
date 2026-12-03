using Autofac;
using Ordering.ApplicationService.Common;
using Ordering.DataAccess.Base;
using Ordering.DataAccess.Ef.Repositories;
using Ordering.DataAccess.Interceptors;
using Ordering.Domain.Models.Orders.Repository;

namespace Ordering.DataAccess.IoC
{
    public sealed class OrderingPersistenceModule : Module
    {
        protected override void Load(ContainerBuilder builder)
        {
            builder.RegisterType<UnitOfWork>().As<IUnitOfWork>().InstancePerLifetimeScope();
            builder.RegisterType<OrderRepository>().As<IOrderRepository>().InstancePerLifetimeScope();

            // Stateless, so one instance of each can be shared by every DbContext.
            builder.RegisterType<OutboxDomainEventInterceptor>().SingleInstance();
            builder.RegisterType<AggregateVersionInterceptor>().SingleInstance();
        }
    }
}
