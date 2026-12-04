namespace Framework.Domain.ValueObjects
{
    public abstract class Id<TValue> : ValueObject where TValue : notnull
    {
        protected Id(TValue value)
        {
            Value = value;
        }

        public TValue Value { get; }

        protected override IEnumerable<object?> GetEqualityComponents()
        {
            yield return Value;
        }

        public override string ToString()
        {
            return Value.ToString()!;
        }
    }
}
