using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.xUnit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static Framework.ArchitectureTests.FrameworkArchitecture;

namespace Framework.ArchitectureTests;

/// <summary>
/// The framework is the shared kernel of every service (ADR-0012), so it must stay independent of the services and
/// Framework.Domain must stay free of infrastructure. Each rule has a self-test that applies it where the dependency
/// does exist, so a rule cannot pass vacuously.
/// </summary>
public class FrameworkDependencyTests
{
    private static readonly IObjectProvider<IType> Framework =
        TypesIn("Framework", FrameworkAssemblies);

    private static readonly IObjectProvider<IType> FrameworkDomain =
        TypesIn("Framework.Domain", FrameworkDomainAssembly);

    private static readonly IObjectProvider<IType> FrameworkApplication =
        TypesIn("Framework.Application", FrameworkApplicationAssembly);

    private static readonly IObjectProvider<IType> Services =
        TypesIn("src/Services", ServiceAssemblies);

    private static readonly IObjectProvider<IType> Autofac = TypesIn("Autofac", AutofacAssembly);
    private static readonly IObjectProvider<IType> FluentValidation = TypesIn("FluentValidation", FluentValidationAssembly);
    private static readonly IObjectProvider<IType> EntityFrameworkCore = TypesIn("Microsoft.EntityFrameworkCore", EntityFrameworkCoreAssembly);

    private static IArchRule MustNotDependOn(IObjectProvider<IType> layer, IObjectProvider<IType> forbidden) =>
        Types().That().Are(layer).Should().NotDependOnAny(forbidden);

    // ---- Framework → services ----------------------------------------------------------------------------------

    [Fact]
    public void Framework_does_not_depend_on_any_service_project() =>
        MustNotDependOn(Framework, Services).Check(Loaded);

    [Fact]
    public void Self_test_the_services_rule_fires_where_a_service_dependency_exists() =>
        // Ordering.WebApi composes the other Ordering projects, so it does depend on service types.
        Assert.False(MustNotDependOn(TypesIn("Ordering.WebApi", ServiceAssemblies[^1]),
                                     TypesIn("Ordering (without WebApi)", ServiceAssemblies[..^1]))
                     .HasNoViolations(Loaded));

    // ---- Framework.Domain → infrastructure ----------------------------------------------------------------------

    [Fact]
    public void FrameworkDomain_does_not_depend_on_Autofac() =>
        MustNotDependOn(FrameworkDomain, Autofac).Check(Loaded);

    [Fact]
    public void FrameworkDomain_does_not_depend_on_FluentValidation() =>
        MustNotDependOn(FrameworkDomain, FluentValidation).Check(Loaded);

    [Fact]
    public void FrameworkDomain_does_not_depend_on_EntityFrameworkCore() =>
        MustNotDependOn(FrameworkDomain, EntityFrameworkCore).Check(Loaded);

    [Fact]
    public void Self_test_the_infrastructure_rules_fire_where_the_dependency_exists()
    {
        Assert.False(MustNotDependOn(FrameworkApplication, Autofac).HasNoViolations(Loaded));
        Assert.False(MustNotDependOn(FrameworkApplication, FluentValidation).HasNoViolations(Loaded));
        Assert.False(MustNotDependOn(TypesIn("Ordering.DataAccess", ServiceAssemblies[2]), EntityFrameworkCore)
                     .HasNoViolations(Loaded));
    }
}
