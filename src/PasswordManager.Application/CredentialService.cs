using System.Security.Cryptography;
using System.Text;
using PasswordManager.Application.Abstractions;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Encryption;
using PasswordManager.Domain.Persistence;
using PasswordManager.Encryption.Abstractions;

namespace PasswordManager.Application;

public sealed class CredentialService(
    ICredentialRepository repository, IUnitOfWork unitOfWork, IFieldCipher cipher,
    IMasterKeyHolder keyHolder, ISessionService session) : ICredentialService
{
    public Guid AddCredential(CredentialInput input)
    {
        EnsureUnlocked();
        Validate(input);
        var record = Encrypt(Guid.Empty, input);
        Guid id = Guid.Empty;
        Write(() => id = repository.Insert(record));
        return id;
    }

    public CredentialView GetCredential(Guid id)
    {
        EnsureUnlocked();
        var record = repository.Get(id);
        try
        {
            return new(record.Id, Decrypt(record.ServiceName), Decrypt(record.Username),
                Decrypt(record.Password), record.ServiceAddress is { } address ? Decrypt(address) : null);
        }
        catch (IntegrityException ex)
        {
            throw new InvalidOperationException("The credential could not be decrypted.", ex);
        }
    }

    public IReadOnlyList<CredentialSummary> ListCredentials(Guid? categoryId = null)
    {
        EnsureUnlocked();
        try
        {
            return repository.List(categoryId).Select(record =>
                new CredentialSummary(record.Id, Decrypt(record.ServiceName))).ToList();
        }
        catch (IntegrityException ex)
        {
            throw new InvalidOperationException("A credential could not be decrypted.", ex);
        }
    }

    public void UpdateCredential(Guid id, CredentialInput input)
    {
        EnsureUnlocked();
        Validate(input);
        var record = Encrypt(id, input);
        Write(() => repository.Update(record));
    }

    public void DeleteCredential(Guid id)
    {
        EnsureUnlocked();
        Write(() => repository.Delete(id));
    }

    public void AssignCategory(Guid credentialId, Guid? categoryId)
    {
        EnsureUnlocked();
        Write(() => repository.AssignCategory(credentialId, categoryId));
    }

    private static void Validate(CredentialInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ValidateRequired(input.ServiceName, "Service name", 100);
        ValidateRequired(input.Username, "Username", 255);
        ValidateRequired(input.Password, "Password", 255);
        if (input.ServiceAddress?.Length > 2048)
            throw new ArgumentException("Service address must be at most 2048 characters.", nameof(input.ServiceAddress));
    }

    private static void ValidateRequired(string value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{field} is required.", field);
        if (value.Length > maxLength)
            throw new ArgumentException($"{field} must be at most {maxLength} characters.", field);
    }

    private CredentialRecord Encrypt(Guid id, CredentialInput input) => new(id,
        EncryptField(input.ServiceName), EncryptField(input.Username), EncryptField(input.Password),
        string.IsNullOrEmpty(input.ServiceAddress) ? null : EncryptField(input.ServiceAddress));

    private EncryptedField EncryptField(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        try { return cipher.Encrypt(bytes, keyHolder.UseKey()); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private string Decrypt(EncryptedField field)
    {
        var bytes = cipher.Decrypt(field, keyHolder.UseKey());
        try { return Encoding.UTF8.GetString(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private void EnsureUnlocked()
    {
        if (session.State != VaultState.Unlocked || !keyHolder.HasKey)
            throw new InvalidOperationException("The vault must be unlocked to access credentials.");
    }

    private void Write(Action action)
    {
        unitOfWork.Begin();
        try { action(); unitOfWork.Commit(); }
        catch { unitOfWork.Rollback(); throw; }
    }
}
