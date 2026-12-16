using System.Security.Cryptography;
using PasswordManager.Domain.Encryption;
using PasswordManager.Encryption.Abstractions;

namespace PasswordManager.Encryption;

/// <summary>
/// PBKDF2/HMAC-SHA256 key derivation backed entirely by the .NET BCL. Uses the
/// static one-shot <see cref="Rfc2898DeriveBytes.Pbkdf2(ReadOnlySpan{char}, ReadOnlySpan{byte}, int, HashAlgorithmName, int)"/>
/// so no intermediate <c>Rfc2898DeriveBytes</c> instance retains the password,
/// and <see cref="RandomNumberGenerator"/> for salt generation.
/// </summary>
public sealed class KeyDerivationService : IKeyDerivationService
{
    /// <inheritdoc />
    public KdfParameters Parameters { get; } = KdfParameters.Default;

    /// <inheritdoc />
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

    /// <inheritdoc />
    public byte[] GenerateSalt(KdfParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        parameters.Validate();

        return RandomNumberGenerator.GetBytes(parameters.SaltLengthBytes);
    }
}
