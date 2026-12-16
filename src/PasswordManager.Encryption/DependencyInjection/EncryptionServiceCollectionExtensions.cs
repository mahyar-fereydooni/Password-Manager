using Microsoft.Extensions.DependencyInjection;
using PasswordManager.Encryption.Abstractions;

namespace PasswordManager.Encryption.DependencyInjection;

public static class EncryptionServiceCollectionExtensions
{
    public static IServiceCollection AddEncryption(this IServiceCollection services)
    {
        services.AddSingleton<IKeyDerivationService, KeyDerivationService>();
        services.AddSingleton<IFieldCipher, FieldCipher>();

        services.AddSingleton<IMasterKeyHolder, MasterKeyHolder>();
        return services;
    }
}
