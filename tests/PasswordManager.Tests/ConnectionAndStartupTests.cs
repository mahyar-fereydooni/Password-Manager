using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;
using PasswordManager.DataAccess;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.DataAccess.Connectivity;
using PasswordManager.DataAccess.DependencyInjection;
using PasswordManager.DataAccess.Schema;
using PasswordManager.Domain.Configuration;
using PasswordManager.Domain.Time;
using Npgsql;

namespace PasswordManager.Tests;

public class ConnectionAndStartupTests
{
    [PostgresFact]
    public async Task Startup_creates_a_missing_database_and_initializes_its_schema()
    {
        var adminConnection = Environment.GetEnvironmentVariable("PASSWORD_MANAGER_TEST_DATABASE")!;
        var name = "pm_startup_" + Guid.NewGuid().ToString("N");
        var connection = new NpgsqlConnectionStringBuilder(adminConnection) { Database = name }.ConnectionString;
        try
        {
            var services = new ServiceCollection();
            services.Configure<VaultOptions>(options => { options.ConnectionString = connection; options.ConnectRetryCount = 0; });
            services.AddSingleton<IClock, SystemClock>();
            services.AddDataAccess();
            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();
            await scope.ServiceProvider.GetRequiredService<VaultStartup>().InitializeAsync();
            Assert.True(await scope.ServiceProvider.GetRequiredService<VaultDbContext>().Database.CanConnectAsync());
            Assert.Empty(await scope.ServiceProvider.GetRequiredService<VaultDbContext>().VaultConfigs.ToListAsync());
            await scope.ServiceProvider.GetRequiredService<VaultStartup>().InitializeAsync();
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(adminConnection);
            await admin.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", admin);
            await command.ExecuteNonQueryAsync();
        }
    }
    [Fact]
    public void Data_access_uses_the_same_ef_configuration_for_scoped_and_health_check_contexts()
    {
        var services = new ServiceCollection();
        services.AddOptions();
        services.Configure<VaultOptions>(options => options.ConnectionString = "Host=localhost;Database=vault_test");
        services.AddSingleton<IClock, SystemClock>();
        services.AddDataAccess();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();
        var scopedContext = scope.ServiceProvider.GetRequiredService<VaultDbContext>();
        using var probeContext = provider.GetRequiredService<IDbContextFactory<VaultDbContext>>().CreateDbContext();

        Assert.Same(scopedContext, scope.ServiceProvider.GetRequiredService<VaultDbContext>());
        Assert.NotSame(scopedContext, probeContext);
        Assert.Equal(scopedContext.Database.GetConnectionString(), probeContext.Database.GetConnectionString());
        Assert.IsType<EfDatabaseConnector>(provider.GetRequiredService<IDatabaseConnector>());
    }

    [Fact]
    public async Task Timeouts_are_retried_and_reported_after_exhaustion()
    {
        var factory = new TimeoutFactory();
        var clock = new FakeClock();
        var connector = new EfDatabaseConnector(factory, clock, Options.Create(new VaultOptions
        {
            ConnectBudgetSeconds = 1, ConnectRetryCount = 2, ConnectRetryIntervalSeconds = 4
        }));
        ConnectionHealthChangedEventArgs? notification = null;
        connector.ConnectionChanged += (_, args) => notification = args;

        Assert.False(await connector.ConnectAsync());
        Assert.Equal(3, factory.Attempts);
        Assert.Equal(new[] { TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(4) }, clock.Delays);
        Assert.Equal(ConnectionHealth.Disconnected, notification?.Health);
        Assert.IsType<TimeoutException>(notification?.Error);
    }

    [Fact]
    public async Task Caller_cancellation_stops_retries()
    {
        var factory = new TimeoutFactory();
        var connector = new EfDatabaseConnector(factory, new FakeClock(), Options.Create(new VaultOptions()));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connector.ConnectAsync(cts.Token));
        Assert.Equal(1, factory.Attempts);
    }

    [Fact]
    public async Task Startup_initializes_only_after_connection_and_propagates_failures()
    {
        var connector = new FakeConnector { Success = true };
        var schema = new FakeSchema();
        await new VaultStartup(connector, schema).InitializeAsync();
        Assert.True(schema.Called);

        connector.Success = false;
        schema.Called = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => new VaultStartup(connector, schema).InitializeAsync());
        Assert.False(schema.Called);

        connector.Success = true;
        schema.Error = new InvalidOperationException("schema failure");
        await Assert.ThrowsAsync<InvalidOperationException>(() => new VaultStartup(connector, schema).InitializeAsync());
        Assert.Same(schema.Error, connector.LostError);
    }

    private sealed class TimeoutFactory : IDbContextFactory<VaultDbContext>
    {
        public int Attempts { get; private set; }
        public VaultDbContext CreateDbContext() => throw new NotSupportedException();
        public async Task<VaultDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            Attempts++;
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
        public List<TimeSpan> Delays { get; } = [];
        public Task DelayAsync(TimeSpan duration, CancellationToken cancellationToken = default)
        {
            Delays.Add(duration);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }

    private sealed class FakeConnector : IDatabaseConnector
    {
        public bool Success { get; set; }
        public Exception? LostError { get; private set; }
        public ConnectionHealth Health { get; private set; }
        public event EventHandler<ConnectionHealthChangedEventArgs>? ConnectionChanged;
        public async Task<bool> ConnectAsync(CancellationToken cancellationToken = default, Func<CancellationToken, Task>? initialize = null)
        {
            if (Success && initialize is not null)
            {
                try { await initialize(cancellationToken); }
                catch (Exception ex) { ReportConnectionLost(ex); throw; }
            }
            Health = Success ? ConnectionHealth.Connected : ConnectionHealth.Disconnected;
            ConnectionChanged?.Invoke(this, new(Health, Success ? null : new Exception("connection failure")));
            return Success;
        }
        public void ReportConnectionLost(Exception? error = null) { Health = ConnectionHealth.Disconnected; LostError = error; }
    }

    private sealed class FakeSchema : ISchemaInitializer
    {
        public bool Called { get; set; }
        public Exception? Error { get; set; }
        public Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            Called = true;
            if (Error is not null) throw Error;
            return Task.CompletedTask;
        }
    }
}
