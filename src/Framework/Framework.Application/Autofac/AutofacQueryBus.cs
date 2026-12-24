using Autofac;
using Framework.Application.Queries;

namespace Framework.Application.Autofac
{
    /// <summary>
    /// Sends a query to its single <see cref="IQueryHandler{TQuery, TResult}"/>, resolved from the current lifetime scope.
    /// </summary>
    public sealed class AutofacQueryBus : IQueryBus
    {
        private readonly IComponentContext _context;

        public AutofacQueryBus(IComponentContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public Task<TResult> QueryAsync<TQuery, TResult>(TQuery query, CancellationToken cancellationToken = default) where TQuery : IQuery<TResult>
        {
            ArgumentNullException.ThrowIfNull(query);
            var handler = _context.Resolve<IQueryHandler<TQuery, TResult>>();
            return handler.HandleAsync(query, cancellationToken);
        }
    }
}
