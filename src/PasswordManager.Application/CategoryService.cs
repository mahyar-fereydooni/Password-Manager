using Microsoft.EntityFrameworkCore;
using Npgsql;
using PasswordManager.Application.Abstractions;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Persistence;

namespace PasswordManager.Application;

public sealed class CategoryService(ICategoryRepository repository, IUnitOfWork unitOfWork, ISessionService session) : ICategoryService
{
    public Guid CreateCategory(string name)
    {
        EnsureUnlocked();
        if (string.IsNullOrEmpty(name) || name.Length > 50)
            throw new ArgumentException("Category name must be between 1 and 50 characters.", nameof(name));

        if (repository.ExistsByNormalizedName(name.ToLowerInvariant()))
            throw DuplicateName();

        unitOfWork.Begin();
        try
        {
            var id = repository.Insert(new Category(Guid.Empty, name));
            unitOfWork.Commit();
            return id;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "uq_category_name" })
        {
            unitOfWork.Rollback();
            throw DuplicateName();
        }
        catch
        {
            unitOfWork.Rollback();
            throw;
        }
    }

    public void DeleteCategory(Guid id)
    {
        EnsureUnlocked();
        unitOfWork.Begin();
        try { repository.Delete(id); unitOfWork.Commit(); }
        catch { unitOfWork.Rollback(); throw; }
    }

    public IReadOnlyList<Category> ListCategories()
    {
        EnsureUnlocked();
        return repository.List();
    }

    private void EnsureUnlocked()
    {
        if (session.State != VaultState.Unlocked)
            throw new InvalidOperationException("The vault must be unlocked to access categories.");
    }

    private static ArgumentException DuplicateName() => new("A category with this name already exists.", "name");
}
