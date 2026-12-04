using Framework.Application.Persistence;

namespace Ordering.DataAccess.Base
{
    public sealed class UnitOfWork : IUnitOfWork
    {
        private readonly OrderingDbContext _dbContext;

        public UnitOfWork(OrderingDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public Task<int> CommitAsync(CancellationToken cancellationToken = default)
        {
            return _dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}
