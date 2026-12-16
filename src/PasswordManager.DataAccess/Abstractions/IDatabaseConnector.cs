namespace PasswordManager.DataAccess.Abstractions;

public interface IDatabaseConnector
{
    ConnectionHealth Health { get; }

    event EventHandler<ConnectionHealthChangedEventArgs>? ConnectionChanged;

    Task<bool> ConnectAsync(CancellationToken cancellationToken = default, Func<CancellationToken, Task>? initialize = null);

    void ReportConnectionLost(Exception? error = null);
}
