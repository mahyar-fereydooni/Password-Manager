using System.Security.Cryptography;
using System.Text;
using PasswordManager.Application.Abstractions;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Persistence;
using PasswordManager.Domain.Encryption;
using PasswordManager.Encryption.Abstractions;
namespace PasswordManager.Application;
public sealed class MasterPasswordService(SessionService session, IVaultConfigRepository repository,
    IUnitOfWork unitOfWork, IKeyDerivationService kdf, IFieldCipher cipher,
    ICredentialRepository credentials, IMasterKeyHolder holder) : IMasterPasswordService
{
    internal static readonly byte[] VerificationPlaintext = Encoding.UTF8.GetBytes("PasswordManager vault verification v1");

    public ChangeResult Change(ReadOnlySpan<char> current, ReadOnlySpan<char> newPw, ReadOnlySpan<char> confirm)
    {
        if (session.State != VaultState.Unlocked) return new(false, "Unlock the vault before changing the master password.");
        if (newPw.Length is < 12 or > 128) return new(false, "The master password must be 12 to 128 characters.");
        if (!newPw.SequenceEqual(confirm)) return new(false, "The passwords do not match.");
        if (current.IsEmpty || current.Length > 128) return new(false, "The current master password is incorrect.");

        byte[]? candidate = null;
        byte[]? newKey = null;
        bool transactionStarted = false;
        try
        {
            var config = repository.Get() ?? throw new InvalidOperationException("Vault configuration is missing.");
            candidate = kdf.DeriveKey(current, config.Salt, config.KdfParams);
            try
            {
                var verification = cipher.Decrypt(config.VerificationValue, candidate);
                try
                {
                    if (!CryptographicOperations.FixedTimeEquals(verification, VerificationPlaintext))
                        return new(false, "The current master password is incorrect.");
                }
                finally { CryptographicOperations.ZeroMemory(verification); }
            }
            catch (IntegrityException) { return new(false, "The current master password is incorrect."); }

            var parameters = kdf.Parameters;
            var salt = kdf.GenerateSalt(parameters);
            newKey = kdf.DeriveKey(newPw, salt, parameters);
            unitOfWork.Begin();
            transactionStarted = true;
            foreach (var record in credentials.List(null))
            {
                var rotated = record with
                {
                    ServiceName = ReEncrypt(record.ServiceName, candidate, newKey),
                    Username = ReEncrypt(record.Username, candidate, newKey),
                    Password = ReEncrypt(record.Password, candidate, newKey),
                    ServiceAddress = record.ServiceAddress is { } address ? ReEncrypt(address, candidate, newKey) : null
                };
                credentials.UpdateForKeyRotation(rotated, newKey);
            }
            repository.Save(config with
            {
                Salt = salt, KdfParams = parameters,
                VerificationValue = cipher.Encrypt(VerificationPlaintext, newKey),
                FailedAttempts = 0, LockoutUntil = null
            });
            // Connection-loss handling may have wiped the active key while writing.
            if (session.State != VaultState.Unlocked || !holder.HasKey)
                throw new InvalidOperationException("The vault locked during the password change.");
            unitOfWork.Commit();
            transactionStarted = false;
        }
        catch (Exception)
        {
            try { if (transactionStarted) unitOfWork.Rollback(); }
            finally
            {
                if (newKey is not null) CryptographicOperations.ZeroMemory(newKey);
            }
            return new(false, "The master password change did not complete.");
        }
        finally { if (candidate is not null) CryptographicOperations.ZeroMemory(candidate); }

        // Only a committed vault may use the new key. SetKey wipes the old buffer.
        if (session.State != VaultState.Unlocked)
        {
            CryptographicOperations.ZeroMemory(newKey!);
            return new(false, "The password changed, but the vault must be unlocked again.");
        }
        try { holder.SetKey(newKey!); }
        catch
        {
            CryptographicOperations.ZeroMemory(newKey!);
            session.Lock();
            return new(false, "The password changed, but the vault must be unlocked again.");
        }
        return new(true);
    }

    private EncryptedField ReEncrypt(EncryptedField field, byte[] oldKey, byte[] newKey)
    {
        var plaintext = cipher.Decrypt(field, oldKey);
        try { return cipher.Encrypt(plaintext, newKey); }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }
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
