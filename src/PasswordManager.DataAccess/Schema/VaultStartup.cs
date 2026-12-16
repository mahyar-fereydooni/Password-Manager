using PasswordManager.DataAccess.Abstractions;

namespace PasswordManager.DataAccess.Schema;

public sealed class VaultStartup(IDatabaseConnector connector, ISchemaInitializer schema)
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        Exception? connectionError = null;
        void OnConnectionChanged(object? sender, ConnectionHealthChangedEventArgs args)
        {
            if (args.Health == ConnectionHealth.Disconnected)
                connectionError = args.Error;
        }

        connector.ConnectionChanged += OnConnectionChanged;
        try
        {
            if (!await connector.ConnectAsync(cancellationToken, schema.InitializeAsync).ConfigureAwait(false))
                throw new InvalidOperationException("Could not connect to the vault database.", connectionError);
        }
        finally
        {
            connector.ConnectionChanged -= OnConnectionChanged;
        }
    }
}
