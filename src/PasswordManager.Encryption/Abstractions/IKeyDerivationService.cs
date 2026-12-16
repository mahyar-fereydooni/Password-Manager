using PasswordManager.Domain.Encryption;

namespace PasswordManager.Encryption.Abstractions;

public interface IKeyDerivationService
{
    byte[] DeriveKey(ReadOnlySpan<char> masterPassword, byte[] salt, KdfParameters parameters);

    byte[] GenerateSalt(KdfParameters parameters);

    KdfParameters Parameters { get; }
}
