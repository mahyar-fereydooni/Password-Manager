using System.ComponentModel.DataAnnotations.Schema;

namespace PasswordManager.DataAccess.Entities;

[Table("credential_category")]
public sealed class CredentialCategoryEntity
{
    public Guid CredentialId { get; set; }

    public Guid CategoryId { get; set; }

    public CredentialEntity? Credential { get; set; }

    public CategoryEntity? Category { get; set; }
}
