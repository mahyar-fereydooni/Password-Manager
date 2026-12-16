using PasswordManager.Domain.Encryption;

namespace PasswordManager.Domain.Persistence;

public sealed record VaultConfig(
    byte[] Salt,
    KdfParameters KdfParams,
    EncryptedField VerificationValue,
    int FailedAttempts,
    DateTimeOffset? LockoutUntil);
