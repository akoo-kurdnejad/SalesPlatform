using System.Reflection;
using System.Text.RegularExpressions;
using static Framework.ArchitectureTests.FrameworkArchitecture;

namespace Framework.ArchitectureTests;

/// <summary>
/// The shared kernel must not know any bounded context: no type in the framework (public or not, nested included)
/// carries a bounded-context name. The former OrderingApplicationModule (now CqrsModule) is the case this guards.
/// </summary>
public partial class FrameworkNamingTests
{
    /// <summary>The bounded contexts of ADR-0002 (docs/adr/0002-microservices-by-bounded-context.md).</summary>
    [GeneratedRegex("Ordering|Catalog|Inventory|Payment|Basket|Pricing|Fulfillment|Notification|Customer|Identity")]
    private static partial Regex BoundedContextName();

    [Fact]
    public void No_framework_type_carries_a_bounded_context_name()
    {
        var types = FrameworkAssemblies.SelectMany(AllTypes).ToList();
        Assert.NotEmpty(types);

        var violations = Violations(types);

        Assert.True(violations.Count == 0,
            "Framework types named after a bounded context: " + string.Join(", ", violations));
    }

    [Fact]
    public void Self_test_the_naming_rule_detects_bounded_context_names()
    {
        var violations = Violations([typeof(CatalogPriceCache), typeof(Holder.PaymentRetryPolicy), typeof(NeutralType)]);

        Assert.Contains(violations, v => v.Contains(nameof(CatalogPriceCache)));
        Assert.Contains(violations, v => v.Contains(nameof(Holder.PaymentRetryPolicy)));   // nested types count too
        Assert.DoesNotContain(violations, v => v.Contains(nameof(NeutralType)));
    }

    private static List<string> Violations(IEnumerable<Type> types) =>
        types
            .Where(t => !t.Name.StartsWith('<'))   // compiler-generated (closures, async state machines)
            .Where(t => BoundedContextName().IsMatch(t.Name))
            .Select(t => t.FullName ?? t.Name)
            .ToList();

    private static IEnumerable<Type> AllTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();   // public, internal and nested
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.OfType<Type>();
        }
    }

    // ---- self-test fixtures -------------------------------------------------------------------------------------
    private sealed class CatalogPriceCache;

    private static class Holder
    {
        internal sealed class PaymentRetryPolicy;
    }

    private sealed class NeutralType;
}
