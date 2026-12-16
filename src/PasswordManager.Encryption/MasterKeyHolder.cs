using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PasswordManager.Encryption.Abstractions;

namespace PasswordManager.Encryption;

public sealed class MasterKeyHolder : IMasterKeyHolder
{
    public const int KeyLengthBytes = 32;

    private byte[]? _key;
    private GCHandle _pin;
    private bool _disposed;

    public bool HasKey => _key is not null;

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

        Wipe();

        // Moving the buffer could leave a copy that Wipe cannot reach.
        _key = key;
        _pin = GCHandle.Alloc(key, GCHandleType.Pinned);
    }

    public byte[] UseKey()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _key ?? throw new InvalidOperationException(
            "No master key is currently held; the vault must be unlocked first.");
    }

    public void Wipe()
    {
        if (_key is null)
        {
            return;
        }

        CryptographicOperations.ZeroMemory(_key);

        if (_pin.IsAllocated)
        {
            _pin.Free();
        }

        _key = null;
    }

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
