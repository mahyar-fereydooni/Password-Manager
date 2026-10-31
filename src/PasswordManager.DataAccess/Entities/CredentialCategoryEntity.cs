using System.ComponentModel.DataAnnotations.Schema;

namespace PasswordManager.DataAccess.Entities;

/// <summary>
/// EF Core join entity for the <c>credential_category</c> many-to-many table.
/// Has a composite primary key <c>(credential_id, category_id)</c> and both
/// foreign keys cascade on delete, so removing a category (or credential)
/// removes only the association rows — configured in
/// <see cref="VaultDbContext.OnModelCreating"/>.
/// </summary>
[Table("credential_category")]
public sealed class CredentialCategoryEntity
{
    /// <summary>Foreign key to <c>credential</c>.</summary>
    public Guid CredentialId { get; set; }

    /// <summary>Foreign key to <c>category</c>.</summary>
    public Guid CategoryId { get; set; }

    /// <summary>Navigation to the associated credential.</summary>
    public CredentialEntity? Credential { get; set; }

    /// <summary>Navigation to the associated category.</summary>
    public CategoryEntity? Category { get; set; }
}
