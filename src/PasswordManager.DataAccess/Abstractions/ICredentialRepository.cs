using PasswordManager.Domain.Persistence;

namespace PasswordManager.DataAccess.Abstractions;

public interface ICredentialRepository
{
    Guid Insert(CredentialRecord record);

    CredentialRecord Get(Guid id);

    IReadOnlyList<CredentialRecord> List(Guid? categoryId);

    void Update(CredentialRecord record);

    void UpdateForKeyRotation(CredentialRecord record, ReadOnlySpan<byte> newKey);

    void Delete(Guid id);

    void AssignCategory(Guid credentialId, Guid? categoryId);
}
