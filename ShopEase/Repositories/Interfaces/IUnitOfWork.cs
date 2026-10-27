namespace ShopEase.Repositories.Interfaces;

public interface IUnitOfWork
{
    Task<IUnitOfWorkTransaction> BeginTransactionAsync();

    Task<int> SaveChangesAsync();
}

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync();

    Task RollbackAsync();
}
