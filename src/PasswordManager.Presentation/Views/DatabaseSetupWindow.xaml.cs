using System.ComponentModel;
using System.Globalization;
using System.Windows;
using Npgsql;
using PasswordManager.Presentation.Configuration;

namespace PasswordManager.Presentation.Views;

internal partial class DatabaseSetupWindow : Window
{
    private readonly VaultConnectionCredential _credential;
    private CancellationTokenSource? _connectionTest;

    public DatabaseSetupWindow(VaultConnectionCredential credential, string? savedConnection, string? warning)
    {
        _credential = credential;
        InitializeComponent();
        ErrorMessage.Text = warning ?? "";
        if (savedConnection is not null)
        {
            var settings = new NpgsqlConnectionStringBuilder(savedConnection);
            HostField.Text = settings.Host;
            PortField.Text = settings.Port.ToString(CultureInfo.InvariantCulture);
            DatabaseField.Text = settings.Database;
            UsernameField.Text = settings.Username;
            VerifyCertificate.IsChecked = settings.SslMode == SslMode.VerifyFull;
        }
    }

    public string? ConnectionString { get; private set; }

    protected override void OnClosed(EventArgs e)
    {
        _connectionTest?.Cancel();
        PasswordField.Clear();
        base.OnClosed(e);
    }

    private void FocusHost(object sender, RoutedEventArgs e) => HostField.Focus();

    private async void TestAndContinue(object sender, RoutedEventArgs e)
    {
        ErrorMessage.Text = "";
        var host = HostField.Text.Trim();
        var database = DatabaseField.Text.Trim();
        var username = UsernameField.Text.Trim();

        if (host.Length == 0)
        {
            ShowError("Enter the database host.", HostField);
            return;
        }
        if (!int.TryParse(PortField.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            || port is < 1 or > 65535)
        {
            ShowError("Enter a port from 1 to 65535.", PortField);
            return;
        }
        if (database.Length == 0)
        {
            ShowError("Enter the database name.", DatabaseField);
            return;
        }
        if (username.Length == 0)
        {
            ShowError("Enter the database username.", UsernameField);
            return;
        }
        var password = PasswordField.Password;
        if (password.Length == 0)
        {
            ShowError("Enter the database password.", PasswordField);
            return;
        }

        var settings = new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = port,
            Database = database,
            Username = username,
            Password = password,
            SslMode = VerifyCertificate.IsChecked == true ? SslMode.VerifyFull : SslMode.Prefer
        };
        var connectionString = settings.ConnectionString;
        if (!VaultConnectionCredential.Fits(connectionString))
        {
            ShowError("The connection details are too long to save.");
            return;
        }

        using var test = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        _connectionTest = test;
        Fields.IsEnabled = ContinueButton.IsEnabled = false;
        ContinueButton.Content = "Testing connection…";
        Progress.Visibility = Visibility.Visible;
        try
        {
            settings.Pooling = false;
            settings.Timeout = 10;
            await using (var connection = new NpgsqlConnection(settings.ConnectionString))
            {
                await connection.OpenAsync(test.Token);
            }
            test.Token.ThrowIfCancellationRequested();
            _credential.Write(connectionString);
        }
        catch (PostgresException ex) when (ex.SqlState is "28P01" or "28000")
        {
            ShowError("PostgreSQL rejected the login. Check the username and password.");
            return;
        }
        catch (PostgresException ex) when (ex.SqlState == "3D000")
        {
            ShowError("That database does not exist on the server. Create it or check the database name.");
            return;
        }
        catch (OperationCanceledException)
        {
            ShowError("The connection test timed out. Check the host and port, then try again.");
            return;
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException or ArgumentException)
        {
            ShowError("Could not connect to PostgreSQL. Check the host, port, and server settings.");
            return;
        }
        catch (Win32Exception)
        {
            ShowError("Connected to PostgreSQL, but Windows Credential Manager could not save the connection.");
            return;
        }
        finally
        {
            _connectionTest = null;
            Fields.IsEnabled = ContinueButton.IsEnabled = true;
            ContinueButton.Content = "_Test and continue";
            Progress.Visibility = Visibility.Collapsed;
        }

        ConnectionString = connectionString;
        DialogResult = true;
    }

    private void ShowError(string message, UIElement? field = null)
    {
        ErrorMessage.Text = message;
        field?.Focus();
    }
}
