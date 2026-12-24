using Autofac;
using Framework.Application.Idempotency;
using Framework.Application.Persistence;
using Framework.Application.Queries;
using Ordering.DataAccess.Base;
using Ordering.DataAccess.Idempotency;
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
            builder.RegisterType<IdempotencyStore>().As<IIdempotencyStore>().InstancePerLifetimeScope();

            // Query handlers read the DbContext directly, so they live here and not in the application assembly that
            // CqrsModule scans. CqrsModule's validation decorator wraps them as well.
            builder
                .RegisterAssemblyTypes(typeof(OrderingPersistenceModule).Assembly)
                .AsClosedTypesOf(typeof(IQueryHandler<,>))
                .AsImplementedInterfaces()
                .InstancePerLifetimeScope();

            // Stateless, so one instance of each can be shared by every DbContext.
            builder.RegisterType<OutboxDomainEventInterceptor>().SingleInstance();
            builder.RegisterType<AggregateVersionInterceptor>().SingleInstance();
        }
    }
}
