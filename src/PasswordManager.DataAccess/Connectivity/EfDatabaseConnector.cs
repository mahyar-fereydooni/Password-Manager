using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Configuration;
using PasswordManager.Domain.Time;

namespace PasswordManager.DataAccess.Connectivity;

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

    public ConnectionHealth Health { get; private set; } = ConnectionHealth.Disconnected;

    public event EventHandler<ConnectionHealthChangedEventArgs>? ConnectionChanged;

    public async Task<bool> ConnectAsync(CancellationToken cancellationToken = default, Func<CancellationToken, Task>? initialize = null)
    {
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

                lastError = new InvalidOperationException(
                    "The database reported it is not reachable.");
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName && initialize is not null)
            {
                // The initializer can create a missing database.
                connected = true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException ex)
            {
                lastError = new TimeoutException("The database connection attempt exceeded its time budget.", ex);
            }
            catch (Exception ex)
            {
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

            if (attempt < maxRetries)
            {
                await _clock.DelayAsync(retryInterval, cancellationToken).ConfigureAwait(false);
            }
        }

        SetHealth(ConnectionHealth.Disconnected, lastError, notifyUnchanged: true);
        return false;
    }

    public void ReportConnectionLost(Exception? error = null)
    {
        SetHealth(ConnectionHealth.Disconnected, error);
    }

    private async Task<bool> TryConnectOnceAsync(CancellationToken cancellationToken)
    {
        using var budgetCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var budget = _options.ConnectBudget;
        if (budget > TimeSpan.Zero)
        {
            budgetCts.CancelAfter(budget);
        }

        await using var context = await _contextFactory
            .CreateDbContextAsync(budgetCts.Token)
            .ConfigureAwait(false);

        // CanConnectAsync hides the missing-database error needed at startup.
        await context.Database.OpenConnectionAsync(budgetCts.Token).ConfigureAwait(false);
        return true;
    }

    private void SetHealth(ConnectionHealth health, Exception? error, bool notifyUnchanged = false)
    {
        lock (_healthGate)
        {
            if (Health == health && !notifyUnchanged)
            {
                return;
            }

            Health = health;
        }

        ConnectionChanged?.Invoke(this, new ConnectionHealthChangedEventArgs(health, error));
    }
}
