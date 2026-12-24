using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.DataAccess;
using Ordering.Domain.Models.Orders.Entities;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Ordering.ArchitectureTests;

/// <summary>
/// ADR-0003 (Clean Architecture): dependencies point inwards only.
/// WebApi → DataAccess → ApplicationService → Domain; Domain knows no infrastructure.
/// Each rule has a self-test that applies it where the dependency does exist, so a rule cannot pass vacuously
/// (e.g. because a referenced assembly was not loaded into the architecture).
/// </summary>
public class LayerDependencyTests
{
    private static readonly System.Reflection.Assembly DomainAssembly = typeof(Order).Assembly;
    private static readonly System.Reflection.Assembly ApplicationAssembly = typeof(PlaceOrderCommand).Assembly;
    private static readonly System.Reflection.Assembly DataAccessAssembly = typeof(OrderingDbContext).Assembly;
    private static readonly System.Reflection.Assembly WebApiAssembly = typeof(Program).Assembly;

    // EF Core and the ASP.NET Core HTTP assemblies are loaded too, so "depends on ..." is evaluated against real types.
    private static readonly System.Reflection.Assembly[] AspNetCoreHttpAssemblies =
        [typeof(HttpContext).Assembly, typeof(TypedResults).Assembly];

    private static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies([DomainAssembly, ApplicationAssembly, DataAccessAssembly, WebApiAssembly, typeof(DbContext).Assembly, .. AspNetCoreHttpAssemblies])
        .Build();

    private static readonly IObjectProvider<IType> DomainLayer =
        Types().That().ResideInAssembly(DomainAssembly).As("Domain");

    private static readonly IObjectProvider<IType> ApplicationLayer =
        Types().That().ResideInAssembly(ApplicationAssembly).As("ApplicationService");

    private static readonly IObjectProvider<IType> DataAccessLayer =
        Types().That().ResideInAssembly(DataAccessAssembly).As("DataAccess");

    private static readonly IObjectProvider<IType> WebApiLayer =
        Types().That().ResideInAssembly(WebApiAssembly).As("WebApi");

    private static readonly IObjectProvider<IType> EntityFrameworkCore =
        Types().That().ResideInAssembly(typeof(DbContext).Assembly).As("Microsoft.EntityFrameworkCore");

    private static readonly IObjectProvider<IType> AspNetCoreHttp =
        Types().That().ResideInAssembly(AspNetCoreHttpAssemblies[0], AspNetCoreHttpAssemblies[1..]).As("Microsoft.AspNetCore.Http");

    private static IArchRule MustNotDependOn(IObjectProvider<IType> layer, IObjectProvider<IType> forbidden) =>
        Types().That().Are(layer).Should().NotDependOnAny(forbidden);

    // ---- Domain ------------------------------------------------------------------------------------------------

    [Fact]
    public void Domain_does_not_depend_on_ApplicationService() =>
        MustNotDependOn(DomainLayer, ApplicationLayer).Check(Architecture);

    [Fact]
    public void Domain_does_not_depend_on_DataAccess() =>
        MustNotDependOn(DomainLayer, DataAccessLayer).Check(Architecture);

    [Fact]
    public void Domain_does_not_depend_on_WebApi() =>
        MustNotDependOn(DomainLayer, WebApiLayer).Check(Architecture);

    [Fact]
    public void Domain_does_not_depend_on_EntityFrameworkCore() =>
        MustNotDependOn(DomainLayer, EntityFrameworkCore).Check(Architecture);

    // ---- ApplicationService ------------------------------------------------------------------------------------

    [Fact]
    public void ApplicationService_does_not_depend_on_DataAccess() =>
        MustNotDependOn(ApplicationLayer, DataAccessLayer).Check(Architecture);

    [Fact]
    public void ApplicationService_does_not_depend_on_WebApi() =>
        MustNotDependOn(ApplicationLayer, WebApiLayer).Check(Architecture);

    [Fact]
    public void ApplicationService_does_not_depend_on_EntityFrameworkCore() =>
        MustNotDependOn(ApplicationLayer, EntityFrameworkCore).Check(Architecture);

    [Fact]
    public void ApplicationService_does_not_depend_on_AspNetCore_Http() =>
        MustNotDependOn(ApplicationLayer, AspNetCoreHttp).Check(Architecture);

    // ---- Self-tests: the same rules must fire where the dependency really exists --------------------------------

    [Fact]
    public void Rule_detects_a_real_EntityFrameworkCore_dependency() =>
        Assert.False(MustNotDependOn(DataAccessLayer, EntityFrameworkCore).HasNoViolations(Architecture));

    [Fact]
    public void Rule_detects_a_real_AspNetCore_Http_dependency() =>
        Assert.False(MustNotDependOn(WebApiLayer, AspNetCoreHttp).HasNoViolations(Architecture));

    [Fact]
    public void Rule_detects_a_real_dependency_on_an_inner_layer()
    {
        // Every pair that really depends on each other today. DataAccess uses ApplicationService types again since the
        // query side (ADR-0006): its query handlers take the queries and return the DTOs defined there.
        Assert.False(MustNotDependOn(DataAccessLayer, DomainLayer).HasNoViolations(Architecture));
        Assert.False(MustNotDependOn(DataAccessLayer, ApplicationLayer).HasNoViolations(Architecture));
        Assert.False(MustNotDependOn(ApplicationLayer, DomainLayer).HasNoViolations(Architecture));
        Assert.False(MustNotDependOn(WebApiLayer, ApplicationLayer).HasNoViolations(Architecture));
        Assert.False(MustNotDependOn(WebApiLayer, DataAccessLayer).HasNoViolations(Architecture));
    }
}
