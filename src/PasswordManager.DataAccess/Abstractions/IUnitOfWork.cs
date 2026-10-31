namespace PasswordManager.DataAccess.Abstractions;

/// <summary>
/// Wraps multi-statement operations (credential writes, master-password change)
/// in a single database transaction so they commit or roll back as a unit. All
/// repositories share the same underlying <c>DbContext</c>, so tracked changes
/// participate in the ambient transaction opened by <see cref="Begin"/>.
/// </summary>
public interface IUnitOfWork : IDisposable
{
    /// <summary>
    /// Opens a new ambient database transaction. Subsequent repository writes are
    /// tracked against the shared context and flushed by <see cref="Commit"/>.
    /// </summary>
    void Begin();

    /// <summary>
    /// Flushes all tracked changes with <c>SaveChanges</c> and commits the
    /// transaction opened by <see cref="Begin"/> as a single unit.
    /// </summary>
    void Commit();

    /// <summary>
    /// Rolls back the ambient transaction, leaving persisted data unchanged.
    /// </summary>
    void Rollback();
}
