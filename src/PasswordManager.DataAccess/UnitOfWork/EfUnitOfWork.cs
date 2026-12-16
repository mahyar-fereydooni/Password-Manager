using Microsoft.EntityFrameworkCore.Storage;
using PasswordManager.DataAccess.Abstractions;

namespace PasswordManager.DataAccess.UnitOfWork;

public sealed class EfUnitOfWork : IUnitOfWork
{
    private readonly VaultDbContext _dbContext;
    private IDbContextTransaction? _transaction;
    private bool _disposed;

    public EfUnitOfWork(VaultDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public void Begin()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_transaction is not null)
        {
            throw new InvalidOperationException(
                "A transaction is already in progress; commit or roll back before beginning another.");
        }

        _transaction = _dbContext.Database.BeginTransaction();
    }

    public void Commit()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_transaction is null)
        {
            throw new InvalidOperationException(
                "No transaction is in progress; call Begin before Commit.");
        }

        try
        {
            _dbContext.SaveChanges();
            _transaction.Commit();
        }
        catch
        {
            try
            {
                _transaction.Rollback();
            }
            finally
            {
                // A later save could retry changes from the failed transaction.
                _dbContext.ChangeTracker.Clear();
            }
            throw;
        }
        finally
        {
            DisposeTransaction();
        }
    }

    public void Rollback()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_transaction is null)
        {
            return;
        }

        try
        {
            _transaction.Rollback();
        }
        finally
        {
            _dbContext.ChangeTracker.Clear();
            DisposeTransaction();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_transaction is not null)
        {
            _dbContext.ChangeTracker.Clear();
        }
        DisposeTransaction();
        _disposed = true;
    }

    private void DisposeTransaction()
    {
        _transaction?.Dispose();
        _transaction = null;
    }
}
