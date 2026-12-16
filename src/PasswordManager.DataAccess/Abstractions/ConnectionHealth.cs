namespace PasswordManager.DataAccess.Abstractions;

/// <summary>
/// The connector's current view of database connectivity. The session state
/// machine consumes this (and the <see cref="IDatabaseConnector.ConnectionChanged"/>
/// signal) to route between its connected and <c>Disconnected</c> states.
/// </summary>
public enum ConnectionHealth
{
    /// <summary>No successful connection has been established, or one was lost.</summary>
    Disconnected = 0,

    /// <summary>A health-checked connection is currently available.</summary>
    Connected = 1,
}
