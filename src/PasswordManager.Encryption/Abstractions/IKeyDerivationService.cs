using PasswordManager.Domain.Encryption;

namespace PasswordManager.Encryption.Abstractions;

/// <summary>
/// Derives a symmetric key from a master password using PBKDF2/HMAC-SHA256
/// and generates cryptographically random salts. Parameters are validated
/// before any derivation or salt generation so tampered/weak values are
/// rejected rather than used.
/// </summary>
public interface IKeyDerivationService
{
    /// <summary>
    /// Derives a key from <paramref name="masterPassword"/> and
    /// <paramref name="salt"/> using the supplied PBKDF2 parameters
    /// (HMAC-SHA256). <paramref name="parameters"/> are validated before use.
    /// </summary>
    /// <param name="masterPassword">The master password characters.</param>
    /// <param name="salt">The per-vault salt.</param>
    /// <param name="parameters">The PBKDF2 parameters to apply.</param>
    /// <returns>A freshly derived key of <c>parameters.KeyLengthBytes</c> bytes.</returns>
    byte[] DeriveKey(ReadOnlySpan<char> masterPassword, byte[] salt, KdfParameters parameters);

    /// <summary>
    /// Generates a cryptographically random salt of
    /// <c>parameters.SaltLengthBytes</c> bytes (at least 16). Parameters are
    /// validated before use.
    /// </summary>
    byte[] GenerateSalt(KdfParameters parameters);

    /// <summary>The service's configured (default) PBKDF2 parameters.</summary>
    KdfParameters Parameters { get; }
}
