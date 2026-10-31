using System.Security.Cryptography;

namespace PasswordManager.Domain.Encryption;

/// <summary>
/// PBKDF2/HMAC-SHA256 parameters. Persisted alongside the vault (in the
/// <c>kdf_params</c> column) so the vault stays decryptable even if the
/// application defaults change later.
/// </summary>
/// <remarks>
/// Because the database is the assumed threat surface, parameters read back
/// from storage are <b>not trusted blindly</b>: callers invoke
/// <see cref="Validate"/> before use. Validation is the kdf_params tamper
/// defense — it refuses out-of-range or unrecognized values rather than
/// silently weakening key derivation.
/// </remarks>
/// <param name="Iterations">PBKDF2 iteration count. Must be at least 600000.</param>
/// <param name="SaltLengthBytes">Salt length in bytes. Must be at least 16 (128-bit).</param>
/// <param name="KeyLengthBytes">Derived key length in bytes. Must be exactly 32 (256-bit, for AES-256).</param>
public sealed record KdfParameters(int Iterations, int SaltLengthBytes, int KeyLengthBytes)
{
    /// <summary>Minimum allowed PBKDF2 iteration count (Requirement 7.3).</summary>
    public const int MinimumIterations = 600_000;

    /// <summary>Minimum allowed salt length in bytes (128-bit).</summary>
    public const int MinimumSaltLengthBytes = 16;

    /// <summary>Required derived key length in bytes (256-bit, for AES-256).</summary>
    public const int RequiredKeyLengthBytes = 32;

    /// <summary>
    /// The only recognized PBKDF2 hash algorithm for this vault. Stored/validated
    /// as part of the kdf_params tamper defense so an attacker cannot substitute
    /// a weaker or unknown hash.
    /// </summary>
    public static readonly HashAlgorithmName HashAlgorithm = HashAlgorithmName.SHA256;

    /// <summary>
    /// The application defaults: HMAC-SHA256, 600000 iterations, a 16-byte
    /// (128-bit) salt, and a 32-byte (256-bit) key.
    /// </summary>
    public static readonly KdfParameters Default =
        new(Iterations: 600_000, SaltLengthBytes: 16, KeyLengthBytes: 32);

    /// <summary>
    /// The configured PBKDF2 hash algorithm. Always <see cref="HashAlgorithmName.SHA256"/>;
    /// exposed so loading code can confirm the recognized hash name.
    /// </summary>
    public HashAlgorithmName HashAlgorithmName => HashAlgorithm;

    /// <summary>
    /// Validates these parameters before use, enforcing the security floors.
    /// Rejects anything an attacker could tamper the <c>kdf_params</c> column
    /// into: iterations below the floor, an undersized salt, or a key length
    /// other than 256-bit.
    /// </summary>
    /// <returns>This instance, to allow fluent use (<c>parameters.Validate().Iterations</c>).</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <see cref="Iterations"/> is below <see cref="MinimumIterations"/>,
    /// <see cref="SaltLengthBytes"/> is below <see cref="MinimumSaltLengthBytes"/>, or
    /// <see cref="KeyLengthBytes"/> is not <see cref="RequiredKeyLengthBytes"/>.
    /// </exception>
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
