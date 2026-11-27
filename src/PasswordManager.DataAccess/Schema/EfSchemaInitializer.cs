using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess.Abstractions;

namespace PasswordManager.DataAccess.Schema;

/// <summary>
/// Idempotent, EF Core-backed schema initializer. On startup it ensures the
/// vault schema (tables, constraints, indexes) defined by
/// <see cref="VaultDbContext.OnModelCreating"/> exists in the database.
/// </summary>
/// <remarks>
/// This replaces the previous hand-written Npgsql DDL initializer: the schema
/// is now owned by the EF model, so creation goes through EF. If versioned
/// migrations are present, <see cref="DatabaseFacade.MigrateAsync"/> applies any
/// pending ones (and is a no-op when the database is already up to date);
/// otherwise it falls back to <see cref="DatabaseFacade.EnsureCreatedAsync"/>.
/// Either path is safe to call on every startup and leaves existing data
/// untouched.
/// </remarks>
public sealed class EfSchemaInitializer : ISchemaInitializer
{
    private readonly VaultDbContext _dbContext;

    public EfSchemaInitializer(VaultDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        // Prefer applying versioned migrations when the model has them; this is
        // idempotent (no pending migrations => no changes). When no migrations
        // are defined, create the schema directly from the model instead.
        var hasMigrations = _dbContext.Database.GetMigrations().Any();
        if (hasMigrations)
        {
            await _dbContext.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await _dbContext.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
        }

        // EnsureCreated can return without creating anything when unrelated tables
        // already exist. Probe every mapped table and column before reporting ready.
        await _dbContext.VaultConfigs.AsNoTracking().Take(0).ToListAsync(cancellationToken).ConfigureAwait(false);
        await _dbContext.Credentials.AsNoTracking().Take(0).ToListAsync(cancellationToken).ConfigureAwait(false);
        await _dbContext.Categories.AsNoTracking().Take(0).ToListAsync(cancellationToken).ConfigureAwait(false);
        await _dbContext.CredentialCategories.AsNoTracking().Take(0).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
