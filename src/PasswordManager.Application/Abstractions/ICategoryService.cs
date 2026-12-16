namespace PasswordManager.Application.Abstractions;

using PasswordManager.Domain.Persistence;

/// <summary>Manages categories in an unlocked vault.</summary>
public interface ICategoryService
{
    Guid CreateCategory(string name);
    void DeleteCategory(Guid id);
    IReadOnlyList<Category> ListCategories();
}
