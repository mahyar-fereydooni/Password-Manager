using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.DataAccess.Connectivity;
using PasswordManager.DataAccess.Repositories;
using PasswordManager.DataAccess.Schema;
using PasswordManager.DataAccess.UnitOfWork;
using PasswordManager.Domain.Configuration;

namespace PasswordManager.DataAccess.DependencyInjection;

public static class DataAccessServiceCollectionExtensions
{
    public static IServiceCollection AddDataAccess(this IServiceCollection services)
    {
        services.AddPooledDbContextFactory<VaultDbContext>((sp, options) =>
        {
            var vaultOptions = sp.GetRequiredService<IOptions<VaultOptions>>().Value;
            options.UseNpgsql(vaultOptions.ConnectionString);
            options.AddInterceptors(
                new ConnectionLossInterceptor(() => sp.GetRequiredService<IDatabaseConnector>()),
                new ConnectionOpenFailureInterceptor(() => sp.GetRequiredService<IDatabaseConnector>()));
        });

        services.AddScoped<ISchemaInitializer, EfSchemaInitializer>();
        services.AddScoped<VaultStartup>();

        // All repositories must participate in the same transaction.
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();

        services.AddScoped<ICredentialRepository, CredentialRepository>();
        services.AddScoped<IVaultConfigRepository, VaultConfigRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();

        services.AddSingleton<IDatabaseConnector, EfDatabaseConnector>();

        return services;
    }
}
