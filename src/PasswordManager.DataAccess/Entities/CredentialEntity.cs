using System.ComponentModel.DataAnnotations.Schema;
using PasswordManager.Domain.Encryption;

namespace PasswordManager.DataAccess.Entities;

[Table("credential")]
public sealed class CredentialEntity
{
    public Guid Id { get; set; }

    public byte[] ServiceNameCt { get; set; } = [];

    public byte[] ServiceNameNonce { get; set; } = [];

    public byte[] ServiceNameTag { get; set; } = [];

    public byte[] UsernameCt { get; set; } = [];

    public byte[] UsernameNonce { get; set; } = [];

    public byte[] UsernameTag { get; set; } = [];

    public byte[] PasswordCt { get; set; } = [];

    public byte[] PasswordNonce { get; set; } = [];

    public byte[] PasswordTag { get; set; } = [];

    public byte[]? ServiceAddressCt { get; set; }

    public byte[]? ServiceAddressNonce { get; set; }

    public byte[]? ServiceAddressTag { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<CredentialCategoryEntity> CredentialCategories { get; set; }
        = new List<CredentialCategoryEntity>();

    public EncryptedField GetServiceName() => new(ServiceNameNonce, ServiceNameCt, ServiceNameTag);

    public EncryptedField GetUsername() => new(UsernameNonce, UsernameCt, UsernameTag);

    public EncryptedField GetPassword() => new(PasswordNonce, PasswordCt, PasswordTag);

    public EncryptedField? GetServiceAddress() =>
        ServiceAddressCt is null || ServiceAddressNonce is null || ServiceAddressTag is null
            ? null
            : new EncryptedField(ServiceAddressNonce, ServiceAddressCt, ServiceAddressTag);

    public void SetServiceName(EncryptedField field)
    {
        ServiceNameNonce = field.Nonce;
        ServiceNameCt = field.Ciphertext;
        ServiceNameTag = field.Tag;
    }

    public void SetUsername(EncryptedField field)
    {
        UsernameNonce = field.Nonce;
        UsernameCt = field.Ciphertext;
        UsernameTag = field.Tag;
    }

    public void SetPassword(EncryptedField field)
    {
        PasswordNonce = field.Nonce;
        PasswordCt = field.Ciphertext;
        PasswordTag = field.Tag;
    }

    public void SetServiceAddress(EncryptedField? field)
    {
        if (field is { } f)
        {
            ServiceAddressNonce = f.Nonce;
            ServiceAddressCt = f.Ciphertext;
            ServiceAddressTag = f.Tag;
        }
        else
        {
            ServiceAddressNonce = null;
            ServiceAddressCt = null;
            ServiceAddressTag = null;
        }
    }
}
