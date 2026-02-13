namespace Framework.Domain
{
    public interface IAuditable
    {
        Guid AuditId { get; }
        EntityStateType Status { get; }
    }
}
