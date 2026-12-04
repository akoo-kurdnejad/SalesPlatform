namespace Framework.Application.Persistence;

/// <summary>
/// Commits all changes made within the current business transaction as one atomic unit.
/// Implemented by the infrastructure layer (e.g. on top of an EF Core DbContext).
/// </summary>
public interface IUnitOfWork
{
    /// <summary>Persists all pending changes atomically.</summary>
    /// <returns>The number of state entries written to the store.</returns>
    Task<int> CommitAsync(CancellationToken cancellationToken = default);
}
