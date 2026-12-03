using System.Reflection;
using Autofac;
using FluentValidation;
using Framework.Application.Commands;
using Framework.Application.Validation;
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

            builder
                .RegisterAssemblyTypes(_applicationAssembly)
                .AsClosedTypesOf(typeof(IValidator<>))
                .InstancePerLifetimeScope();

            // Every command handler is wrapped: validation runs before the handler.
            builder.RegisterGenericDecorator(typeof(ValidationCommandHandlerDecorator<>), typeof(ICommandHandler<>));
            builder.RegisterGenericDecorator(typeof(ValidationCommandHandlerDecorator<,>), typeof(ICommandHandler<,>));
        }
    }
}
