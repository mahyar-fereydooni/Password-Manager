using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.DataAccess.Entities;
using PasswordManager.Domain.Persistence;

namespace PasswordManager.DataAccess.Repositories;

public sealed class CategoryRepository : ICategoryRepository
{
    private readonly VaultDbContext _dbContext;

    public CategoryRepository(VaultDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public Guid Insert(Category category)
    {
        ArgumentNullException.ThrowIfNull(category);

        // The caller needs the ID before the insert runs.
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

    public bool ExistsByNormalizedName(string normalized)
    {
        ArgumentNullException.ThrowIfNull(normalized);
        return _dbContext.Categories.Any(c => c.NameNormalized == normalized);
    }

    public void Delete(Guid id)
    {
        var entity = _dbContext.Categories.SingleOrDefault(c => c.Id == id);
        if (entity is null)
        {
            return;
        }

        _dbContext.Categories.Remove(entity);
    }

    public IReadOnlyList<Category> List() =>
        _dbContext.Categories
            .AsNoTracking()
            .OrderBy(c => c.NameNormalized)
            .Select(c => new Category(c.Id, c.Name))
            .ToList();

    private static string Normalize(string name) => name.ToLowerInvariant();
}
