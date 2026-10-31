namespace PasswordManager.Encryption.Abstractions;

/// <summary>
/// Holds the in-memory 32-byte master key for the life of an unlocked session
/// and wipes it on lock/termination. The key is never persisted; this holder is
/// the sole in-memory custodian of the derived <c>Master_Key</c>.
/// </summary>
/// <remarks>
/// Implementations zero the backing buffer via
/// <see cref="System.Security.Cryptography.CryptographicOperations.ZeroMemory(System.Span{byte})"/>
/// when the key is wiped or the holder is disposed (Requirements 3.2, 3.5, 3.6).
/// Because the key lives in managed memory, implementations pin the buffer to
/// keep the garbage collector from relocating (and thereby leaving stale copies
/// of) the key material; this narrows, but does not fully eliminate, the
/// residual risk of a lingering copy in managed memory.
/// </remarks>
public interface IMasterKeyHolder : IDisposable
{
    /// <summary>
    /// Whether a key is currently held. Becomes <see langword="false"/> after
    /// <see cref="Wipe"/> or disposal.
    /// </summary>
    bool HasKey { get; }

    /// <summary>
    /// Takes ownership of <paramref name="key"/>, making it the held master key.
    /// The caller must not continue to use or zero <paramref name="key"/> after
    /// this call. If a key is already held it is wiped first.
    /// </summary>
    /// <param name="key">The 32-byte (256-bit) derived master key.</param>
    /// <exception cref="System.ArgumentNullException">
    /// Thrown when <paramref name="key"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="System.ArgumentException">
    /// Thrown when <paramref name="key"/> is not exactly 32 bytes.
    /// </exception>
    void SetKey(byte[] key);

    /// <summary>
    /// Returns the live reference to the held key buffer for use in a crypto
    /// call. This is the backing buffer itself, not a copy; callers must not
    /// mutate or retain it beyond the immediate operation.
    /// </summary>
    /// <returns>The held 32-byte master key.</returns>
    /// <exception cref="System.InvalidOperationException">
    /// Thrown when no key is currently held.
    /// </exception>
    byte[] UseKey();

    /// <summary>
    /// Zeroes the held key buffer via
    /// <see cref="System.Security.Cryptography.CryptographicOperations.ZeroMemory(System.Span{byte})"/>
    /// and drops the reference. After this call <see cref="HasKey"/> is
    /// <see langword="false"/>. Safe to call when no key is held.
    /// </summary>
    void Wipe();
}
