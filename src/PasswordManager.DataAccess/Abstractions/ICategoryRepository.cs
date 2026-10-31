using PasswordManager.Domain.Persistence;

namespace PasswordManager.DataAccess.Abstractions;

/// <summary>
/// Persists categories over the EF Core <c>VaultDbContext</c> with
/// case-insensitive name uniqueness. The normalized name (<c>lower(name)</c>) is
/// stored alongside the display name and backs the unique index, so duplicate
/// names differing only in case are rejected.
/// </summary>
public interface ICategoryRepository
{
    /// <summary>
    /// Tracks a new category for insertion (storing <c>name_normalized =
    /// lower(name)</c>) and returns its assigned identity.
    /// </summary>
    /// <param name="category">The category to insert; its id is database-assigned.</param>
    /// <returns>The identity assigned to the new category.</returns>
    Guid Insert(Category category);

    /// <summary>
    /// Returns whether a category already exists whose normalized name equals the
    /// given value — the application-level case-insensitive duplicate pre-check.
    /// </summary>
    /// <param name="normalized">The normalized (lower-cased) name to look up.</param>
    /// <returns><c>true</c> when a category with that normalized name exists.</returns>
    bool ExistsByNormalizedName(string normalized);

    /// <summary>
    /// Removes a category by its identity. Associated <c>credential_category</c>
    /// rows are removed by the cascade; the credentials themselves are preserved.
    /// </summary>
    /// <param name="id">The category identity to delete.</param>
    void Delete(Guid id);

    /// <summary>Lists all stored categories.</summary>
    /// <returns>The stored categories.</returns>
    IReadOnlyList<Category> List();
}
