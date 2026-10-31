namespace PasswordManager.Domain.Encryption;

/// <summary>
/// Thrown when authenticated decryption (AES-256-GCM) fails its integrity
/// check — i.e. the GCM authentication tag does not match the ciphertext,
/// nonce, and key. A tag mismatch means the stored value was tampered with,
/// corrupted, or decrypted under the wrong key.
/// </summary>
/// <remarks>
/// This is the single, dedicated failure signal for a broken ciphertext. The
/// cipher raises it <b>instead of</b> returning any bytes, so a caller can
/// never observe partial or altered plaintext on an integrity failure
/// (Requirement 7.4). It deliberately carries no plaintext, key, or decrypted
/// fragment, and its message is intentionally generic so a failure leaks
/// nothing about the underlying data.
/// </remarks>
public sealed class IntegrityException : Exception
{
    private const string DefaultMessage =
        "Authenticated decryption failed its integrity check; the data could not be decrypted.";

    /// <summary>Creates the exception with the default, non-leaking message.</summary>
    public IntegrityException()
        : base(DefaultMessage)
    {
    }

    /// <summary>Creates the exception with a custom message.</summary>
    public IntegrityException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Creates the exception wrapping the underlying cryptographic failure.
    /// </summary>
    public IntegrityException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
