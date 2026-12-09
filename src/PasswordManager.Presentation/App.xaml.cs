using PasswordManager.Presentation.ViewModels;
using System.Windows;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PasswordManager.Application.DependencyInjection;
using PasswordManager.Application.Abstractions;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Encryption.Abstractions;
using System.Windows.Threading;
using PasswordManager.DataAccess.DependencyInjection;
using PasswordManager.DataAccess.Schema;
using PasswordManager.Domain.Configuration;
using PasswordManager.Domain.Time;
using PasswordManager.Encryption.DependencyInjection;

namespace PasswordManager.Presentation;

/// <summary>
/// Interaction logic for App.xaml. Hosts the generic-host DI container that
/// composes every layer in one vault session scope.
/// </summary>
public partial class App : System.Windows.Application
{
    private readonly IHost _host;
    private IServiceScope? _sessionScope;
    private readonly IMasterKeyHolder _keyHolder;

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

        _keyHolder = _host.Services.GetRequiredService<IMasterKeyHolder>();
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        DispatcherUnhandledException += OnDispatcherUnhandledException;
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

        // The window and the services it uses share a single session scope.
        services.AddSingleton<IUiDispatcher>(_ => new UiDispatcher(Current.Dispatcher));
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddScoped<IConfirmationService, ConfirmationService>();
        services.AddScoped<OperationRunner>();
        services.AddScoped<UnlockViewModel>();
        services.AddScoped<VaultViewModel>();
        services.AddScoped<ChangeMasterPasswordViewModel>();
        services.AddScoped<Func<Task>>(sp => () => sp.GetRequiredService<VaultStartup>().InitializeAsync());
        services.AddScoped<MainViewModel>();
        services.AddScoped<MainWindow>();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        await _host.StartAsync();

        _sessionScope = _host.Services.CreateScope();
        var mainWindow = _sessionScope.ServiceProvider.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;
        mainWindow.Show();
        await _sessionScope.ServiceProvider.GetRequiredService<MainViewModel>().ReconnectCommand.ExecuteAsync(null);

        base.OnStartup(e);
    }

    private void OnProcessExit(object? sender, EventArgs e) => _keyHolder.Wipe();
    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e) => _keyHolder.Wipe();
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e) => _keyHolder.Wipe();

    protected override async void OnExit(ExitEventArgs e)
    {
        _keyHolder.Wipe();
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        _sessionScope?.Dispose();
        using (_host)
        {
            await _host.StopAsync(TimeSpan.FromSeconds(5));
        }

        base.OnExit(e);
    }
}
