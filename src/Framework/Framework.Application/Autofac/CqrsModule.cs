using System.Reflection;
using Autofac;
using FluentValidation;
using Framework.Application.Commands;
using Framework.Application.Validation;
using Module = Autofac.Module;

namespace Framework.Application.Autofac
{
    /// <summary>
    /// Registers the CQRS plumbing of one application assembly: <see cref="ICommandBus"/>, every command handler,
    /// every FluentValidation validator, and the validation decorator around each command handler.
    /// A bounded context registers it from its own application module and adds only context-specific registrations.
    /// </summary>
    public sealed class CqrsModule : Module
    {
        private readonly Assembly _applicationAssembly;

        public CqrsModule(Assembly applicationAssembly)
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
