using Autofac;
using FluentValidation;
using Framework.Application.Autofac;
using Framework.Application.Queries;
using Framework.Application.Tests.Idempotency;
using Framework.Application.Validation;

namespace Framework.Application.Tests;

public sealed record FindProduct(string Name, int Limit) : IQuery<string>;

/// <summary>A query without a validator.</summary>
public sealed record CountProducts : IQuery<int>;

/// <summary>Records what actually reached a query handler.</summary>
public sealed class HandledQueries
{
    public List<(object Query, CancellationToken Token)> Items { get; } = [];
}

public sealed class FindProductHandler(HandledQueries log) : IQueryHandler<FindProduct, string>
{
    public Task<string> HandleAsync(FindProduct query, CancellationToken cancellationToken = default)
    {
        log.Items.Add((query, cancellationToken));
        return Task.FromResult($"found {query.Name}");
    }
}

public sealed class CountProductsHandler : IQueryHandler<CountProducts, int>
{
    public Task<int> HandleAsync(CountProducts query, CancellationToken cancellationToken = default) => Task.FromResult(42);
}

public sealed class FindProductNameValidator : AbstractValidator<FindProduct>
{
    public FindProductNameValidator() => RuleFor(q => q.Name).NotEmpty();
}

public sealed class FindProductLimitValidator : AbstractValidator<FindProduct>
{
    public FindProductLimitValidator() => RuleFor(q => q.Limit).GreaterThan(0);
}

public class AutofacQueryBusTests
{
    /// <summary>Stands for an outer layer (DataAccess) that registers the query handlers itself.</summary>
    private sealed class QueryHandlersModule : Module
    {
        protected override void Load(ContainerBuilder builder)
        {
            builder.RegisterType<HandledQueries>().AsSelf().InstancePerLifetimeScope();
            builder
                .RegisterAssemblyTypes(ThisAssembly)
                .AsClosedTypesOf(typeof(IQueryHandler<,>))
                .InstancePerLifetimeScope();
        }
    }

    private static IContainer BuildContainer(bool handlersFirst = false)
    {
        var builder = new ContainerBuilder();
        if (handlersFirst)
        {
            builder.RegisterModule<QueryHandlersModule>();
        }

        builder.RegisterModule(new CqrsModule(typeof(AutofacQueryBusTests).Assembly));

        if (!handlersFirst)
        {
            builder.RegisterModule<QueryHandlersModule>();
        }

        return builder.Build();
    }

    [Fact]
    public async Task Returns_the_handler_result_and_passes_the_cancellation_token_through()
    {
        using var container = BuildContainer();
        using var scope = container.BeginLifetimeScope();
        using var cancellation = new CancellationTokenSource();
        var query = new FindProduct("pen", 1);

        var result = await scope.Resolve<IQueryBus>().QueryAsync<FindProduct, string>(query, cancellation.Token);

        Assert.Equal("found pen", result);
        Assert.Equal((query, cancellation.Token), Assert.Single(scope.Resolve<HandledQueries>().Items));
    }

    [Fact]
    public async Task Invalid_query_reports_all_failures_together_and_never_reaches_the_handler()
    {
        using var container = BuildContainer();
        using var scope = container.BeginLifetimeScope();

        var ex = await Assert.ThrowsAsync<ValidationException>(
            () => scope.Resolve<IQueryBus>().QueryAsync<FindProduct, string>(new FindProduct("", 0)));

        Assert.Equal(["Limit", "Name"], ex.Errors.Select(e => e.PropertyName).Order());
        Assert.Empty(scope.Resolve<HandledQueries>().Items);
    }

    [Fact]
    public async Task Query_without_a_validator_is_handled()
    {
        using var container = BuildContainer();
        using var scope = container.BeginLifetimeScope();

        Assert.Equal(42, await scope.Resolve<IQueryBus>().QueryAsync<CountProducts, int>(new CountProducts()));
    }

    [Fact]
    public async Task Null_query_is_rejected()
    {
        using var container = BuildContainer();
        using var scope = container.BeginLifetimeScope();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => scope.Resolve<IQueryBus>().QueryAsync<FindProduct, string>(null!));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Validation_wraps_a_handler_of_another_module_exactly_once(bool handlersFirst)
    {
        using var container = BuildContainer(handlersFirst);
        using var scope = container.BeginLifetimeScope();

        var chain = CqrsModuleIdempotencyTests.Chain(scope.Resolve<IQueryHandler<FindProduct, string>>());

        Assert.Equal([typeof(ValidationQueryHandlerDecorator<FindProduct, string>), typeof(FindProductHandler)], chain);
    }

    [Fact]
    public void Cqrs_module_does_not_register_query_handlers_itself()
    {
        var builder = new ContainerBuilder();
        builder.RegisterModule(new CqrsModule(typeof(AutofacQueryBusTests).Assembly));
        using var container = builder.Build();

        Assert.True(container.IsRegistered<IQueryBus>());
        Assert.False(container.IsRegistered<IQueryHandler<FindProduct, string>>());
    }
}
