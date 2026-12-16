using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess.Abstractions;

namespace PasswordManager.DataAccess.Schema;

public sealed class EfSchemaInitializer : ISchemaInitializer
{
    private readonly VaultDbContext _dbContext;

    public EfSchemaInitializer(VaultDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var hasMigrations = _dbContext.Database.GetMigrations().Any();
        if (hasMigrations)
        {
            await _dbContext.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await _dbContext.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
        }

        // Unrelated tables can cause EnsureCreated to skip the vault schema.
        await _dbContext.VaultConfigs.AsNoTracking().Take(0).ToListAsync(cancellationToken).ConfigureAwait(false);
        await _dbContext.Credentials.AsNoTracking().Take(0).ToListAsync(cancellationToken).ConfigureAwait(false);
        await _dbContext.Categories.AsNoTracking().Take(0).ToListAsync(cancellationToken).ConfigureAwait(false);
        await _dbContext.CredentialCategories.AsNoTracking().Take(0).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
