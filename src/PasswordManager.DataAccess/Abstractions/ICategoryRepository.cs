using PasswordManager.Domain.Persistence;

namespace PasswordManager.DataAccess.Abstractions;

public interface ICategoryRepository
{
    Guid Insert(Category category);

    bool ExistsByNormalizedName(string normalized);

    void Delete(Guid id);

    IReadOnlyList<Category> List();
}
