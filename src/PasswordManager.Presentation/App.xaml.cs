using PasswordManager.Presentation.ViewModels;
using System.ComponentModel;
using System.Windows;
using PasswordManager.Presentation.Configuration;
using PasswordManager.Presentation.Views;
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

public partial class App : System.Windows.Application
{
    private const string ConnectionStringKey = VaultOptions.SectionName + ":" + nameof(VaultOptions.ConnectionString);
    private IHost? _host;
    private IServiceScope? _sessionScope;
    private IMasterKeyHolder? _keyHolder;

    public IServiceProvider Services => _host?.Services
        ?? throw new InvalidOperationException("The application host has not started.");

    private static void ConfigureServices(IConfiguration configuration, IServiceCollection services)
    {
        services.Configure<VaultOptions>(configuration.GetSection(VaultOptions.SectionName));

        services.AddSingleton<IClock, SystemClock>();

        services.AddEncryption();
        services.AddDataAccess();
        services.AddApplicationServices();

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
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory
        });
        if (!ConfigureConnection(builder.Configuration, e.Args.Contains("--configure-database")))
        {
            Shutdown();
            return;
        }

        ConfigureServices(builder.Configuration, builder.Services);
        _host = builder.Build();
        _keyHolder = Services.GetRequiredService<IMasterKeyHolder>();
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        await _host.StartAsync();

        _sessionScope = Services.CreateScope();
        var mainWindow = _sessionScope.ServiceProvider.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;
        mainWindow.Show();
        await _sessionScope.ServiceProvider.GetRequiredService<MainViewModel>().ReconnectCommand.ExecuteAsync(null);

        base.OnStartup(e);
    }

    private bool ConfigureConnection(ConfigurationManager configuration, bool edit)
    {
        if (!string.IsNullOrWhiteSpace(configuration[ConnectionStringKey]))
        {
            if (edit)
            {
                MessageBox.Show(
                    "This app is using a database connection from its environment or appsettings.json. Update that connection there, or remove it to use Database Setup.",
                    "Password Manager Database Setup", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            return !edit;
        }

        var credential = new VaultConnectionCredential("Password Manager/PostgreSQL");
        string? saved = null;
        string? warning = null;
        try
        {
            saved = credential.Read();
        }
        catch (Win32Exception)
        {
            warning = "Windows Credential Manager could not read the saved connection. Enter the database details to try again.";
        }

        if (edit || string.IsNullOrWhiteSpace(saved))
        {
            // Closing setup would otherwise exit the app.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var setup = new DatabaseSetupWindow(credential, saved, warning);
            if (setup.ShowDialog() != true)
                return false;

            saved = setup.ConnectionString;
            ShutdownMode = ShutdownMode.OnLastWindowClose;
        }

        configuration.AddInMemoryCollection(new Dictionary<string, string?> { [ConnectionStringKey] = saved });
        return true;
    }

    private void OnProcessExit(object? sender, EventArgs e) => _keyHolder?.Wipe();
    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e) => _keyHolder?.Wipe();
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e) => _keyHolder?.Wipe();

    protected override async void OnExit(ExitEventArgs e)
    {
        _keyHolder?.Wipe();
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        _sessionScope?.Dispose();
        if (_host is { } host)
        {
            using (host)
            {
                await host.StopAsync(TimeSpan.FromSeconds(5));
            }
        }

        base.OnExit(e);
    }
}
