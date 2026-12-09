using PasswordManager.Domain.Persistence;

namespace PasswordManager.DataAccess.Abstractions;

/// <summary>
/// Persists and reads back encrypted credential records over the EF Core
/// <c>VaultDbContext</c>. Every sensitive field crosses this boundary only as an
/// <c>EncryptedField</c> value object, so a raw plaintext string can never reach
/// storage ("no plaintext at rest", Requirement 7.6). Writes are tracked on the
/// shared context and flushed by <see cref="IUnitOfWork"/> inside its ambient
/// transaction; EF generates parameterized SQL (Requirement 7.5).
/// </summary>
public interface ICredentialRepository
{
    /// <summary>
    /// Tracks a new credential for insertion and returns its assigned identity.
    /// </summary>
    /// <param name="record">The credential to insert; its id is database-assigned.</param>
    /// <returns>The identity assigned to the new credential.</returns>
    Guid Insert(CredentialRecord record);

    /// <summary>Reads back a single credential by its identity.</summary>
    /// <param name="id">The credential identity to load.</param>
    /// <returns>The stored, still-encrypted credential record.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no credential has the given id.</exception>
    CredentialRecord Get(Guid id);

    /// <summary>
    /// Lists stored credentials, optionally filtered to those associated with a
    /// category.
    /// </summary>
    /// <param name="categoryId">
    /// When non-<c>null</c>, returns exactly the credentials associated with that
    /// category (empty when none); when <c>null</c>, returns all credentials.
    /// </param>
    /// <returns>The matching credentials, still encrypted.</returns>
    IReadOnlyList<CredentialRecord> List(Guid? categoryId);

    /// <summary>
    /// Tracks updates to an existing credential's encrypted fields.
    /// </summary>
    /// <param name="record">The credential carrying its id and new encrypted field values.</param>
    /// <exception cref="InvalidOperationException">Thrown when no credential has the record's id.</exception>
    void Update(CredentialRecord record);

    /// <summary>
    /// Stages replacement fields authenticated with the new key during password
    /// rotation. Requires an active transaction; does not replace the session key.
    /// </summary>
    void UpdateForKeyRotation(CredentialRecord record, ReadOnlySpan<byte> newKey);

    /// <summary>Removes a credential by its identity.</summary>
    /// <param name="id">The credential identity to delete.</param>
    void Delete(Guid id);

    /// <summary>Adds a category association, or removes all associations when categoryId is null.</summary>
    void AssignCategory(Guid credentialId, Guid? categoryId);
}
