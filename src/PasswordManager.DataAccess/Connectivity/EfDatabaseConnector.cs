using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Configuration;
using PasswordManager.Domain.Time;

namespace PasswordManager.DataAccess.Connectivity;

/// <summary>
/// <see cref="IDatabaseConnector"/> over EF Core and the official Npgsql
/// provider. Health checks open a connection through EF against a short-lived context obtained from
/// the pooled <see cref="IDbContextFactory{TContext}"/>, so probing connectivity
/// never disturbs the scoped context the repositories and unit of work share.
/// </summary>
/// <remarks>
/// <para>
/// The explicit startup policy is the contract: one initial attempt bounded by
/// <see cref="VaultOptions.ConnectBudget"/> (Requirement 9.1), then up to
/// <see cref="VaultOptions.ConnectRetryCount"/> retries at the fixed
/// <see cref="VaultOptions.ConnectRetryInterval"/> (Requirement 9.3). The error
/// surfaces only once every attempt is exhausted (Requirement 9.5). The retry
/// interval is honored through the injected <see cref="IClock"/> rather than a
/// direct <see cref="Task.Delay(TimeSpan)"/>, which keeps the policy
/// deterministically testable (no real waits) — the behavior Property 23
/// verifies.
/// </para>
/// <para>
/// EF Core's <c>EnableRetryOnFailure</c> execution strategy MAY be layered on
/// the context as defense-in-depth against transient faults, but it does not
/// replace this policy; this class owns the "initial attempt + N retries at a
/// fixed interval driven by the clock" contract.
/// </para>
/// </remarks>
public sealed class EfDatabaseConnector : IDatabaseConnector
{
    private readonly IDbContextFactory<VaultDbContext> _contextFactory;
    private readonly IClock _clock;
    private readonly VaultOptions _options;
    private readonly object _healthGate = new();

    public EfDatabaseConnector(
        IDbContextFactory<VaultDbContext> contextFactory,
        IClock clock,
        IOptions<VaultOptions> options)
    {
        _contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    public ConnectionHealth Health { get; private set; } = ConnectionHealth.Disconnected;

    /// <inheritdoc />
    public event EventHandler<ConnectionHealthChangedEventArgs>? ConnectionChanged;

    /// <inheritdoc />
    public async Task<bool> ConnectAsync(CancellationToken cancellationToken = default, Func<CancellationToken, Task>? initialize = null)
    {
        // Total attempts = the initial attempt plus the configured retries.
        var maxRetries = Math.Max(0, _options.ConnectRetryCount);
        var retryInterval = _options.ConnectRetryInterval;
        Exception? lastError = null;

        for (var attempt = 0; attempt <= maxRetries; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            bool connected = false;
            try
            {
                connected = await TryConnectOnceAsync(cancellationToken).ConfigureAwait(false);

                // CanConnect returned false without throwing: treat as a failed
                // attempt and record a generic error to surface if we exhaust.
                lastError = new InvalidOperationException(
                    "The database reported it is not reachable.");
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName && initialize is not null)
            {
                // The server is reachable. Let EF create the missing database and schema.
                connected = true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Honor cancellation of the whole connect sequence.
                throw;
            }
            catch (OperationCanceledException ex)
            {
                lastError = new TimeoutException("The database connection attempt exceeded its time budget.", ex);
            }
            catch (Exception ex)
            {
                // Hold the failure; it is surfaced only after retries run out.
                lastError = ex;
            }

            if (connected)
            {
                if (initialize is not null)
                {
                    try
                    {
                        await initialize(cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        SetHealth(ConnectionHealth.Disconnected, ex, notifyUnchanged: true);
                        throw;
                    }
                }
                SetHealth(ConnectionHealth.Connected, error: null);
                return true;
            }

            // Wait the fixed retry interval before the next attempt, but not
            // after the final attempt. The wait goes through the injected clock
            // so tests advance virtual time without real delay.
            if (attempt < maxRetries)
            {
                await _clock.DelayAsync(retryInterval, cancellationToken).ConfigureAwait(false);
            }
        }

        // Every attempt failed: surface the connection error now, not before.
        SetHealth(ConnectionHealth.Disconnected, lastError, notifyUnchanged: true);
        return false;
    }

    /// <inheritdoc />
    public void ReportConnectionLost(Exception? error = null)
    {
        SetHealth(ConnectionHealth.Disconnected, error);
    }

    /// <summary>
    /// Performs a single health-checked connection attempt bounded by the
    /// connect budget, via EF. Returns whether the database
    /// is reachable; throws on a connection-level failure.
    /// </summary>
    private async Task<bool> TryConnectOnceAsync(CancellationToken cancellationToken)
    {
        // Bound each attempt by the connect budget. The linked token cancels the
        // probe if the budget elapses, surfacing a timeout as a failed attempt.
        using var budgetCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var budget = _options.ConnectBudget;
        if (budget > TimeSpan.Zero)
        {
            budgetCts.CancelAfter(budget);
        }

        await using var context = await _contextFactory
            .CreateDbContextAsync(budgetCts.Token)
            .ConfigureAwait(false);

        // Open explicitly so PostgreSQL's missing-database error is available
        // to the startup path instead of being suppressed by CanConnectAsync.
        await context.Database.OpenConnectionAsync(budgetCts.Token).ConfigureAwait(false);
        return true;
    }

    private void SetHealth(ConnectionHealth health, Exception? error, bool notifyUnchanged = false)
    {
        lock (_healthGate)
        {
            // Collapse redundant transitions: a disconnected->disconnected report
            // (e.g. ReportConnectionLost called twice) raises no new signal.
            if (Health == health && !notifyUnchanged)
            {
                return;
            }

            Health = health;
        }

        ConnectionChanged?.Invoke(this, new ConnectionHealthChangedEventArgs(health, error));
    }
}
