using PasswordManager.Domain.Persistence;

namespace PasswordManager.DataAccess.Abstractions;

/// <summary>
/// Reads and writes the single-row vault configuration (salt, KDF parameters,
/// verification value, lockout state) over the EF Core <c>VaultDbContext</c>.
/// The master password and derived key are never stored.
/// </summary>
public interface IVaultConfigRepository
{
    /// <summary>
    /// Reads the single vault-configuration row, or <c>null</c> when the vault has
    /// not yet been set up.
    /// </summary>
    /// <returns>The stored configuration, or <c>null</c> when none exists.</returns>
    VaultConfig? Get();

    /// <summary>
    /// Upserts the single vault-configuration row (always id <c>1</c>): inserts it
    /// on first setup, otherwise updates the existing row's salt, KDF parameters,
    /// verification value, and lockout counters.
    /// </summary>
    /// <param name="config">The configuration to persist.</param>
    void Save(VaultConfig config);
}
