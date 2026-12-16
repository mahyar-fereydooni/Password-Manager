using PasswordManager.Domain.Persistence;

namespace PasswordManager.DataAccess.Abstractions;

public interface IVaultConfigRepository
{
    VaultConfig? Get();

    void Save(VaultConfig config);
}
