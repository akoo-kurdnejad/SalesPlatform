using Autofac;
using Framework.Application.Commands;
using System.Reflection;
using Module = Autofac.Module;

namespace Framework.Application.Autofac
{
    public sealed class OrderingApplicationModule : Module
    {
        private readonly Assembly _applicationAssembly;

        public OrderingApplicationModule(Assembly applicationAssembly)
        {
            _applicationAssembly = applicationAssembly
                ?? throw new ArgumentNullException(nameof(applicationAssembly));
        }

        protected override void Load(ContainerBuilder builder)
        {
            builder.RegisterType<AutofacCommandBus>().As<ICommandBus>().InstancePerLifetimeScope();

            builder
                .RegisterAssemblyTypes(_applicationAssembly)
                .AsClosedTypesOf(typeof(ICommandHandler<>))
                .AsImplementedInterfaces()
                .InstancePerLifetimeScope();

            builder
                .RegisterAssemblyTypes(_applicationAssembly)
                .AsClosedTypesOf(typeof(ICommandHandler<,>))
                .AsImplementedInterfaces()
                .InstancePerLifetimeScope();
        }
    }
}