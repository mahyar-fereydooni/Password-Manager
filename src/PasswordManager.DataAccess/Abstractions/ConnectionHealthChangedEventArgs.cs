namespace PasswordManager.DataAccess.Abstractions;

public sealed class ConnectionHealthChangedEventArgs : EventArgs
{
    public ConnectionHealthChangedEventArgs(ConnectionHealth health, Exception? error = null)
    {
        Health = health;
        Error = error;
    }

    public ConnectionHealth Health { get; }

    public Exception? Error { get; }
}
