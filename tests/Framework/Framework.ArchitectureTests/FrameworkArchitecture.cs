using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using Framework.Application.Commands;
using Framework.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Assembly = System.Reflection.Assembly;

namespace Framework.ArchitectureTests;

/// <summary>
/// The assemblies the framework rules are evaluated against. Infrastructure assemblies (Autofac, FluentValidation,
/// EF Core) are loaded explicitly so "does not depend on X" is checked against real types, not vacuously.
/// </summary>
internal static class FrameworkArchitecture
{
    public static readonly Assembly FrameworkDomainAssembly = typeof(AggregateRoot<>).Assembly;
    public static readonly Assembly FrameworkApplicationAssembly = typeof(ICommandBus).Assembly;

    public static readonly Assembly[] FrameworkAssemblies = [FrameworkDomainAssembly, FrameworkApplicationAssembly];

    /// <summary>Every project under src/Services. <see cref="ServicesCoverageTests"/> keeps this list complete.</summary>
    public static readonly Assembly[] ServiceAssemblies =
    [
        typeof(Ordering.Domain.Models.Orders.Entities.Order).Assembly,
        typeof(Ordering.ApplicationService.Features.Orders.Commands.PlaceOrderCommand).Assembly,
        typeof(Ordering.DataAccess.OrderingDbContext).Assembly,
        typeof(Program).Assembly,   // Ordering.WebApi
    ];

    public static readonly Assembly AutofacAssembly = typeof(Autofac.ContainerBuilder).Assembly;
    public static readonly Assembly FluentValidationAssembly = typeof(FluentValidation.IValidator).Assembly;
    public static readonly Assembly EntityFrameworkCoreAssembly = typeof(DbContext).Assembly;

    public static readonly Architecture Loaded = new ArchLoader()
        .LoadAssemblies(
        [
            .. FrameworkAssemblies,
            .. ServiceAssemblies,
            AutofacAssembly,
            FluentValidationAssembly,
            EntityFrameworkCoreAssembly,
        ])
        .Build();

    public static IObjectProvider<IType> TypesIn(string name, params Assembly[] assemblies)
    {
        var predicate = Types().That().ResideInAssembly(assemblies[0]);
        foreach (var assembly in assemblies.Skip(1))
            predicate = predicate.Or().ResideInAssembly(assembly);

        return predicate.As(name);
    }
}
