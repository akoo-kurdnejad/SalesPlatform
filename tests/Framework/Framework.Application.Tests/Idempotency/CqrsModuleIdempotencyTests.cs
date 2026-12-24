using System.Reflection;
using Autofac;
using FluentValidation;
using Framework.Application.Autofac;
using Framework.Application.Commands;
using Framework.Application.Idempotency;
using Framework.Application.Validation;

namespace Framework.Application.Tests.Idempotency;

public sealed record ReserveStock(string IdempotencyKey, Guid IdempotencyScope, int Quantity)
    : ICommand<Guid>, IIdempotentCommand;

public sealed class ReserveStockHandler(IdempotencyContext context) : ICommandHandler<ReserveStock, Guid>
{
    public static readonly Guid CreatedId = Guid.NewGuid();

    public Task<Guid> HandleAsync(ReserveStock command, CancellationToken cancellationToken = default)
    {
        Assert.NotNull(context.Pending);   // the decorator registered the record before the handler ran
        return Task.FromResult(CreatedId);
    }
}

public sealed class ReserveStockValidator : AbstractValidator<ReserveStock>
{
    public ReserveStockValidator() => RuleFor(c => c.Quantity).GreaterThan(0);
}

/// <summary>Counts store reads, to prove that an invalid command never reaches the idempotency decorator.</summary>
public sealed class CountingIdempotencyStore : IIdempotencyStore
{
    public int Reads { get; private set; }

    public Task<IdempotencyEntry?> FindAsync(Guid scope, string key, CancellationToken cancellationToken = default)
    {
        Reads++;
        return Task.FromResult<IdempotencyEntry?>(null);
    }

    public Task<IdempotencyEntry?> FindCommittedAsync(Guid scope, string key, CancellationToken cancellationToken = default)
    {
        Reads++;
        return Task.FromResult<IdempotencyEntry?>(null);
    }
}

public class CqrsModuleIdempotencyTests
{
    private static IContainer BuildContainer()
    {
        var builder = new ContainerBuilder();
        builder.RegisterModule(new CqrsModule(typeof(CqrsModuleIdempotencyTests).Assembly));
        builder.RegisterType<HandledCommands>().AsSelf().InstancePerLifetimeScope();
        builder.RegisterType<CountingIdempotencyStore>().As<IIdempotencyStore>().AsSelf().InstancePerLifetimeScope();
        return builder.Build();
    }

    /// <summary>Walks the decorator chain through each decorator's private <c>_inner</c> field, outermost first.</summary>
    internal static List<Type> Chain(object handler)
    {
        var chain = new List<Type>();
        for (var current = handler; current is not null;)
        {
            chain.Add(current.GetType());
            current = current.GetType()
                .GetField("_inner", BindingFlags.Instance | BindingFlags.NonPublic)?
                .GetValue(current);
        }
        return chain;
    }

    [Fact]
    public void Idempotent_command_is_wrapped_validation_first_then_idempotency_then_handler()
    {
        using var container = BuildContainer();
        using var scope = container.BeginLifetimeScope();

        var chain = Chain(scope.Resolve<ICommandHandler<ReserveStock, Guid>>());

        Assert.Equal(
            [
                typeof(ValidationCommandHandlerDecorator<ReserveStock, Guid>),
                typeof(IdempotentCommandHandlerDecorator<ReserveStock, Guid>),
                typeof(ReserveStockHandler),
            ],
            chain);
    }

    [Fact]
    public void Non_idempotent_command_gets_no_idempotency_decorator()
    {
        using var container = BuildContainer();
        using var scope = container.BeginLifetimeScope();

        var chain = Chain(scope.Resolve<ICommandHandler<CreateOrder, Guid>>());

        Assert.Equal([typeof(ValidationCommandHandlerDecorator<CreateOrder, Guid>), typeof(CreateOrderHandler)], chain);
    }

    [Fact]
    public void Idempotency_context_is_one_instance_per_lifetime_scope()
    {
        using var container = BuildContainer();
        using var first = container.BeginLifetimeScope();
        using var second = container.BeginLifetimeScope();

        Assert.Same(first.Resolve<IdempotencyContext>(), first.Resolve<IdempotencyContext>());
        Assert.NotSame(first.Resolve<IdempotencyContext>(), second.Resolve<IdempotencyContext>());
    }

    [Fact]
    public async Task Valid_idempotent_command_dispatched_through_the_bus_reaches_the_handler()
    {
        using var container = BuildContainer();
        using var scope = container.BeginLifetimeScope();

        var id = await scope.Resolve<ICommandBus>()
            .DispatchAsync<ReserveStock, Guid>(new ReserveStock("key-1", Guid.NewGuid(), 1));

        Assert.Equal(ReserveStockHandler.CreatedId, id);
        Assert.Equal(1, scope.Resolve<CountingIdempotencyStore>().Reads);
    }

    [Fact]
    public async Task Invalid_idempotent_command_is_rejected_before_the_idempotency_store_is_read()
    {
        using var container = BuildContainer();
        using var scope = container.BeginLifetimeScope();

        await Assert.ThrowsAsync<ValidationException>(() =>
            scope.Resolve<ICommandBus>().DispatchAsync<ReserveStock, Guid>(new ReserveStock("key-1", Guid.NewGuid(), 0)));

        Assert.Equal(0, scope.Resolve<CountingIdempotencyStore>().Reads);
        Assert.Null(scope.Resolve<IdempotencyContext>().Pending);
    }
}
