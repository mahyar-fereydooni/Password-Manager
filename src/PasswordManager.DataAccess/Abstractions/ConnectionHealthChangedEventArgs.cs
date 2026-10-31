namespace PasswordManager.DataAccess.Abstractions;

/// <summary>
/// Describes a change in database connectivity raised by
/// <see cref="IDatabaseConnector.ConnectionChanged"/>. Carries the new
/// <see cref="Health"/> and, when a connection attempt or a mid-session loss
/// produced an error, the <see cref="Error"/> that caused it.
/// </summary>
public sealed class ConnectionHealthChangedEventArgs : EventArgs
{
    public ConnectionHealthChangedEventArgs(ConnectionHealth health, Exception? error = null)
    {
        Health = health;
        Error = error;
    }

    /// <summary>The connectivity state after the change.</summary>
    public ConnectionHealth Health { get; }

    /// <summary>
    /// The error that accompanied the change, if any. Populated when a
    /// connection attempt failed after exhausting its retries, or when a
    /// mid-session connection loss was reported; otherwise <see langword="null"/>.
    /// </summary>
    public Exception? Error { get; }
}
