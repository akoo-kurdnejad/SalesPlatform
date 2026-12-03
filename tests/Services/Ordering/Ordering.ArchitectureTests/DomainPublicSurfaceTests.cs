using System.Reflection;
using System.Text.RegularExpressions;
using Ordering.ArchitectureTests.Fixtures.DTOs;
using Ordering.Domain.Models.Orders.Entities;

namespace Ordering.ArchitectureTests;

/// <summary>
/// ADR-0007: DTOs never enter the domain. No type from a "*.DTOs" namespace may appear anywhere in the public
/// surface of a Domain type (constructors, methods, properties, fields, base type, interfaces), including generic
/// arguments and arrays. This also covers a future Ordering.Domain.*.DTOs namespace inside the Domain itself,
/// which the layer dependency rules cannot catch.
/// </summary>
public partial class DomainPublicSurfaceTests
{
    [GeneratedRegex(@"(^|\.)DTOs(\.|$)")]
    private static partial Regex DtoNamespace();

    [Fact]
    public void No_DTO_type_appears_in_the_public_surface_of_Domain_types()
    {
        var domainTypes = typeof(Order).Assembly.GetExportedTypes();
        Assert.NotEmpty(domainTypes);

        var violations = domainTypes.SelectMany(DtoLeaks).ToList();

        Assert.True(violations.Count == 0, "DTO types in the public surface of the Domain:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void Check_detects_a_DTO_in_a_public_signature()
    {
        var violations = DtoLeaks(typeof(LeakyDomainType)).ToList();

        Assert.Contains(violations, v => v.Contains("Method(") && v.Contains(nameof(FakeDto)));
        Assert.Contains(violations, v => v.Contains("Property") && v.Contains(nameof(FakeDto)));
        Assert.Contains(violations, v => v.Contains("Constructor") && v.Contains(nameof(FakeDto)));
        Assert.DoesNotContain(violations, v => v.Contains("Hidden"));   // non-public members are not part of the surface
    }

    private static IEnumerable<string> DtoLeaks(Type type)
    {
        const BindingFlags publicMembers = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        if (type.BaseType is { } baseType && IsOrContainsDto(baseType))
            yield return $"{type.FullName}: base type {baseType}";

        foreach (var iface in type.GetInterfaces().Where(IsOrContainsDto))
            yield return $"{type.FullName}: implements {iface}";

        foreach (var ctor in type.GetConstructors(publicMembers))
            foreach (var p in ctor.GetParameters().Where(p => IsOrContainsDto(p.ParameterType)))
                yield return $"{type.FullName}: Constructor parameter '{p.Name}' is {p.ParameterType}";

        foreach (var method in type.GetMethods(publicMembers).Where(m => !m.IsSpecialName))
        {
            if (IsOrContainsDto(method.ReturnType))
                yield return $"{type.FullName}: Method({method.Name}) returns {method.ReturnType}";

            foreach (var p in method.GetParameters().Where(p => IsOrContainsDto(p.ParameterType)))
                yield return $"{type.FullName}: Method({method.Name}) parameter '{p.Name}' is {p.ParameterType}";
        }

        foreach (var property in type.GetProperties(publicMembers).Where(p => IsOrContainsDto(p.PropertyType)))
            yield return $"{type.FullName}: Property {property.Name} is {property.PropertyType}";

        foreach (var field in type.GetFields(publicMembers).Where(f => IsOrContainsDto(f.FieldType)))
            yield return $"{type.FullName}: Field {field.Name} is {field.FieldType}";
    }

    private static bool IsOrContainsDto(Type type)
    {
        if (type.IsArray || type.IsByRef || type.IsPointer)
            return IsOrContainsDto(type.GetElementType()!);

        if (type.IsGenericParameter)
            return false;

        if (type.Namespace is { } ns && DtoNamespace().IsMatch(ns))
            return true;

        return type.IsGenericType && type.GetGenericArguments().Any(IsOrContainsDto);
    }
}

#pragma warning disable CA1822, IDE0060 // fixture members exist only to be inspected by reflection
public sealed class LeakyDomainType
{
    public LeakyDomainType(FakeDto dto) { }

    public IReadOnlyList<FakeDto> Property { get; } = [];

    public void Method(FakeDto[] dtos) { }

    internal void Hidden(FakeDto dto) { }
}
#pragma warning restore CA1822, IDE0060
