using System.ComponentModel.DataAnnotations.Schema;
using PasswordManager.Domain.Encryption;

namespace PasswordManager.DataAccess.Entities;

/// <summary>
/// EF Core entity for the <c>credential</c> table. Every sensitive field is
/// stored as three <c>bytea</c> columns — ciphertext, nonce, and tag — so
/// <b>no plaintext column exists</b> ("no plaintext at rest"). The optional
/// service address is all-or-none, enforced by the
/// <c>service_address_all_or_none</c> check constraint configured in
/// <see cref="VaultDbContext.OnModelCreating"/>.
/// </summary>
/// <remarks>
/// The per-field <c>_ct</c>/<c>_nonce</c>/<c>_tag</c> triples map one-to-one to
/// the <see cref="EncryptedField"/> value object used across the service and
/// encryption layers; <see cref="GetServiceName"/> and friends convert between
/// the two without ever materializing a plaintext string.
/// </remarks>
[Table("credential")]
public sealed class CredentialEntity
{
    /// <summary>UUID primary key (defaults to <c>gen_random_uuid()</c>).</summary>
    public Guid Id { get; set; }

    /// <summary>Encrypted service-name ciphertext. Required.</summary>
    public byte[] ServiceNameCt { get; set; } = [];

    /// <summary>Encrypted service-name nonce. Required.</summary>
    public byte[] ServiceNameNonce { get; set; } = [];

    /// <summary>Encrypted service-name tag. Required.</summary>
    public byte[] ServiceNameTag { get; set; } = [];

    /// <summary>Encrypted username ciphertext. Required.</summary>
    public byte[] UsernameCt { get; set; } = [];

    /// <summary>Encrypted username nonce. Required.</summary>
    public byte[] UsernameNonce { get; set; } = [];

    /// <summary>Encrypted username tag. Required.</summary>
    public byte[] UsernameTag { get; set; } = [];

    /// <summary>Encrypted password ciphertext. Required.</summary>
    public byte[] PasswordCt { get; set; } = [];

    /// <summary>Encrypted password nonce. Required.</summary>
    public byte[] PasswordNonce { get; set; } = [];

    /// <summary>Encrypted password tag. Required.</summary>
    public byte[] PasswordTag { get; set; } = [];

    /// <summary>Encrypted, optional service-address ciphertext. Null together with its siblings.</summary>
    public byte[]? ServiceAddressCt { get; set; }

    /// <summary>Encrypted, optional service-address nonce. Null together with its siblings.</summary>
    public byte[]? ServiceAddressNonce { get; set; }

    /// <summary>Encrypted, optional service-address tag. Null together with its siblings.</summary>
    public byte[]? ServiceAddressTag { get; set; }

    /// <summary>UTC creation instant (defaults to <c>now()</c>).</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>UTC last-update instant (defaults to <c>now()</c>).</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Join rows associating this credential with categories.</summary>
    public ICollection<CredentialCategoryEntity> CredentialCategories { get; set; }
        = new List<CredentialCategoryEntity>();

    /// <summary>Reconstructs the service-name <see cref="EncryptedField"/>.</summary>
    public EncryptedField GetServiceName() => new(ServiceNameNonce, ServiceNameCt, ServiceNameTag);

    /// <summary>Reconstructs the username <see cref="EncryptedField"/>.</summary>
    public EncryptedField GetUsername() => new(UsernameNonce, UsernameCt, UsernameTag);

    /// <summary>Reconstructs the password <see cref="EncryptedField"/>.</summary>
    public EncryptedField GetPassword() => new(PasswordNonce, PasswordCt, PasswordTag);

    /// <summary>
    /// Reconstructs the optional service-address <see cref="EncryptedField"/>,
    /// or <c>null</c> when no address is stored.
    /// </summary>
    public EncryptedField? GetServiceAddress() =>
        ServiceAddressCt is null || ServiceAddressNonce is null || ServiceAddressTag is null
            ? null
            : new EncryptedField(ServiceAddressNonce, ServiceAddressCt, ServiceAddressTag);

    /// <summary>Writes the service-name triple from an <see cref="EncryptedField"/>.</summary>
    public void SetServiceName(EncryptedField field)
    {
        ServiceNameNonce = field.Nonce;
        ServiceNameCt = field.Ciphertext;
        ServiceNameTag = field.Tag;
    }

    /// <summary>Writes the username triple from an <see cref="EncryptedField"/>.</summary>
    public void SetUsername(EncryptedField field)
    {
        UsernameNonce = field.Nonce;
        UsernameCt = field.Ciphertext;
        UsernameTag = field.Tag;
    }

    /// <summary>Writes the password triple from an <see cref="EncryptedField"/>.</summary>
    public void SetPassword(EncryptedField field)
    {
        PasswordNonce = field.Nonce;
        PasswordCt = field.Ciphertext;
        PasswordTag = field.Tag;
    }

    /// <summary>
    /// Writes the optional service-address triple, clearing all three columns
    /// together when <paramref name="field"/> is <c>null</c>.
    /// </summary>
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
