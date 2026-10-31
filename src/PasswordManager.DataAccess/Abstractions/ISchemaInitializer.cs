namespace PasswordManager.DataAccess.Abstractions;

/// <summary>
/// Ensures the PostgreSQL schema (tables, constraints, indexes) exists.
/// The implementation runs on application startup and MUST be idempotent:
/// invoking it against an already-initialized database is a safe no-op.
/// </summary>
public interface ISchemaInitializer
{
    /// <summary>
    /// Creates the vault schema if it does not already exist. Safe to call on
    /// every startup; existing tables and data are left untouched.
    /// </summary>
    /// <param name="cancellationToken">Cancels the initialization.</param>
    Task InitializeAsync(CancellationToken cancellationToken = default);
}
