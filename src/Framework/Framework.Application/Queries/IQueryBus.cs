namespace Framework.Application.Queries
{
    public interface IQueryBus
    {
        Task<TResult> QueryAsync<TQuery, TResult>(TQuery query, CancellationToken cancellationToken = default)
            where TQuery : IQuery<TResult>;
    }

}
