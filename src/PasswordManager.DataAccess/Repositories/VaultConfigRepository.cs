using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.DataAccess.Entities;
using PasswordManager.Domain.Encryption;
using PasswordManager.Domain.Persistence;

namespace PasswordManager.DataAccess.Repositories;

public sealed class VaultConfigRepository : IVaultConfigRepository
{
    private const int SingleRowId = 1;

    private readonly VaultDbContext _dbContext;

    public VaultConfigRepository(VaultDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public VaultConfig? Get()
    {
        var entity = _dbContext.VaultConfigs.AsNoTracking().SingleOrDefault(c => c.Id == SingleRowId);
        return entity is null ? null : ToRecord(entity);
    }

    public void Save(VaultConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var entity = _dbContext.VaultConfigs.SingleOrDefault(c => c.Id == SingleRowId);
        if (entity is null)
        {
            entity = new VaultConfigEntity { Id = SingleRowId };
            ApplyConfig(entity, config);
            _dbContext.VaultConfigs.Add(entity);
        }
        else
        {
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
