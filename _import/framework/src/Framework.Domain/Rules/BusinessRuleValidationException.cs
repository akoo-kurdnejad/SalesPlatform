using Framework.Domain.Exceptions;

namespace Framework.Domain.Rules
{
    public sealed class BusinessRuleValidationException : DomainException
    {
        public BusinessRuleValidationException(IBusinessRule brokenRule)
            : base(brokenRule.Message)
        {
            BrokenRule = brokenRule;
        }

        public IBusinessRule BrokenRule { get; }
    }
}
