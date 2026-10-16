namespace Framework.Domain.Rules
{
    public static class BusinessRuleGuard
    {
        public static void Check(IBusinessRule rule)
        {
            ArgumentNullException.ThrowIfNull(rule);
            if (rule.IsBroken())
            {
                throw new BusinessRuleValidationException(rule);
            }
        }
    }
}
