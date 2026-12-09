using Microsoft.Extensions.Options;
using PasswordManager.Application;
using PasswordManager.Application.Abstractions;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Configuration;
using PasswordManager.Domain.Persistence;
using PasswordManager.Domain.Time;
using PasswordManager.Encryption;

namespace PasswordManager.Tests;

public class SessionServiceTests
{
    private const string Password = "correct horse battery";

    [Fact]
    public void Setup_validates_and_unlocks_and_lock_wipes_key()
    {
        using var fixture = new Fixture();
        Assert.Equal(VaultState.NeedsSetup, fixture.Session.State);
        Assert.False(fixture.Setup.Setup("short", "short").Success);
        Assert.False(fixture.Setup.Setup(Password, "different password").Success);
        Assert.Null(fixture.Store.Config);
        Assert.True(fixture.Setup.Setup(Password, Password).Success);
        Assert.Equal(VaultState.Unlocked, fixture.Session.State);
        var key = fixture.Holder.UseKey();
        fixture.Session.Lock();
        Assert.Equal(VaultState.Locked, fixture.Session.State);
        Assert.False(fixture.Holder.HasKey);
        Assert.All(key, b => Assert.Equal(0, b));
        Assert.True(fixture.Session.Unlock(Password).Success);
    }

    [Fact]
    public void Failed_attempts_and_lockout_survive_restart_and_expire()
    {
        using var fixture = new Fixture();
        Assert.True(fixture.Setup.Setup(Password, Password).Success);
        fixture.Session.Lock();
        Assert.False(fixture.Session.Unlock("").Success);
        Assert.False(fixture.Session.Unlock(new string('a', 129)).Success);
        Assert.Equal(0, fixture.Store.Config!.FailedAttempts);
        for (var i = 1; i <= 5; i++)
        {
            Assert.False(fixture.Session.Unlock("wrong password").Success);
            Assert.Equal(i, fixture.Store.Config!.FailedAttempts);
        }
        Assert.Equal(VaultState.LockedOut, fixture.Session.State);
        Assert.Equal(TimeSpan.FromSeconds(30), fixture.Session.LockoutRemaining);
        fixture.Session.Dispose();
        using var restarted = fixture.NewSession();
        Assert.Equal(VaultState.LockedOut, restarted.State);
        Assert.False(restarted.Unlock(Password).Success);
        fixture.Clock.UtcNow += TimeSpan.FromSeconds(30);
        Assert.Equal(TimeSpan.Zero, restarted.LockoutRemaining);
        Assert.True(restarted.Unlock(Password).Success);
        Assert.Equal(0, fixture.Store.Config!.FailedAttempts);
        Assert.Null(fixture.Store.Config.LockoutUntil);
    }

    [Fact]
    public void Failed_commit_does_not_unlock_or_persist_setup()
    {
        using var fixture = new Fixture();
        fixture.Store.FailCommit = true;
        Assert.Throws<InvalidOperationException>(() => fixture.Setup.Setup(Password, Password));
        Assert.Null(fixture.Store.Config);
        Assert.Equal(VaultState.NeedsSetup, fixture.Session.State);
        Assert.False(fixture.Holder.HasKey);
    }

    [Fact]
    public void Idle_timeout_resets_on_activity_and_wipes_the_key_at_the_boundary()
    {
        using var fixture = new Fixture();
        Assert.True(fixture.Setup.Setup(Password, Password).Success);
        var key = fixture.Holder.UseKey();
        fixture.Clock.UtcNow += TimeSpan.FromSeconds(299);
        fixture.Session.CheckIdleTimeout();
        Assert.Equal(VaultState.Unlocked, fixture.Session.State);
        fixture.Session.NotifyActivity();
        fixture.Clock.UtcNow += TimeSpan.FromSeconds(299);
        fixture.Session.CheckIdleTimeout();
        Assert.Equal(VaultState.Unlocked, fixture.Session.State);
        fixture.Clock.UtcNow += TimeSpan.FromSeconds(1);
        fixture.Session.CheckIdleTimeout();
        Assert.Equal(VaultState.Locked, fixture.Session.State);
        Assert.All(key, b => Assert.Equal(0, b));
    }

    [Fact]
    public void Connection_loss_wipes_key_and_reconnection_requires_unlock()
    {
        using var fixture = new Fixture();
        fixture.Connector.ReportConnectionLost();
        Assert.Equal(VaultState.Disconnected, fixture.Session.State);
        fixture.Connector.Reconnect();
        Assert.Equal(VaultState.NeedsSetup, fixture.Session.State);
        Assert.True(fixture.Setup.Setup(Password, Password).Success);
        var key = fixture.Holder.UseKey();
        fixture.Connector.ReportConnectionLost();
        Assert.Equal(VaultState.Disconnected, fixture.Session.State);
        Assert.All(key, b => Assert.Equal(0, b));
        fixture.Connector.Reconnect();
        Assert.Equal(VaultState.Locked, fixture.Session.State);
        for (var i = 0; i < 5; i++) fixture.Session.Unlock("wrong");
        Assert.Equal(VaultState.LockedOut, fixture.Session.State);
        fixture.Connector.ReportConnectionLost();
        Assert.Equal(VaultState.Disconnected, fixture.Session.State);
        fixture.Connector.Reconnect();
        Assert.Equal(VaultState.LockedOut, fixture.Session.State);
    }

    private sealed class Fixture : IDisposable
    {
        public readonly Store Store = new();
        public readonly FakeClock Clock = new();
        public readonly FakeConnector Connector = new();
        public readonly MasterKeyHolder Holder = new();
        private readonly KeyDerivationService kdf = new();
        private readonly FieldCipher cipher = new();
        public SessionService Session { get; }
        public MasterPasswordService Setup { get; }
        public Fixture()
        {
            Session = NewSession();
            Setup = new(Session, Store, Store, kdf, cipher, new EmptyCredentials(), Holder);
        }
        public SessionService NewSession() => new(Store, Store, kdf, cipher, Holder, Connector, Clock, Options.Create(new VaultOptions()));
        public void Dispose() { Session.Dispose(); Holder.Dispose(); }
    }
    private sealed class EmptyCredentials : ICredentialRepository
    {
        public IReadOnlyList<CredentialRecord> List(Guid? categoryId) => [];
        public Guid Insert(CredentialRecord record) => throw new NotSupportedException();
        public CredentialRecord Get(Guid id) => throw new NotSupportedException();
        public void Update(CredentialRecord record) => throw new NotSupportedException();
        public void UpdateForKeyRotation(CredentialRecord record, ReadOnlySpan<byte> newKey) => throw new NotSupportedException();
        public void Delete(Guid id) => throw new NotSupportedException();
        public void AssignCategory(Guid credentialId, Guid? categoryId) => throw new NotSupportedException();
    }
    private sealed class Store : IVaultConfigRepository, IUnitOfWork
    {
        public VaultConfig? Config;
        private VaultConfig? pending;
        public bool FailCommit;
        public VaultConfig? Get() => Config;
        public void Save(VaultConfig config) => pending = config;
        public void Begin() { }
        public void Commit() { if (FailCommit) throw new InvalidOperationException(); Config = pending; pending = null; }
        public void Rollback() => pending = null;
        public void Dispose() { }
    }
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
        public Task DelayAsync(TimeSpan duration, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
    private sealed class FakeConnector : IDatabaseConnector
    {
        public ConnectionHealth Health { get; private set; } = ConnectionHealth.Connected;
        public event EventHandler<ConnectionHealthChangedEventArgs>? ConnectionChanged;
        public Task<bool> ConnectAsync(CancellationToken cancellationToken = default, Func<CancellationToken, Task>? initialize = null) => Task.FromResult(true);
        public void ReportConnectionLost(Exception? error = null)
        {
            Health = ConnectionHealth.Disconnected;
            ConnectionChanged?.Invoke(this, new(Health, error));
        }
        public void Reconnect()
        {
            Health = ConnectionHealth.Connected;
            ConnectionChanged?.Invoke(this, new(Health));
        }
    }
}
