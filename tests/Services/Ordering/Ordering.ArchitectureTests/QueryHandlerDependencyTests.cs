using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Fluent.Syntax.Elements.Types.Classes;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using Framework.Application.Queries;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.DataAccess;
using Ordering.DataAccess.Ef.Repositories;
using Ordering.Domain.Models.Orders.Entities;
using Ordering.Domain.Models.Orders.Repository;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Ordering.ArchitectureTests;

/// <summary>
/// SC-001 (ADR-0006): reading never goes through the aggregate. No query handler depends on <see cref="Order"/>,
/// <see cref="OrderItem"/> or <see cref="IOrderRepository"/>, so a read cannot change an order or raise an event.
/// </summary>
public class QueryHandlerDependencyTests
{
    private static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies(
            typeof(Order).Assembly,
            typeof(PlaceOrderCommand).Assembly,
            typeof(OrderingDbContext).Assembly,
            typeof(Program).Assembly,
            typeof(IQueryHandler<,>).Assembly)
        .Build();

    private static readonly IObjectProvider<IType> WriteModel =
        Types().That().Are(typeof(Order), typeof(OrderItem), typeof(IOrderRepository)).As("the write model");

    private static GivenClassesConjunction QueryHandlers() =>
        Classes().That().ImplementInterface(typeof(IQueryHandler<,>));

    private static IArchRule MustNotUseTheWriteModel(GivenClassesConjunction classes) =>
        classes.Should().NotDependOnAny(WriteModel);

    [Fact]
    public void Query_handlers_do_not_depend_on_the_write_model() =>
        MustNotUseTheWriteModel(QueryHandlers()).Check(Architecture);

    [Fact]
    public void There_are_query_handlers_to_check()
    {
        // The framework's decorator implements the interface too, so "not empty" alone would prove nothing.
        var names = QueryHandlers().GetObjects(Architecture).Select(c => c.Name).ToList();

        Assert.Contains("GetOrderByIdQueryHandler", names);
    }

    [Fact]
    public void Rule_detects_a_class_that_uses_the_write_model() =>
        Assert.False(MustNotUseTheWriteModel(Classes().That().Are(typeof(OrderRepository))).HasNoViolations(Architecture));
}
