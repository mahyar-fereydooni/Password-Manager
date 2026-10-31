using Microsoft.Extensions.DependencyInjection;
using PasswordManager.Encryption.Abstractions;

namespace PasswordManager.Encryption.DependencyInjection;

/// <summary>
/// Registers the encryption component's services: <see cref="IKeyDerivationService"/>,
/// <see cref="IFieldCipher"/>, and <see cref="IMasterKeyHolder"/>.
/// </summary>
public static class EncryptionServiceCollectionExtensions
{
    public static IServiceCollection AddEncryption(this IServiceCollection services)
    {
        services.AddSingleton<IKeyDerivationService, KeyDerivationService>();
        services.AddSingleton<IFieldCipher, FieldCipher>();

        // Singleton: a single in-memory custodian holds the master key for the
        // life of an unlocked session and is wiped on lock/termination.
        services.AddSingleton<IMasterKeyHolder, MasterKeyHolder>();
        return services;
    }
}
