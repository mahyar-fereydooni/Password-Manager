using System.ComponentModel.DataAnnotations.Schema;

namespace PasswordManager.DataAccess.Entities;

/// <summary>
/// EF Core entity for the single-row <c>vault_config</c> table that holds the
/// master-password material: the per-vault salt, the serialized KDF parameters,
/// the authenticated verification value, and the lockout counters.
/// </summary>
/// <remarks>
/// The master password and derived key are <b>never</b> stored. Only the salt,
/// the KDF parameters, and the AES-256-GCM verification value (nonce +
/// ciphertext + tag of a fixed public constant) are persisted. The table is
/// pinned to a single row via a <c>CHECK (id = 1)</c> guard configured in
/// <see cref="VaultDbContext.OnModelCreating"/>.
/// </remarks>
[Table("vault_config")]
public sealed class VaultConfigEntity
{
    /// <summary>
    /// The single-row primary key. Always <c>1</c>; enforced by the
    /// <c>ck_vault_config_single_row</c> check constraint.
    /// </summary>
    public int Id { get; set; } = 1;

    /// <summary>Per-vault PBKDF2 salt (<c>>= 16</c> bytes).</summary>
    public byte[] Salt { get; set; } = [];

    /// <summary>
    /// Serialized <c>KdfParameters</c> JSON, stored in a <c>jsonb</c> column and
    /// validated on load before the key is derived.
    /// </summary>
    public string KdfParams { get; set; } = string.Empty;

    /// <summary>The 12-byte AES-GCM nonce of the verification value.</summary>
    public byte[] VerifyNonce { get; set; } = [];

    /// <summary>The AES-256-GCM ciphertext of the fixed verification constant.</summary>
    public byte[] VerifyCiphertext { get; set; } = [];

    /// <summary>The 16-byte GCM authentication tag of the verification value.</summary>
    public byte[] VerifyTag { get; set; } = [];

    /// <summary>Consecutive failed unlock attempts. Defaults to <c>0</c>.</summary>
    public int FailedAttempts { get; set; }

    /// <summary>
    /// UTC instant until which the vault stays locked out, or <c>null</c> when
    /// not locked out.
    /// </summary>
    public DateTimeOffset? LockoutUntil { get; set; }

    /// <summary>UTC instant of the last update to this row.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}
