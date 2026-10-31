using PasswordManager.Domain.Encryption;

namespace PasswordManager.Domain.Persistence;

/// <summary>
/// The persistence-facing representation of the single-row vault configuration:
/// the master-password <paramref name="Salt"/>, the <paramref name="KdfParams"/>
/// used to derive the key, the AES-256-GCM verification value proving a candidate
/// password, and the lockout counters. The master password and derived key are
/// <b>never</b> part of this record and are never persisted.
/// </summary>
/// <param name="Salt">The per-vault PBKDF2 salt (<c>>= 16</c> bytes).</param>
/// <param name="KdfParams">
/// The KDF parameters. Validated via <see cref="KdfParameters.Validate"/> before
/// key derivation; never trusted blindly on load.
/// </param>
/// <param name="VerificationValue">
/// The AES-256-GCM encryption of the fixed verification constant under the master
/// key, used to confirm a candidate password without storing it.
/// </param>
/// <param name="FailedAttempts">Consecutive failed unlock attempts.</param>
/// <param name="LockoutUntil">
/// The UTC instant until which the vault stays locked out, or <c>null</c> when not
/// locked out.
/// </param>
public sealed record VaultConfig(
    byte[] Salt,
    KdfParameters KdfParams,
    EncryptedField VerificationValue,
    int FailedAttempts,
    DateTimeOffset? LockoutUntil);
