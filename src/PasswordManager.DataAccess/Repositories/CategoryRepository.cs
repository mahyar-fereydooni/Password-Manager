using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.DataAccess.Entities;
using PasswordManager.Domain.Persistence;

namespace PasswordManager.DataAccess.Repositories;

/// <summary>
/// <see cref="ICategoryRepository"/> implemented over the shared
/// <see cref="VaultDbContext"/> with LINQ and EF change tracking (parameterized
/// SQL, no raw interpolation). Each category stores <c>name_normalized =
/// lower(name)</c> so <see cref="ExistsByNormalizedName"/> and the backing unique
/// index enforce case-insensitive uniqueness (Requirement 6.1, 6.3).
/// </summary>
public sealed class CategoryRepository : ICategoryRepository
{
    private readonly VaultDbContext _dbContext;

    public CategoryRepository(VaultDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <inheritdoc />
    public Guid Insert(Category category)
    {
        ArgumentNullException.ThrowIfNull(category);

        // Assign the identity client-side (unless supplied) so it can be returned
        // before the deferred INSERT; an explicit value overrides the
        // gen_random_uuid() column default.
        var id = category.Id == Guid.Empty ? Guid.NewGuid() : category.Id;

        var entity = new CategoryEntity
        {
            Id = id,
            Name = category.Name,
            NameNormalized = Normalize(category.Name),
        };

        _dbContext.Categories.Add(entity);

        return id;
    }

    /// <inheritdoc />
    public bool ExistsByNormalizedName(string normalized)
    {
        ArgumentNullException.ThrowIfNull(normalized);
        return _dbContext.Categories.Any(c => c.NameNormalized == normalized);
    }

    /// <inheritdoc />
    public void Delete(Guid id)
    {
        var entity = _dbContext.Categories.SingleOrDefault(c => c.Id == id);
        if (entity is null)
        {
            // Idempotent delete: a missing row is already in the desired state.
            return;
        }

        // Associated credential_category rows are removed by the ON DELETE CASCADE
        // configured on the join entity; the credentials themselves are preserved.
        _dbContext.Categories.Remove(entity);
    }

    /// <inheritdoc />
    public IReadOnlyList<Category> List() =>
        _dbContext.Categories
            .AsNoTracking()
            .OrderBy(c => c.NameNormalized)
            .Select(c => new Category(c.Id, c.Name))
            .ToList();

    /// <summary>
    /// Normalizes a display name to its case-insensitive key (<c>lower(name)</c>),
    /// matching the normalization used by <see cref="ExistsByNormalizedName"/>.
    /// </summary>
    private static string Normalize(string name) => name.ToLowerInvariant();
}
