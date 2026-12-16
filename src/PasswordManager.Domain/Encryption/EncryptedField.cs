namespace PasswordManager.Domain.Encryption;

public readonly record struct EncryptedField(byte[] Nonce, byte[] Ciphertext, byte[] Tag);
