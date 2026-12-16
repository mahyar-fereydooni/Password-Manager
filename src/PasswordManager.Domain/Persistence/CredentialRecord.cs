using PasswordManager.Domain.Encryption;

namespace PasswordManager.Domain.Persistence;

public sealed record CredentialRecord(
    Guid Id,
    EncryptedField ServiceName,
    EncryptedField Username,
    EncryptedField Password,
    EncryptedField? ServiceAddress);
