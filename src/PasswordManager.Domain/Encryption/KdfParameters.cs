using System.Security.Cryptography;

namespace PasswordManager.Domain.Encryption;

public sealed record KdfParameters(int Iterations, int SaltLengthBytes, int KeyLengthBytes)
{
    public const int MinimumIterations = 600_000;

    public const int MinimumSaltLengthBytes = 16;

    public const int RequiredKeyLengthBytes = 32;

    public static readonly HashAlgorithmName HashAlgorithm = HashAlgorithmName.SHA256;

    public static readonly KdfParameters Default =
        new(Iterations: 600_000, SaltLengthBytes: 16, KeyLengthBytes: 32);

    public HashAlgorithmName HashAlgorithmName => HashAlgorithm;

    public KdfParameters Validate()
    {
        if (Iterations < MinimumIterations)
        {
            throw new ArgumentOutOfRangeException(
                nameof(Iterations),
                Iterations,
                $"PBKDF2 iterations must be at least {MinimumIterations}.");
        }

        if (SaltLengthBytes < MinimumSaltLengthBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(SaltLengthBytes),
                SaltLengthBytes,
                $"Salt length must be at least {MinimumSaltLengthBytes} bytes (128-bit).");
        }

        if (KeyLengthBytes != RequiredKeyLengthBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(KeyLengthBytes),
                KeyLengthBytes,
                $"Key length must be exactly {RequiredKeyLengthBytes} bytes (256-bit) for AES-256.");
        }

        return this;
    }
}
