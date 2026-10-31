using Microsoft.Extensions.DependencyInjection;

namespace PasswordManager.Application.DependencyInjection;

/// <summary>
/// Registers the application/service layer. In Milestone 0 these are stubs:
/// the service interfaces exist (<c>ISessionService</c>,
/// <c>IMasterPasswordService</c>, <c>ICredentialService</c>,
/// <c>ICategoryService</c>) but their implementations are added across
/// Milestones 3-7, at which point the bindings below are filled in.
/// </summary>
public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        // Milestones 3-7 wire the real implementations here, e.g.:
        //   services.AddSingleton<ISessionService, SessionService>();
        //   services.AddSingleton<IMasterPasswordService, MasterPasswordService>();
        //   services.AddScoped<ICredentialService, CredentialService>();
        //   services.AddScoped<ICategoryService, CategoryService>();
        return services;
    }
}
