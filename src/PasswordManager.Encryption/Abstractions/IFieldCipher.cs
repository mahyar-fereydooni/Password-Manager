using PasswordManager.Domain.Encryption;

namespace PasswordManager.Encryption.Abstractions;

/// <summary>
/// Authenticated encryption (AES-256-GCM) for individual credential fields.
/// Every sensitive field crosses this boundary before reaching a repository,
/// so no plaintext is ever persisted ("no plaintext at rest", Requirement 7.6).
/// </summary>
public interface IFieldCipher
{
    /// <summary>
    /// Encrypts <paramref name="plaintext"/> under the supplied 256-bit
    /// <paramref name="key"/>, drawing a fresh random 96-bit nonce from
    /// <see cref="System.Security.Cryptography.RandomNumberGenerator"/> on every
    /// call (Requirement 7.2) and producing a 128-bit GCM authentication tag.
    /// </summary>
    /// <param name="plaintext">The field bytes to protect.</param>
    /// <param name="key">The 32-byte (256-bit) AES key. Any other length is rejected.</param>
    /// <returns>
    /// An <see cref="EncryptedField"/> carrying the fresh nonce, ciphertext, and tag.
    /// </returns>
    /// <exception cref="System.ArgumentException">
    /// Thrown when <paramref name="key"/> is not exactly 32 bytes.
    /// </exception>
    EncryptedField Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> key);

    /// <summary>
    /// Authenticated-decrypts <paramref name="field"/> under the supplied 256-bit
    /// <paramref name="key"/>. Returns the original plaintext only when the GCM
    /// tag check succeeds.
    /// </summary>
    /// <param name="field">The nonce + ciphertext + tag produced by <see cref="Encrypt"/>.</param>
    /// <param name="key">The 32-byte (256-bit) AES key. Any other length is rejected.</param>
    /// <returns>The decrypted field bytes.</returns>
    /// <exception cref="System.ArgumentException">
    /// Thrown when <paramref name="key"/> is not exactly 32 bytes, or when the
    /// field's nonce or tag has an invalid length.
    /// </exception>
    /// <exception cref="IntegrityException">
    /// Thrown when the GCM tag does not match (tampered, corrupted, or wrong
    /// key). No bytes are returned on failure (Requirement 7.4).
    /// </exception>
    byte[] Decrypt(EncryptedField field, ReadOnlySpan<byte> key);
}
