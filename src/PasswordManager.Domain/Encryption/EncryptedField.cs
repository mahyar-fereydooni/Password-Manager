namespace PasswordManager.Domain.Encryption;

/// <summary>
/// Opaque value object stored per encrypted credential field. Wraps the
/// AES-256-GCM output: the 96-bit <paramref name="Nonce"/> (IV), the
/// <paramref name="Ciphertext"/>, and the 128-bit authentication
/// <paramref name="Tag"/>. The repository boundary accepts only this type for
/// sensitive fields instead of strings. Its public byte arrays can still contain
/// arbitrary data; callers must authenticate them at the write boundary.
/// </summary>
/// <param name="Nonce">The AES-GCM nonce/IV (96-bit, 12 bytes).</param>
/// <param name="Ciphertext">The encrypted field bytes.</param>
/// <param name="Tag">The GCM authentication tag (128-bit, 16 bytes).</param>
public readonly record struct EncryptedField(byte[] Nonce, byte[] Ciphertext, byte[] Tag);
