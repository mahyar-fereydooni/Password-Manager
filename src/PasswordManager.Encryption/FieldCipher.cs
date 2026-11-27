using System.Security.Cryptography;
using PasswordManager.Domain.Encryption;
using PasswordManager.Encryption.Abstractions;

namespace PasswordManager.Encryption;

/// <summary>
/// AES-256-GCM authenticated field encryption backed entirely by the .NET BCL
/// (<see cref="AesGcm"/> and <see cref="RandomNumberGenerator"/>). Each
/// <see cref="Encrypt"/> call draws a fresh random 96-bit nonce and emits a
/// 128-bit authentication tag; <see cref="Decrypt"/> verifies that tag and
/// raises <see cref="IntegrityException"/> rather than ever handing back
/// partial or altered plaintext.
/// </summary>
/// <remarks>
/// The value type can be constructed by callers, so authentication is required
/// before trusting its contents. This cipher validates key, nonce and tag sizes
/// and authenticates the field during decryption.
/// </remarks>
public sealed class FieldCipher : IFieldCipher
{
    /// <summary>Required AES-256 key length in bytes.</summary>
    public const int KeyLengthBytes = 32;

    /// <summary>AES-GCM nonce length in bytes (96-bit, the standard GCM nonce size).</summary>
    public const int NonceLengthBytes = 12;

    /// <summary>GCM authentication tag length in bytes (128-bit, the maximum).</summary>
    public const int TagLengthBytes = 16;

    /// <inheritdoc />
    public EncryptedField Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> key)
    {
        ValidateKey(key);

        // Fresh random 96-bit nonce per call (Requirement 7.2).
        byte[] nonce = new byte[NonceLengthBytes];
        RandomNumberGenerator.Fill(nonce);

        byte[] ciphertext = new byte[plaintext.Length];
        byte[] tag = new byte[TagLengthBytes];

        using var aesGcm = new AesGcm(key, TagLengthBytes);
        aesGcm.Encrypt(nonce, plaintext, ciphertext, tag);

        return new EncryptedField(nonce, ciphertext, tag);
    }

    /// <inheritdoc />
    public byte[] Decrypt(EncryptedField field, ReadOnlySpan<byte> key)
    {
        ValidateKey(key);
        ValidateField(field);

        byte[] plaintext = new byte[field.Ciphertext.Length];

        try
        {
            using var aesGcm = new AesGcm(key, TagLengthBytes);
            aesGcm.Decrypt(field.Nonce, field.Ciphertext, field.Tag, plaintext);
        }
        catch (Exception ex) when (ex is AuthenticationTagMismatchException or CryptographicException)
        {
            // The tag did not verify: the value was tampered with, corrupted, or
            // the key is wrong. Never return the partially written buffer — zero
            // it and surface the dedicated integrity failure instead (Req 7.4).
            CryptographicOperations.ZeroMemory(plaintext);
            throw new IntegrityException(
                "Authenticated decryption failed its integrity check; the data could not be decrypted.",
                ex);
        }

        return plaintext;
    }

    /// <summary>
    /// Enforces the AES-256 key length. Rejecting any non-32-byte key is part of
    /// the cipher-level bypass guard: a weak or malformed key cannot be used to
    /// produce or read a field.
    /// </summary>
    private static void ValidateKey(ReadOnlySpan<byte> key)
    {
        if (key.Length != KeyLengthBytes)
        {
            throw new ArgumentException(
                $"Key must be exactly {KeyLengthBytes} bytes (256-bit) for AES-256; got {key.Length}.",
                nameof(key));
        }
    }

    /// <summary>
    /// Enforces that a field actually looks like AES-256-GCM output before it is
    /// decrypted: non-null component arrays, a 96-bit nonce, and a 128-bit tag.
    /// This rejects an attempt to feed the cipher a hand-built or unauthenticated
    /// <see cref="EncryptedField"/> (the runtime half of the "no plaintext at
    /// rest" boundary, Requirement 7.6).
    /// </summary>
    private static void ValidateField(EncryptedField field)
    {
        if (field.Nonce is null || field.Ciphertext is null || field.Tag is null)
        {
            throw new ArgumentException(
                "EncryptedField must carry non-null nonce, ciphertext, and tag.",
                nameof(field));
        }

        if (field.Nonce.Length != NonceLengthBytes)
        {
            throw new ArgumentException(
                $"Nonce must be exactly {NonceLengthBytes} bytes (96-bit); got {field.Nonce.Length}.",
                nameof(field));
        }

        if (field.Tag.Length != TagLengthBytes)
        {
            throw new ArgumentException(
                $"Tag must be exactly {TagLengthBytes} bytes (128-bit); got {field.Tag.Length}.",
                nameof(field));
        }
    }
}
