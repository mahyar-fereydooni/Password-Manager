using System.Security.Cryptography;
using PasswordManager.Domain.Encryption;
using PasswordManager.Encryption.Abstractions;

namespace PasswordManager.Encryption;

public sealed class KeyDerivationService : IKeyDerivationService
{
    public KdfParameters Parameters { get; } = KdfParameters.Default;

    public byte[] DeriveKey(ReadOnlySpan<char> masterPassword, byte[] salt, KdfParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(salt);

        parameters.Validate();

        if (salt.Length < parameters.SaltLengthBytes)
        {
            throw new ArgumentException(
                $"Salt must be at least {parameters.SaltLengthBytes} bytes.",
                nameof(salt));
        }

        return Rfc2898DeriveBytes.Pbkdf2(
            masterPassword,
            salt,
            parameters.Iterations,
            KdfParameters.HashAlgorithm,
            parameters.KeyLengthBytes);
    }

    public byte[] GenerateSalt(KdfParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        parameters.Validate();

        return RandomNumberGenerator.GetBytes(parameters.SaltLengthBytes);
    }
}
