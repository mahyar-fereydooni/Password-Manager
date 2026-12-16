using PasswordManager.Domain.Encryption;

namespace PasswordManager.Encryption.Abstractions;

public interface IFieldCipher
{
    EncryptedField Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> key);

    byte[] Decrypt(EncryptedField field, ReadOnlySpan<byte> key);
}
