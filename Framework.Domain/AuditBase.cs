namespace Framework.Domain
{
    public class AuditBase : ValueObject
    {
        public int OperatorId { get; private set; }

        public DateTimeOffset CreatedDate { get; private set; }

        public DateTimeOffset? LastModifiedDate { get; private set; }

        private AuditBase(int operatorId)
        {
            this.CreatedDate = DateTimeOffset.UtcNow;
            this.OperatorId = operatorId;
        }

        private AuditBase()
        {
            this.CreatedDate = DateTimeOffset.UtcNow;
        }

        private AuditBase(DateTimeOffset createdDate, int operatorId)
        {
            this.CreatedDate = createdDate;
            this.LastModifiedDate = DateTimeOffset.UtcNow;
            this.OperatorId = operatorId;
        }

        public static AuditBase Create(int operatorId)
        {
            return new AuditBase(operatorId);
        }

        public AuditBase SetModifiedDateAndSLog()
        {
            return new AuditBase(CreatedDate, OperatorId);
        }

        protected override IEnumerable<object> GetAtomicValues()
        {
            return Array.Empty<object>();
        }
    }
}
