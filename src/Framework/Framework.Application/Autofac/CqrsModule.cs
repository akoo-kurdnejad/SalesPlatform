using System.Reflection;
using Autofac;
using FluentValidation;
using Framework.Application.Commands;
using Framework.Application.Idempotency;
using Framework.Application.Validation;
using Module = Autofac.Module;

namespace Framework.Application.Autofac
{
    /// <summary>
    /// Registers the CQRS plumbing of one application assembly: <see cref="ICommandBus"/>, every command handler,
    /// every FluentValidation validator, the validation decorator around each command handler, and the idempotency
    /// decorator (with its per-scope <see cref="IdempotencyContext"/>) around handlers of <see cref="IIdempotentCommand"/>s.
    /// The service registers its own <see cref="IIdempotencyStore"/> (ADR-0013).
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

            builder.RegisterType<IdempotencyContext>().AsSelf().InstancePerLifetimeScope();

            // Decorators registered first are applied innermost. Resulting chain for an idempotent command:
            // Validation -> Idempotency -> handler, so an invalid command never consumes an idempotency key.
            // The idempotency decorator's generic constraint (IIdempotentCommand) keeps it off every other handler.
            builder.RegisterGenericDecorator(typeof(IdempotentCommandHandlerDecorator<,>), typeof(ICommandHandler<,>));

            // Every command handler is wrapped: validation runs before the handler.
            builder.RegisterGenericDecorator(typeof(ValidationCommandHandlerDecorator<>), typeof(ICommandHandler<>));
            builder.RegisterGenericDecorator(typeof(ValidationCommandHandlerDecorator<,>), typeof(ICommandHandler<,>));
        }
    }
}
