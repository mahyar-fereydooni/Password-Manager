using Microsoft.EntityFrameworkCore.Storage;
using PasswordManager.DataAccess.Abstractions;

namespace PasswordManager.DataAccess.UnitOfWork;

/// <summary>
/// <see cref="IUnitOfWork"/> implemented over the shared <see cref="VaultDbContext"/>.
/// <see cref="Begin"/> opens an EF Core transaction via
/// <c>DbContext.Database.BeginTransaction()</c>; <see cref="Commit"/> flushes the
/// context's tracked changes with <c>SaveChanges</c> and commits; and
/// <see cref="Rollback"/> aborts the transaction. Because every repository is
/// registered against the same scoped <see cref="VaultDbContext"/>, their writes
/// are tracked on that context and participate in the ambient transaction, so the
/// whole operation commits or rolls back as a unit.
/// </summary>
public sealed class EfUnitOfWork : IUnitOfWork
{
    private readonly VaultDbContext _dbContext;
    private IDbContextTransaction? _transaction;
    private bool _disposed;

    public EfUnitOfWork(VaultDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <inheritdoc />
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

    /// <inheritdoc />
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
            // Flush all tracked changes, then commit so the writes land as a unit.
            _dbContext.SaveChanges();
            _transaction.Commit();
        }
        catch
        {
            // On any failure flushing or committing, abort so persisted data is
            // left unchanged, then surface the error to the caller.
            try
            {
                _transaction.Rollback();
            }
            finally
            {
                _dbContext.ChangeTracker.Clear();
            }
            throw;
        }
        finally
        {
            DisposeTransaction();
        }
    }

    /// <inheritdoc />
    public void Rollback()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_transaction is null)
        {
            // Nothing to roll back; treat as a no-op so error-handling paths can
            // call Rollback unconditionally.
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

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        // Abandon any in-flight transaction without committing.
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
