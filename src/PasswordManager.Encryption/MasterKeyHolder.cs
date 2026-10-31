using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PasswordManager.Encryption.Abstractions;

namespace PasswordManager.Encryption;

/// <summary>
/// In-memory custodian of the 32-byte derived master key for an unlocked
/// session. The key is held in a single managed <see cref="byte"/> buffer that
/// is <b>pinned</b> for its entire lifetime so the garbage collector cannot
/// relocate it and leave a stale copy of the key material behind. On
/// <see cref="Wipe"/> (and on disposal) the buffer is zeroed via
/// <see cref="CryptographicOperations.ZeroMemory(Span{byte})"/> and the pin is
/// released (Requirements 3.2, 3.5, 3.6).
/// </summary>
/// <remarks>
/// <para>
/// Pinning narrows the residual risk called out in the design's "managed key
/// buffer caveat": a pinned buffer is never moved by GC heap compaction, so
/// zeroing the current buffer reliably clears the only copy this type creates.
/// To keep that guarantee meaningful the holder avoids allocating intermediate
/// copies of key material — <see cref="SetKey"/> takes ownership of the caller's
/// array rather than copying it, and <see cref="UseKey"/> hands back the live
/// buffer reference rather than a duplicate. The residual risk of a copy made
/// elsewhere (e.g. before the key reached this holder) is acknowledged and
/// accepted for this threat model.
/// </para>
/// <para>
/// This type is not thread-safe; callers coordinate access through the session
/// lifecycle (a single unlocked session at a time).
/// </para>
/// </remarks>
public sealed class MasterKeyHolder : IMasterKeyHolder
{
    /// <summary>Required AES-256 master key length in bytes.</summary>
    public const int KeyLengthBytes = 32;

    private byte[]? _key;
    private GCHandle _pin;
    private bool _disposed;

    /// <inheritdoc />
    public bool HasKey => _key is not null;

    /// <inheritdoc />
    public void SetKey(byte[] key)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(key);

        if (key.Length != KeyLengthBytes)
        {
            throw new ArgumentException(
                $"Master key must be exactly {KeyLengthBytes} bytes (256-bit); got {key.Length}.",
                nameof(key));
        }

        // Replacing an existing key: wipe the prior material before taking the
        // new buffer so a rotated key never lingers.
        Wipe();

        // Take ownership of the caller's array (no intermediate copy) and pin it
        // so the GC cannot relocate the key material for the buffer's lifetime.
        _key = key;
        _pin = GCHandle.Alloc(key, GCHandleType.Pinned);
    }

    /// <inheritdoc />
    public byte[] UseKey()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _key ?? throw new InvalidOperationException(
            "No master key is currently held; the vault must be unlocked first.");
    }

    /// <inheritdoc />
    public void Wipe()
    {
        if (_key is null)
        {
            // Nothing held. A pin can only exist alongside a key, so there is
            // nothing to release either.
            return;
        }

        // Zero the only copy of the key we hold, then release the pin and drop
        // the reference so HasKey reports false afterward.
        CryptographicOperations.ZeroMemory(_key);

        if (_pin.IsAllocated)
        {
            _pin.Free();
        }

        _key = null;
    }

    /// <summary>
    /// Wipes the held key so that disposal of the holder clears key material
    /// (Requirement 3.5).
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Wipe();
        _disposed = true;
    }
}
