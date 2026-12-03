using Framework.Domain.Rules;

namespace Framework.Domain.Tests;

public class BusinessRuleGuardTests
{
    private sealed class StubRule(bool broken) : IBusinessRule
    {
        public string Message => "Order must have at least one line.";

        public bool IsBroken() => broken;
    }

    [Fact]
    public void Broken_rule_throws_with_rule_attached()
    {
        var rule = new StubRule(broken: true);

        var ex = Assert.Throws<BusinessRuleValidationException>(() => BusinessRuleGuard.Check(rule));

        Assert.Same(rule, ex.BrokenRule);
        Assert.Equal(rule.Message, ex.Message);
    }

    [Fact]
    public void Satisfied_rule_does_not_throw()
    {
        BusinessRuleGuard.Check(new StubRule(broken: false));
    }
}
