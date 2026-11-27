using System.Security.Cryptography;
using System.Text;
using PasswordManager.Application.Abstractions;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Persistence;
using PasswordManager.Encryption.Abstractions;
namespace PasswordManager.Application;
public sealed class MasterPasswordService(SessionService session, IVaultConfigRepository repository,
    IUnitOfWork unitOfWork, IKeyDerivationService kdf, IFieldCipher cipher) : IMasterPasswordService
{
    internal static readonly byte[] VerificationPlaintext = Encoding.UTF8.GetBytes("PasswordManager vault verification v1");
    public SetupResult Setup(ReadOnlySpan<char> password, ReadOnlySpan<char> confirm)
    {
        if (session.State != VaultState.NeedsSetup) return new(false, "The vault is not awaiting setup.");
        if (password.Length is < 12 or > 128) return new(false, "The master password must be 12 to 128 characters.");
        if (!password.SequenceEqual(confirm)) return new(false, "The passwords do not match.");
        if (repository.Get() is not null) return new(false, "A master password is already configured.");
        var parameters = kdf.Parameters;
        var salt = kdf.GenerateSalt(parameters);
        var key = kdf.DeriveKey(password, salt, parameters);
        try
        {
            var config = new VaultConfig(salt, parameters, cipher.Encrypt(VerificationPlaintext, key), 0, null);
            unitOfWork.Begin();
            try { repository.Save(config); unitOfWork.Commit(); }
            catch { unitOfWork.Rollback(); throw; }
            var transferredKey = key;
            key = null!;
            session.AcceptSetupKey(transferredKey);
            return new(true);
        }
        finally { if (key is not null) CryptographicOperations.ZeroMemory(key); }
    }
}
