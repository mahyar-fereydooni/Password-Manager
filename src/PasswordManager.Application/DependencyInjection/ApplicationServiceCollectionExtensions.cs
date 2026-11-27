using Microsoft.Extensions.DependencyInjection;
using PasswordManager.Application.Abstractions;
namespace PasswordManager.Application.DependencyInjection;
public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<SessionService>();
        services.AddScoped<ISessionService>(sp => sp.GetRequiredService<SessionService>());
        services.AddScoped<IMasterPasswordService, MasterPasswordService>();
        services.AddScoped<ICredentialService, CredentialService>();
        services.AddScoped<ICategoryService, CategoryService>();
        return services;
    }
}
