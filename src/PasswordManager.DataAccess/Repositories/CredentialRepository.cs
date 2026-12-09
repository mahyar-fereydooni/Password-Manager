using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.DataAccess.Entities;
using PasswordManager.Domain.Persistence;
using PasswordManager.Domain.Encryption;
using PasswordManager.Encryption.Abstractions;
using System.Security.Cryptography;

namespace PasswordManager.DataAccess.Repositories;

/// <summary>
/// <see cref="ICredentialRepository"/> implemented over the shared
/// <see cref="VaultDbContext"/>. All operations use LINQ queries and EF change
/// tracking — EF generates parameterized SQL, so no value is ever interpolated
/// into a raw SQL string (Requirement 7.5). Because sensitive fields cross this
/// boundary only as <c>EncryptedField</c> values mapped to the entity's
/// <c>_ct</c>/<c>_nonce</c>/<c>_tag</c> columns, the repository checks their
/// authentication under the current key before accepting a write.
/// </summary>
/// <remarks>
/// The repository shares the scoped <see cref="VaultDbContext"/> with the unit of
/// work, so its tracked writes participate in the ambient transaction and are
/// flushed by <c>IUnitOfWork.Commit</c>.
/// </remarks>
public sealed class CredentialRepository : ICredentialRepository
{
    private readonly VaultDbContext _dbContext;
    private readonly IFieldCipher _cipher;
    private readonly IMasterKeyHolder _keyHolder;

    public CredentialRepository(VaultDbContext dbContext, IFieldCipher cipher, IMasterKeyHolder keyHolder)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _cipher = cipher ?? throw new ArgumentNullException(nameof(cipher));
        _keyHolder = keyHolder ?? throw new ArgumentNullException(nameof(keyHolder));
    }

    /// <inheritdoc />
    public Guid Insert(CredentialRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        record = ValidateAndCopy(record);

        // Assign the identity client-side (unless the caller already supplied one)
        // so it can be returned immediately: the actual INSERT is deferred to the
        // unit of work's Commit, long after this method returns. Providing an
        // explicit value simply overrides the gen_random_uuid() column default.
        var id = record.Id == Guid.Empty ? Guid.NewGuid() : record.Id;

        var entity = new CredentialEntity { Id = id };
        ApplyEncryptedFields(entity, record);

        _dbContext.Credentials.Add(entity);

        return id;
    }

    /// <inheritdoc />
    public CredentialRecord Get(Guid id)
    {
        var entity = _dbContext.Credentials.AsNoTracking().SingleOrDefault(c => c.Id == id)
            ?? throw new InvalidOperationException($"No credential exists with id '{id}'.");

        return ToRecord(entity);
    }

    /// <inheritdoc />
    public IReadOnlyList<CredentialRecord> List(Guid? categoryId)
    {
        IQueryable<CredentialEntity> query = _dbContext.Credentials.AsNoTracking();

        if (categoryId is { } id)
        {
            // Filter to credentials associated with the category via the join entity.
            query = query.Where(c => c.CredentialCategories.Any(cc => cc.CategoryId == id));
        }

        return query
            .OrderBy(c => c.CreatedAt)
            .AsEnumerable()      // materialize rows before projecting via the entity's helpers
            .Select(ToRecord)
            .ToList();
    }

    /// <inheritdoc />
    public void Update(CredentialRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ApplyUpdate(ValidateAndCopy(record));
    }

    public void UpdateForKeyRotation(CredentialRecord record, ReadOnlySpan<byte> newKey)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (_dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Key rotation requires an active transaction.");
        ApplyUpdate(ValidateAndCopy(record, newKey));
    }

    private void ApplyUpdate(CredentialRecord record)
    {
        var entity = _dbContext.Credentials.SingleOrDefault(c => c.Id == record.Id)
            ?? throw new InvalidOperationException($"No credential exists with id '{record.Id}'.");

        ApplyEncryptedFields(entity, record);
        entity.UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <inheritdoc />
    public void Delete(Guid id)
    {
        var entity = _dbContext.Credentials.SingleOrDefault(c => c.Id == id);
        if (entity is null)
        {
            // Idempotent delete: a missing row is already in the desired state.
            return;
        }

        _dbContext.Credentials.Remove(entity);
    }

    public void AssignCategory(Guid credentialId, Guid? categoryId)
    {
        if (!_dbContext.Credentials.Any(c => c.Id == credentialId))
            throw new InvalidOperationException($"No credential exists with id '{credentialId}'.");

        if (categoryId is not { } id)
        {
            _dbContext.CredentialCategories.RemoveRange(
                _dbContext.CredentialCategories.Where(c => c.CredentialId == credentialId));
            return;
        }

        if (!_dbContext.Categories.Any(c => c.Id == id))
            throw new InvalidOperationException($"No category exists with id '{id}'.");
        if (!_dbContext.CredentialCategories.Any(c => c.CredentialId == credentialId && c.CategoryId == id))
            _dbContext.CredentialCategories.Add(new CredentialCategoryEntity { CredentialId = credentialId, CategoryId = id });
    }

    // Authentication detects malformed or forged values without accepting caller-owned
    // mutable buffers. It cannot prove which implementation produced valid ciphertext,
    // nor protect direct DbContext/SQL access by code outside this repository.
    private CredentialRecord ValidateAndCopy(CredentialRecord record) => ValidateAndCopy(record, _keyHolder.UseKey());

    private CredentialRecord ValidateAndCopy(CredentialRecord record, ReadOnlySpan<byte> key) => record with
    {
        ServiceName = ValidateAndCopy(record.ServiceName, key),
        Username = ValidateAndCopy(record.Username, key),
        Password = ValidateAndCopy(record.Password, key),
        ServiceAddress = record.ServiceAddress is { } address ? ValidateAndCopy(address, key) : null
    };

    private EncryptedField ValidateAndCopy(EncryptedField field, ReadOnlySpan<byte> key)
    {
        if (field.Nonce is null || field.Ciphertext is null || field.Tag is null)
            throw new ArgumentException("Encrypted fields must contain a nonce, ciphertext, and tag.");

        var copy = new EncryptedField((byte[])field.Nonce.Clone(), (byte[])field.Ciphertext.Clone(), (byte[])field.Tag.Clone());
        var plaintext = _cipher.Decrypt(copy, key);
        CryptographicOperations.ZeroMemory(plaintext);
        return copy;
    }

    private static void ApplyEncryptedFields(CredentialEntity entity, CredentialRecord record)
    {
        entity.SetServiceName(record.ServiceName);
        entity.SetUsername(record.Username);
        entity.SetPassword(record.Password);
        entity.SetServiceAddress(record.ServiceAddress);
    }

    private static CredentialRecord ToRecord(CredentialEntity entity) => new(
        entity.Id,
        entity.GetServiceName(),
        entity.GetUsername(),
        entity.GetPassword(),
        entity.GetServiceAddress());
}
