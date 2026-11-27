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

/// <summary>
/// Registers EF Core persistence and connection-health services.
/// </summary>
public static class DataAccessServiceCollectionExtensions
{
    public static IServiceCollection AddDataAccess(this IServiceCollection services)
    {
        // The factory also registers a scoped context for repositories and the
        // unit of work. Connectivity probes use separate short-lived contexts.
        services.AddPooledDbContextFactory<VaultDbContext>((sp, options) =>
        {
            var vaultOptions = sp.GetRequiredService<IOptions<VaultOptions>>().Value;
            options.UseNpgsql(vaultOptions.ConnectionString);
            options.AddInterceptors(
                new ConnectionLossInterceptor(() => sp.GetRequiredService<IDatabaseConnector>()),
                new ConnectionOpenFailureInterceptor(() => sp.GetRequiredService<IDatabaseConnector>()));
        });

        // Idempotent schema initialization through EF, run on startup (task 7.1).
        services.AddScoped<ISchemaInitializer, EfSchemaInitializer>();
        services.AddScoped<VaultStartup>();

        // Unit of work over the shared VaultDbContext: wraps multi-statement
        // operations in a single EF Core transaction (task 8.1). Scoped so it
        // shares the same DbContext instance as the repositories.
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();

        // Repositories over the shared scoped VaultDbContext (task 8.2). Scoped so
        // they resolve the same DbContext instance as the unit of work and thus
        // participate in its ambient transaction.
        services.AddScoped<ICredentialRepository, CredentialRepository>();
        services.AddScoped<IVaultConfigRepository, VaultConfigRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();

        // Database connector with the connect budget + fixed-interval retry
        // policy and the connection-health signal (task 8.3). Singleton: it
        // owns connection-health state consumed across the session lifetime and
        // raises ConnectionChanged that the session state machine subscribes to.
        services.AddSingleton<IDatabaseConnector, EfDatabaseConnector>();

        return services;
    }
}
