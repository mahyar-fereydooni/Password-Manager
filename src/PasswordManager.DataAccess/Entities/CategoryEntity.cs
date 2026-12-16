using System.ComponentModel.DataAnnotations.Schema;

namespace PasswordManager.DataAccess.Entities;

[Table("category")]
public sealed class CategoryEntity
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string NameNormalized { get; set; } = string.Empty;

    public ICollection<CredentialCategoryEntity> CredentialCategories { get; set; }
        = new List<CredentialCategoryEntity>();
}
