using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.DataAccess.Entities;
using PasswordManager.Domain.Encryption;
using PasswordManager.Domain.Persistence;

namespace PasswordManager.DataAccess.Repositories;

/// <summary>
/// <see cref="IVaultConfigRepository"/> implemented over the shared
/// <see cref="VaultDbContext"/>. The <c>vault_config</c> table is pinned to a
/// single row (id <c>1</c>), so <see cref="Save"/> is an upsert: it inserts the
/// row on first setup and otherwise updates the tracked row in place. All access
/// goes through EF (LINQ + change tracking), so EF emits parameterized SQL and
/// never stores the master password or derived key — only the salt, serialized
/// KDF parameters, the AES-256-GCM verification value, and the lockout counters.
/// </summary>
public sealed class VaultConfigRepository : IVaultConfigRepository
{
    /// <summary>The fixed single-row primary key for <c>vault_config</c>.</summary>
    private const int SingleRowId = 1;

    private readonly VaultDbContext _dbContext;

    public VaultConfigRepository(VaultDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <inheritdoc />
    public VaultConfig? Get()
    {
        var entity = _dbContext.VaultConfigs.AsNoTracking().SingleOrDefault(c => c.Id == SingleRowId);
        return entity is null ? null : ToRecord(entity);
    }

    /// <inheritdoc />
    public void Save(VaultConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var entity = _dbContext.VaultConfigs.SingleOrDefault(c => c.Id == SingleRowId);
        if (entity is null)
        {
            // First setup: insert the single row.
            entity = new VaultConfigEntity { Id = SingleRowId };
            ApplyConfig(entity, config);
            _dbContext.VaultConfigs.Add(entity);
        }
        else
        {
            // Subsequent save: update the tracked row in place.
            ApplyConfig(entity, config);
        }
    }

    private static void ApplyConfig(VaultConfigEntity entity, VaultConfig config)
    {
        entity.Salt = config.Salt;
        entity.KdfParams = KdfParamsJson.Serialize(config.KdfParams);
        entity.VerifyNonce = config.VerificationValue.Nonce;
        entity.VerifyCiphertext = config.VerificationValue.Ciphertext;
        entity.VerifyTag = config.VerificationValue.Tag;
        entity.FailedAttempts = config.FailedAttempts;
        entity.LockoutUntil = config.LockoutUntil;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static VaultConfig ToRecord(VaultConfigEntity entity) => new(
        entity.Salt,
        KdfParamsJson.Deserialize(entity.KdfParams),
        new EncryptedField(entity.VerifyNonce, entity.VerifyCiphertext, entity.VerifyTag),
        entity.FailedAttempts,
        entity.LockoutUntil);
}
