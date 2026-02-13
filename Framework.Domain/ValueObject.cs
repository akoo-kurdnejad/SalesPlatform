namespace Framework.Domain
{
    public abstract class ValueObject
    {
        protected static bool EqualOperator(ValueObject left, ValueObject right)
        {
            if ((left == null) ^ (right == null))
            {
                return false;
            }

            return left?.Equals(right) ?? true;
        }

        protected static bool NotEqualOperator(ValueObject left, ValueObject right)
        {
            return !EqualOperator(left, right);
        }

        protected abstract IEnumerable<object> GetAtomicValues();

        public override bool Equals(object obj)
        {
            if (obj == null || obj.GetType() != GetType())
            {
                return false;
            }

            ValueObject valueObject = (ValueObject)obj;
            IEnumerator<object> enumerator = GetAtomicValues().GetEnumerator();
            IEnumerator<object> enumerator2 = valueObject.GetAtomicValues().GetEnumerator();
            while (enumerator.MoveNext() && enumerator2.MoveNext())
            {
                if ((enumerator.Current == null) ^ (enumerator2.Current == null))
                {
                    return false;
                }

                if (enumerator.Current != null && !enumerator.Current.Equals(enumerator2.Current))
                {
                    return false;
                }
            }

            return !enumerator.MoveNext() && !enumerator2.MoveNext();
        }

        public override int GetHashCode()
        {
            return (from x in GetAtomicValues()
                    select x?.GetHashCode() ?? 0).Aggregate((int x, int y) => x ^ y);
        }

        public ValueObject GetCopy()
        {
            return MemberwiseClone() as ValueObject;
        }

        protected static void CheckRule(IBusinessRule rule)
        {
            if (rule.IsBroken())
            {
                throw new InvalidDataException(rule.Message);
            }
        }
    }
}
