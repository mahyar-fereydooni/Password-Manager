using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PasswordManager.Application.Abstractions;
using PasswordManager.Application.DependencyInjection;
using PasswordManager.DataAccess;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.DataAccess.DependencyInjection;
using PasswordManager.DataAccess.Schema;
using PasswordManager.Domain.Configuration;
using PasswordManager.Domain.Time;
using PasswordManager.Encryption;
using PasswordManager.Encryption.Abstractions;
using PasswordManager.Encryption.DependencyInjection;
using Xunit.Abstractions;

namespace PasswordManager.Tests;

public sealed class Milestone8IntegrationTests(ITestOutputHelper output)
{
    private const string Password = "test master password 123";
    [PostgresFact]
    public async Task Setup_add_lock_restart_unlock_read_and_timing_budgets()
    {
        await using var database = await DatabaseFixture.Create();
        Guid credentialId;
        var input = new CredentialInput("Test service", "unique-user@example.test", "unique credential password", "https://example.test/login");
        using (var scope = database.Provider.CreateScope())
        {
            var session = scope.ServiceProvider.GetRequiredService<ISessionService>();
            Assert.Equal(VaultState.Disconnected, session.State);
            var watch = Stopwatch.StartNew();
            await scope.ServiceProvider.GetRequiredService<VaultStartup>().InitializeAsync();
            Budget("Startup connection and schema", watch.Elapsed, 10);
            Assert.Equal(VaultState.NeedsSetup, session.State);
            watch.Restart();
            Assert.True(scope.ServiceProvider.GetRequiredService<IMasterPasswordService>().Setup(Password, Password).Success);
            Budget("Master password setup", watch.Elapsed, 5);
            var credentials = scope.ServiceProvider.GetRequiredService<ICredentialService>();
            credentialId = credentials.AddCredential(input);
            var categoryId = scope.ServiceProvider.GetRequiredService<ICategoryService>().CreateCategory("Personal");
            watch.Restart(); credentials.AssignCategory(credentialId, categoryId);
            Budget("Category association", watch.Elapsed, 2);
            Assert.Equal(credentialId, Assert.Single(credentials.ListCredentials(categoryId)).Id);
            var context = scope.ServiceProvider.GetRequiredService<VaultDbContext>();
            var stored = await context.Credentials.AsNoTracking().SingleAsync();
            byte[][] fields = [stored.ServiceNameCt, stored.UsernameCt, stored.PasswordCt, stored.ServiceAddressCt!,
                stored.ServiceNameNonce, stored.UsernameNonce, stored.PasswordNonce, stored.ServiceAddressNonce!,
                stored.ServiceNameTag, stored.UsernameTag, stored.PasswordTag, stored.ServiceAddressTag!];
            foreach (var field in fields)
                foreach (var plaintext in new[] { input.ServiceName, input.Username, input.Password, input.ServiceAddress! })
                    Assert.False(field.AsSpan().IndexOf(Encoding.UTF8.GetBytes(plaintext)) >= 0);
            session.Lock(); Assert.False(scope.ServiceProvider.GetRequiredService<IMasterKeyHolder>().HasKey);
            Assert.Throws<InvalidOperationException>(() => credentials.GetCredential(credentialId));
        }
        using (var restarted = database.Provider.CreateScope())
        {
            var session = restarted.ServiceProvider.GetRequiredService<ISessionService>();
            Assert.Equal(VaultState.Locked, session.State);
            Assert.True(session.Unlock(Password).Success);
            var read = restarted.ServiceProvider.GetRequiredService<ICredentialService>().GetCredential(credentialId);
            Assert.Equal(input, new(read.ServiceName, read.Username, read.Password, read.ServiceAddress));
        }
    }
    [Fact]
    [Trait("Category", "Timing")]
    public void Candidate_key_derivation_completes_within_two_seconds()
    {
        var kdf = new KeyDerivationService(); var salt = kdf.GenerateSalt(kdf.Parameters);
        var watch = Stopwatch.StartNew(); var key = kdf.DeriveKey(Password, salt, kdf.Parameters);
        try { Budget("Candidate key derivation", watch.Elapsed, 2); Assert.True(kdf.Parameters.Iterations >= 600_000); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
    [PostgresFact]
    public async Task Connection_failure_surfaces_error_and_never_unlocks()
    {
        var builder = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("PASSWORD_MANAGER_TEST_DATABASE"))
        { Password = "incorrect_test_password", Timeout = 2 };
        using var provider = DatabaseFixture.BuildProvider(builder.ConnectionString);
        using var scope = provider.CreateScope();
        var session = scope.ServiceProvider.GetRequiredService<ISessionService>();
        var connector = provider.GetRequiredService<IDatabaseConnector>();
        Exception? error = null; connector.ConnectionChanged += (_, args) => error = args.Error;
        await Assert.ThrowsAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<VaultStartup>().InitializeAsync());
        Assert.NotNull(error); Assert.Equal(VaultState.Disconnected, session.State);
        Assert.False(provider.GetRequiredService<IMasterKeyHolder>().HasKey);
    }
    [PostgresFact]
    public async Task Actual_transport_loss_disconnects_every_connected_state_and_wipes_unlocked_key()
    {
        foreach (var state in new[] { VaultState.NeedsSetup, VaultState.Locked, VaultState.LockedOut, VaultState.Unlocked })
        {
            await using var database = await DatabaseFixture.Create();
            using var scope = database.Provider.CreateScope();
            var session = scope.ServiceProvider.GetRequiredService<ISessionService>();
            await scope.ServiceProvider.GetRequiredService<VaultStartup>().InitializeAsync();
            if (state != VaultState.NeedsSetup)
            {
                Assert.True(scope.ServiceProvider.GetRequiredService<IMasterPasswordService>().Setup(Password, Password).Success);
                if (state != VaultState.Unlocked) session.Lock();
                if (state == VaultState.LockedOut) for (var i = 0; i < 5; i++) session.Unlock("wrong password");
            }
            Assert.Equal(state, session.State);
            var holder = database.Provider.GetRequiredService<IMasterKeyHolder>();
            var key = holder.HasKey ? holder.UseKey() : null;
            var context = scope.ServiceProvider.GetRequiredService<VaultDbContext>();
            await context.Database.OpenConnectionAsync();
            var backend = ((NpgsqlConnection)context.Database.GetDbConnection()).ProcessID;
            await using (var admin = new NpgsqlConnection(database.ConnectionString))
            {
                await admin.OpenAsync();
                await using var command = new NpgsqlCommand("SELECT pg_terminate_backend(@pid)", admin);
                command.Parameters.AddWithValue("pid", backend); Assert.Equal(true, await command.ExecuteScalarAsync());
            }
            Assert.ThrowsAny<Exception>(() => scope.ServiceProvider.GetRequiredService<IVaultConfigRepository>().Get());
            Assert.Equal(VaultState.Disconnected, session.State); Assert.False(holder.HasKey);
            if (key is not null) Assert.All(key, b => Assert.Equal(0, b));
        }
    }
    private void Budget(string name, TimeSpan elapsed, int seconds)
    {
        output.WriteLine($"{name}: {elapsed.TotalMilliseconds:F0} ms (budget {seconds}s)");
        Assert.True(elapsed <= TimeSpan.FromSeconds(seconds), $"{name} took {elapsed.TotalSeconds:F2}s; budget is {seconds}s on the test machine.");
    }
    private sealed class DatabaseFixture : IAsyncDisposable
    {
        private readonly string name, adminConnection;
        public string ConnectionString { get; }
        public ServiceProvider Provider { get; }
        private DatabaseFixture(string name, string adminConnection, string connection)
        { this.name = name; this.adminConnection = adminConnection; ConnectionString = connection; Provider = BuildProvider(connection); }
        public static async Task<DatabaseFixture> Create()
        {
            var adminConnection = Environment.GetEnvironmentVariable("PASSWORD_MANAGER_TEST_DATABASE")!;
            var name = "pm_m8_" + Guid.NewGuid().ToString("N");
            await using var admin = new NpgsqlConnection(adminConnection); await admin.OpenAsync();
            // Identifier is generated exclusively from a fixed prefix and GUID.
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin);
            await command.ExecuteNonQueryAsync();
            return new(name, adminConnection, new NpgsqlConnectionStringBuilder(adminConnection) { Database = name }.ConnectionString);
        }
        public static ServiceProvider BuildProvider(string connection)
        {
            var services = new ServiceCollection();
            services.Configure<VaultOptions>(options => { options.ConnectionString = connection; options.ConnectRetryCount = 0; });
            services.AddSingleton<IClock, SystemClock>(); services.AddEncryption(); services.AddDataAccess(); services.AddApplicationServices();
            return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        }
        public async ValueTask DisposeAsync()
        {
            await Provider.DisposeAsync(); NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(adminConnection); await admin.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP DATABASE \"{name}\" WITH (FORCE)", admin);
            await command.ExecuteNonQueryAsync();
        }
    }
}
