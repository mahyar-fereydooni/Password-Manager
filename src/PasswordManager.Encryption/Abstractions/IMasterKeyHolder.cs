namespace PasswordManager.Encryption.Abstractions;

public interface IMasterKeyHolder : IDisposable
{
    bool HasKey { get; }

    // Clearing the supplied buffer would erase the active key.
    void SetKey(byte[] key);

    // Mutating the returned buffer would corrupt the session key.
    byte[] UseKey();

    void Wipe();
}
