using System.ComponentModel.DataAnnotations.Schema;

namespace PasswordManager.DataAccess.Entities;

[Table("vault_config")]
public sealed class VaultConfigEntity
{
    public int Id { get; set; } = 1;

    public byte[] Salt { get; set; } = [];

    public string KdfParams { get; set; } = string.Empty;

    public byte[] VerifyNonce { get; set; } = [];

    public byte[] VerifyCiphertext { get; set; } = [];

    public byte[] VerifyTag { get; set; } = [];

    public int FailedAttempts { get; set; }

    public DateTimeOffset? LockoutUntil { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
