using Autofac;
using Framework.Application.Autofac;

namespace Ordering.ApplicationService.IoC
{
    /// <summary>
    /// Ordering's application-layer registrations. The CQRS plumbing (command bus, handlers, validators and the
    /// validation decorator) comes from the framework's <see cref="CqrsModule"/>; only Ordering-specific
    /// registrations belong here (none yet).
    /// </summary>
    public sealed class OrderingApplicationModule : Autofac.Module
    {
        protected override void Load(ContainerBuilder builder)
        {
            builder.RegisterModule(new CqrsModule(typeof(OrderingApplicationModule).Assembly));
        }
    }
}
