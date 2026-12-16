namespace PasswordManager.Application.Abstractions;

using PasswordManager.Domain.Persistence;

public interface ICategoryService
{
    Guid CreateCategory(string name);
    void DeleteCategory(Guid id);
    IReadOnlyList<Category> ListCategories();
}
