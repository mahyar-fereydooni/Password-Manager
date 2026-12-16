using System.Security.Cryptography;
using PasswordManager.Domain.Encryption;
using PasswordManager.Encryption.Abstractions;

namespace PasswordManager.Encryption;

public sealed class FieldCipher : IFieldCipher
{
    public const int KeyLengthBytes = 32;

    public const int NonceLengthBytes = 12;

    public const int TagLengthBytes = 16;

    public EncryptedField Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> key)
    {
        ValidateKey(key);

        byte[] nonce = new byte[NonceLengthBytes];
        RandomNumberGenerator.Fill(nonce);

        byte[] ciphertext = new byte[plaintext.Length];
        byte[] tag = new byte[TagLengthBytes];

        using var aesGcm = new AesGcm(key, TagLengthBytes);
        aesGcm.Encrypt(nonce, plaintext, ciphertext, tag);

        return new EncryptedField(nonce, ciphertext, tag);
    }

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
            CryptographicOperations.ZeroMemory(plaintext);
            throw new IntegrityException(
                "Authenticated decryption failed its integrity check; the data could not be decrypted.",
                ex);
        }

        return plaintext;
    }

    private static void ValidateKey(ReadOnlySpan<byte> key)
    {
        if (key.Length != KeyLengthBytes)
        {
            throw new ArgumentException(
                $"Key must be exactly {KeyLengthBytes} bytes (256-bit) for AES-256; got {key.Length}.",
                nameof(key));
        }
    }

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
