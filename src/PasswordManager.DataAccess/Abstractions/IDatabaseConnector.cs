namespace PasswordManager.DataAccess.Abstractions;

/// <summary>
/// Establishes the PostgreSQL connection within a connect budget and retry
/// policy, and exposes a connection-health signal that the session state machine
/// consumes to route between its connected and <c>Disconnected</c> states.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ConnectAsync"/> performs the startup connection policy: an initial
/// health-checked attempt bounded by the configured connect budget, then up to
/// the configured number of retries at a fixed interval driven by the injected
/// clock, surfacing the connection error only after every retry is exhausted
/// (Requirements 9.1, 9.3, 9.5).
/// </para>
/// <para>
/// On success the connector reports <see cref="ConnectionHealth.Connected"/> via
/// <see cref="Health"/> and raises <see cref="ConnectionChanged"/>, which the
/// session uses as the ready-to-unlock signal (Requirement 9.2). A connection
/// lost mid-session is reported through <see cref="ReportConnectionLost"/>,
/// flipping <see cref="Health"/> back to <see cref="ConnectionHealth.Disconnected"/>
/// and raising the same signal so the session can transition to
/// <c>Disconnected</c> (Requirement 9.4).
/// </para>
/// </remarks>
public interface IDatabaseConnector
{
    /// <summary>The connector's current view of database connectivity.</summary>
    ConnectionHealth Health { get; }

    /// <summary>
    /// Raised whenever <see cref="Health"/> changes — on a successful connect, a
    /// failed connect after retries are exhausted, or a mid-session connection
    /// loss. The session state machine subscribes to drive its connected /
    /// <c>Disconnected</c> transitions.
    /// </summary>
    event EventHandler<ConnectionHealthChangedEventArgs>? ConnectionChanged;

    /// <summary>
    /// Attempts to establish and health-check a database connection using the
    /// configured connect budget and retry policy: an initial attempt followed
    /// by up to the configured number of retries at the fixed retry interval,
    /// the interval honored via the injected clock. On success sets
    /// <see cref="Health"/> to <see cref="ConnectionHealth.Connected"/>, raises
    /// <see cref="ConnectionChanged"/>, and returns <see langword="true"/>; when
    /// every attempt fails it leaves <see cref="Health"/> as
    /// <see cref="ConnectionHealth.Disconnected"/>, raises
    /// <see cref="ConnectionChanged"/> carrying the last error, and returns
    /// <see langword="false"/>.
    /// </summary>
    /// <param name="cancellationToken">Cancels the connect sequence.</param>
    /// <param name="initialize">Optional initialization to complete before publishing connected health. Exceptions are reported and propagated.</param>
    /// <returns><see langword="true"/> if a connection was established; otherwise <see langword="false"/>.</returns>
    Task<bool> ConnectAsync(CancellationToken cancellationToken = default, Func<CancellationToken, Task>? initialize = null);

    /// <summary>
    /// Records that the database connection was lost mid-session. Flips
    /// <see cref="Health"/> to <see cref="ConnectionHealth.Disconnected"/> and
    /// raises <see cref="ConnectionChanged"/> with the supplied error (if any) so
    /// the session can surface a connection-lost error and transition to
    /// <c>Disconnected</c>. A no-op when already disconnected.
    /// </summary>
    /// <param name="error">The error that signalled the loss, if available.</param>
    void ReportConnectionLost(Exception? error = null);
}
