using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.DataAccess.Entities;
using PasswordManager.Domain.Persistence;

namespace PasswordManager.DataAccess.Repositories;

/// <summary>
/// <see cref="ICredentialRepository"/> implemented over the shared
/// <see cref="VaultDbContext"/>. All operations use LINQ queries and EF change
/// tracking — EF generates parameterized SQL, so no value is ever interpolated
/// into a raw SQL string (Requirement 7.5). Because sensitive fields cross this
/// boundary only as <c>EncryptedField</c> values mapped to the entity's
/// <c>_ct</c>/<c>_nonce</c>/<c>_tag</c> columns, a plaintext string can never be
/// persisted ("no plaintext at rest", Requirement 7.6).
/// </summary>
/// <remarks>
/// The repository shares the scoped <see cref="VaultDbContext"/> with the unit of
/// work, so its tracked writes participate in the ambient transaction and are
/// flushed by <c>IUnitOfWork.Commit</c>.
/// </remarks>
public sealed class CredentialRepository : ICredentialRepository
{
    private readonly VaultDbContext _dbContext;

    public CredentialRepository(VaultDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <inheritdoc />
    public Guid Insert(CredentialRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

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
