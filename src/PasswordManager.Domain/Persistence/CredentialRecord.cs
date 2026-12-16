using PasswordManager.Domain.Encryption;

namespace PasswordManager.Domain.Persistence;

/// <summary>
/// The persistence-facing representation of a stored credential. Every
/// sensitive field is an <see cref="EncryptedField"/> — AES-256-GCM
/// nonce/ciphertext/tag — never a plaintext string, so the repository boundary
/// accepts typed fields rather than plaintext strings. The repository must verify
/// their authentication before writing. The optional <paramref name="ServiceAddress"/> is
/// all-or-none at the storage layer.
/// </summary>
/// <param name="Id">
/// The credential's identity. <see cref="Guid.Empty"/> signals an unsaved
/// record whose id the database assigns on insert.
/// </param>
/// <param name="ServiceName">The encrypted service name. Required.</param>
/// <param name="Username">The encrypted username. Required.</param>
/// <param name="Password">The encrypted password. Required.</param>
/// <param name="ServiceAddress">The encrypted, optional service address, or <c>null</c>.</param>
public sealed record CredentialRecord(
    Guid Id,
    EncryptedField ServiceName,
    EncryptedField Username,
    EncryptedField Password,
    EncryptedField? ServiceAddress);
