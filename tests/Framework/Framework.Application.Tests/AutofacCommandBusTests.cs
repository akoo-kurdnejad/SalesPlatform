using Autofac;
using FluentValidation;
using Framework.Application.Autofac;
using Framework.Application.Commands;

namespace Framework.Application.Tests;

public sealed record PlaceOrder(string Customer) : ICommand;

public sealed record CreateOrder(string Customer, int Quantity) : ICommand<Guid>;

/// <summary>Records which commands actually reached a handler.</summary>
public sealed class HandledCommands
{
    public List<object> Items { get; } = [];
}

public sealed class PlaceOrderHandler(HandledCommands log) : ICommandHandler<PlaceOrder>
{
    public Task HandleAsync(PlaceOrder command, CancellationToken cancellationToken = default)
    {
        log.Items.Add(command);
        return Task.CompletedTask;
    }
}

public sealed class CreateOrderHandler(HandledCommands log) : ICommandHandler<CreateOrder, Guid>
{
    public static readonly Guid CreatedId = Guid.NewGuid();

    public Task<Guid> HandleAsync(CreateOrder command, CancellationToken cancellationToken = default)
    {
        log.Items.Add(command);
        return Task.FromResult(CreatedId);
    }
}

public sealed class PlaceOrderValidator : AbstractValidator<PlaceOrder>
{
    public PlaceOrderValidator() => RuleFor(c => c.Customer).NotEmpty();
}

public sealed class CreateOrderCustomerValidator : AbstractValidator<CreateOrder>
{
    public CreateOrderCustomerValidator() => RuleFor(c => c.Customer).NotEmpty();
}

public sealed class CreateOrderQuantityValidator : AbstractValidator<CreateOrder>
{
    public CreateOrderQuantityValidator() => RuleFor(c => c.Quantity).GreaterThan(0);
}

public class AutofacCommandBusTests
{
    private static ILifetimeScope BuildScope()
    {
        var builder = new ContainerBuilder();
        builder.RegisterModule(new OrderingApplicationModule(typeof(AutofacCommandBusTests).Assembly));
        builder.RegisterType<HandledCommands>().AsSelf().InstancePerLifetimeScope();
        return builder.Build().BeginLifetimeScope();
    }

    [Fact]
    public async Task Dispatches_valid_command_to_its_handler()
    {
        using var scope = BuildScope();
        var command = new PlaceOrder("alice");

        await scope.Resolve<ICommandBus>().DispatchAsync(command);

        Assert.Single(scope.Resolve<HandledCommands>().Items, command);
    }

    [Fact]
    public async Task Dispatches_valid_command_with_result_and_returns_handler_result()
    {
        using var scope = BuildScope();

        var id = await scope.Resolve<ICommandBus>().DispatchAsync<CreateOrder, Guid>(new CreateOrder("bob", 1));

        Assert.Equal(CreateOrderHandler.CreatedId, id);
    }

    [Fact]
    public async Task Invalid_command_is_rejected_and_never_reaches_handler()
    {
        using var scope = BuildScope();

        await Assert.ThrowsAsync<ValidationException>(
            () => scope.Resolve<ICommandBus>().DispatchAsync(new PlaceOrder("")));

        Assert.Empty(scope.Resolve<HandledCommands>().Items);
    }

    [Fact]
    public async Task Failures_from_all_validators_are_reported_together()
    {
        using var scope = BuildScope();

        var ex = await Assert.ThrowsAsync<ValidationException>(
            () => scope.Resolve<ICommandBus>().DispatchAsync<CreateOrder, Guid>(new CreateOrder("", 0)));

        Assert.Equal(
            ["Customer", "Quantity"],
            ex.Errors.Select(e => e.PropertyName).Order());
        Assert.Empty(scope.Resolve<HandledCommands>().Items);
    }

    [Fact]
    public async Task Null_command_is_rejected()
    {
        using var scope = BuildScope();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => scope.Resolve<ICommandBus>().DispatchAsync<PlaceOrder>(null!));
    }
}
