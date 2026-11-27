using System.IO;
using System.Windows;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PasswordManager.Application.DependencyInjection;
using PasswordManager.DataAccess.DependencyInjection;
using PasswordManager.DataAccess.Schema;
using PasswordManager.Domain.Configuration;
using PasswordManager.Domain.Time;
using PasswordManager.Encryption.DependencyInjection;

namespace PasswordManager.Presentation;

/// <summary>
/// Interaction logic for App.xaml. Hosts the generic-host DI container that
/// composes every layer. In Milestone 0 the layer registrations are stubs;
/// later milestones fill in the real service/repository/connector bindings.
/// </summary>
public partial class App : System.Windows.Application
{
    private readonly IHost _host;

    public App()
    {
        _host = Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration((context, config) =>
            {
                config.SetBasePath(AppContext.BaseDirectory);
                config.AddJsonFile("appsettings.json", optional: false, reloadOnChange: true);
                config.AddEnvironmentVariables();
            })
            .ConfigureServices((context, services) =>
            {
                ConfigureServices(context.Configuration, services);
            })
            .Build();
    }

    /// <summary>Convenience accessor for the composed service provider.</summary>
    public IServiceProvider Services => _host.Services;

    private static void ConfigureServices(IConfiguration configuration, IServiceCollection services)
    {
        // Configuration: bind the tunable vault settings (connection string,
        // idle timeout, lockout, connect budget, retry count/interval).
        services.Configure<VaultOptions>(configuration.GetSection(VaultOptions.SectionName));

        // Injectable clock so timeouts, lockout, idle, and retry are
        // deterministically testable; default is the system clock.
        services.AddSingleton<IClock, SystemClock>();

        // Layer registrations (stubs in Milestone 0, filled in later).
        services.AddEncryption();
        services.AddDataAccess();
        services.AddApplicationServices();

        // Presentation shell.
        services.AddSingleton<MainWindow>();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        await _host.StartAsync();

        try
        {
            using var scope = _host.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<VaultStartup>().InitializeAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not initialize the vault database: {ex.GetBaseException().Message}",
                "Vault startup failed", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        mainWindow.Show();

        base.OnStartup(e);
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        using (_host)
        {
            await _host.StopAsync(TimeSpan.FromSeconds(5));
        }

        base.OnExit(e);
    }
}
