using System.ComponentModel.DataAnnotations.Schema;

namespace PasswordManager.DataAccess.Entities;

/// <summary>
/// EF Core entity for the <c>category</c> table. Category names are not
/// classified as sensitive credential data, so they are stored in plaintext for
/// lookup and ordering. The 1–50 character length is enforced by a
/// <c>char_length</c> check constraint, and case-insensitive uniqueness by a
/// <c>UNIQUE</c> index on <see cref="NameNormalized"/> — both configured in
/// <see cref="VaultDbContext.OnModelCreating"/>.
/// </summary>
[Table("category")]
public sealed class CategoryEntity
{
    /// <summary>UUID primary key (defaults to <c>gen_random_uuid()</c>).</summary>
    public Guid Id { get; set; }

    /// <summary>The display name (1–50 characters).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The lower-cased form of <see cref="Name"/> used to enforce
    /// case-insensitive uniqueness at the database level.
    /// </summary>
    public string NameNormalized { get; set; } = string.Empty;

    /// <summary>Join rows associating this category with credentials.</summary>
    public ICollection<CredentialCategoryEntity> CredentialCategories { get; set; }
        = new List<CredentialCategoryEntity>();
}
