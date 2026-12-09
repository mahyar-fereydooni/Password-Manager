using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FsCheck;
using FsCheck.Xunit;
using Microsoft.Extensions.Options;
using PasswordManager.Application;
using PasswordManager.Application.Abstractions;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Configuration;
using PasswordManager.Domain.Encryption;
using PasswordManager.Domain.Persistence;
using PasswordManager.Domain.Time;
using PasswordManager.Encryption;
using PasswordManager.Encryption.Abstractions;

namespace PasswordManager.Tests;

public class MasterPasswordChangeTests
{
    private const string Old = "original master password";
    private const string New = "replacement master password";

    // Feature: password-manager, Property 20: Master password change requires the correct current master password
    [Property]
    public bool Incorrect_current_password_preserves_everything(NonNull<string> input)
    {
        using var f = new Fixture();
        var before = f.Snapshot();
        var key = f.Holder.UseKey();
        Assert.False(f.Service.Change("wrong:" + input.Get, New, New).Success);
        Assert.Equal(before, f.Snapshot());
        Assert.Same(key, f.Holder.UseKey());
        return true;
    }

    // Feature: password-manager, Property 21: Master password change rotates the key
    [Property]
    public bool Change_rotates_and_preserves_all_fields(NonNegativeInt seed)
    {
        using var f = new Fixture(count: seed.Get % 5);
        VerifyRotation(f);
        return true;
    }

    [Fact]
    public void Rotation_works_with_real_Pbkdf2() => VerifyRealRotation();

    private static void VerifyRealRotation()
    {
        using var f = new Fixture(kdf: new KeyDerivationService());
        VerifyRotation(f);
    }

    private static void VerifyRotation(Fixture f)
    {
        var records = f.Store.Records.ToArray();
        var oldKey = f.Holder.UseKey();
        var oldSalt = f.Store.Config!.Salt;
        var before = records.Select(r => f.Read(r, oldKey)).ToArray();
        Assert.True(f.Service.Change(Old, New, New).Success);
        Assert.All(oldKey, b => Assert.Equal(0, b));
        Assert.False(oldSalt.SequenceEqual(f.Store.Config!.Salt));
        Assert.Equal(VaultState.Unlocked, f.Session.State);
        Assert.Equal(before, f.Store.Records.Select(r => f.Read(r, f.Holder.UseKey())).ToArray());
        Assert.Equal(records.Select(r => r.Id), f.Store.Records.Select(r => r.Id));
        for (int i = 0; i < records.Length; i++)
            Assert.False(records[i].Password.Nonce.SequenceEqual(f.Store.Records[i].Password.Nonce));
        f.Session.Lock();
        Assert.False(f.Session.Unlock(Old).Success);
        Assert.True(f.Session.Unlock(New).Success);
    }

    // Feature: password-manager, Property 22: Atomic re-encryption rolls back on failure
    [Property]
    public bool Failure_at_each_transaction_stage_preserves_vault(NonNegativeInt seed)
    {
        // Begin, list, each credential update, configuration save and commit.
        for (int stage = 0; stage < 7; stage++)
        {
            using var f = new Fixture(count: 3);
            var before = f.Snapshot();
            var key = f.Holder.UseKey();
            f.Store.FailureStage = stage;
            Assert.False(f.Service.Change(Old, New, New).Success);
            Assert.Equal(before, f.Snapshot());
            Assert.Same(key, f.Holder.UseKey());
            f.Store.FailureStage = -1;
            f.Session.Lock();
            Assert.True(f.Session.Unlock(Old).Success);
        }
        // Corruption at any field must also roll back earlier staged updates.
        using var corrupt = new Fixture(count: 3);
        int index = seed.Get % 3;
        var record = corrupt.Store.Records[index];
        record.Password.Tag[0] ^= 1;
        var snapshot = corrupt.Snapshot();
        Assert.False(corrupt.Service.Change(Old, New, New).Success);
        Assert.Equal(snapshot, corrupt.Snapshot());
        corrupt.Session.Lock();
        Assert.True(corrupt.Session.Unlock(Old).Success);
        return true;
    }

    [Theory]
    [InlineData(0)] [InlineData(11)] [InlineData(129)]
    public void Invalid_new_password_preserves_vault(int length)
    {
        using var f = new Fixture();
        var before = f.Snapshot();
        string password = new('a', length);
        Assert.False(f.Service.Change(Old, password, password).Success);
        Assert.Equal(before, f.Snapshot());
    }

    [Theory]
    [InlineData(12)] [InlineData(128)]
    public void New_password_length_boundaries_are_accepted(int length)
    {
        using var f = new Fixture();
        string password = new('a', length);
        Assert.True(f.Service.Change(Old, password, password).Success);
        f.Session.Lock();
        Assert.True(f.Session.Unlock(password).Success);
    }

    [Fact]
    public void Confirmation_must_match()
    {
        using var f = new Fixture();
        var before = f.Snapshot();
        Assert.False(f.Service.Change(Old, New, Old).Success);
        Assert.Equal(before, f.Snapshot());
    }

    [Fact]
    public void Connection_loss_before_commit_rolls_back_and_does_not_restore_key()
    {
        using var f = new Fixture();
        var before = f.Snapshot();
        f.Store.OnUpdate = () => f.Connector.ReportConnectionLost();
        Assert.False(f.Service.Change(Old, New, New).Success);
        Assert.Equal(before, f.Snapshot());
        Assert.Equal(VaultState.Disconnected, f.Session.State);
        Assert.False(f.Holder.HasKey);
    }

    [Fact]
    public void Connection_loss_during_commit_does_not_install_key_in_disconnected_session()
    {
        using var f = new Fixture();
        f.Store.OnCommit = () => f.Connector.ReportConnectionLost();
        var result = f.Service.Change(Old, New, New);
        Assert.False(result.Success);
        Assert.Contains("password changed", result.Error);
        Assert.Equal(VaultState.Disconnected, f.Session.State);
        Assert.False(f.Holder.HasKey);
        f.Store.OnCommit = null;
        f.Connector.Reconnect();
        Assert.True(f.Session.Unlock(New).Success);
    }

    [Theory]
    [InlineData(VaultState.Disconnected)] [InlineData(VaultState.NeedsSetup)]
    [InlineData(VaultState.Locked)] [InlineData(VaultState.LockedOut)]
    public void Change_requires_unlocked_session(VaultState state)
    {
        using var f = new Fixture();
        if (state == VaultState.NeedsSetup) f.Store.Config = null;
        f.Session.Lock();
        if (state == VaultState.Disconnected) f.Connector.ReportConnectionLost();
        else if (state == VaultState.NeedsSetup) f.Session.RefreshConnection();
        else if (state == VaultState.LockedOut)
            for (int i = 0; i < 5; i++) f.Session.Unlock("wrong");
        Assert.Equal(state, f.Session.State);
        var before = f.Snapshot();
        Assert.False(f.Service.Change(Old, New, New).Success);
        Assert.Equal(before, f.Snapshot());
    }

    private sealed class Fixture : IDisposable
    {
        public Store Store { get; } = new();
        public MasterKeyHolder Holder { get; } = new();
        public Connector Connector { get; } = new();
        public SessionService Session { get; }
        public MasterPasswordService Service { get; }
        private readonly FieldCipher cipher = new();
        public Fixture(int count = 2, IKeyDerivationService? kdf = null)
        {
            kdf ??= new FastKdf();
            Session = new(Store, Store, kdf, cipher, Holder, Connector, new SystemClock(), Options.Create(new VaultOptions()));
            Service = new(Session, Store, Store, kdf, cipher, Store, Holder);
            Assert.True(Service.Setup(Old, Old).Success);
            for (int i = 0; i < count; i++)
            {
                EncryptedField Encrypt(string value) => cipher.Encrypt(Encoding.UTF8.GetBytes(value), Holder.UseKey());
                Store.Records.Add(new(Guid.NewGuid(), Encrypt("name" + i), Encrypt("user" + i), Encrypt("password" + i),
                    i % 2 == 0 ? Encrypt("https://example.com/" + i) : null));
            }
        }
        public string Snapshot() => JsonSerializer.Serialize(new { Store.Config, Store.Records });
        public string Read(CredentialRecord r, byte[] key)
        {
            string Decrypt(EncryptedField f)
            {
                var bytes = cipher.Decrypt(f, key);
                try { return Encoding.UTF8.GetString(bytes); }
                finally { CryptographicOperations.ZeroMemory(bytes); }
            }
            return string.Join("|", Decrypt(r.ServiceName), Decrypt(r.Username), Decrypt(r.Password),
                r.ServiceAddress is { } a ? Decrypt(a) : "<null>");
        }
        public void Dispose() { Session.Dispose(); Holder.Dispose(); }
    }

    private sealed class Store : IVaultConfigRepository, ICredentialRepository, IUnitOfWork
    {
        public VaultConfig? Config;
        public List<CredentialRecord> Records = [];
        private VaultConfig? pendingConfig;
        private List<CredentialRecord>? pendingRecords;
        public int FailureStage = -1;
        public Action? OnUpdate;
        public Action? OnCommit;
        private int stage;
        private void Fail() { if (stage++ == FailureStage) throw new InvalidOperationException("Injected failure"); }
        public VaultConfig? Get() => Config;
        public void Save(VaultConfig config) { Fail(); pendingConfig = config; }
        public void Begin() { stage = 0; Fail(); pendingConfig = Config; pendingRecords = [.. Records]; }
        public void Commit() { Fail(); Config = pendingConfig; Records = pendingRecords!; pendingRecords = null; OnCommit?.Invoke(); }
        public void Rollback() { pendingConfig = null; pendingRecords = null; }
        public void Dispose() { }
        public IReadOnlyList<CredentialRecord> List(Guid? categoryId) { Fail(); return Records.ToArray(); }
        public void UpdateForKeyRotation(CredentialRecord record, ReadOnlySpan<byte> key)
        {
            Fail();
            var cipher = new FieldCipher();
            foreach (var field in new[] { record.ServiceName, record.Username, record.Password, record.ServiceAddress })
                if (field is { } value) CryptographicOperations.ZeroMemory(cipher.Decrypt(value, key));
            pendingRecords![pendingRecords.FindIndex(r => r.Id == record.Id)] = record;
            OnUpdate?.Invoke();
        }
        public Guid Insert(CredentialRecord record) => throw new NotSupportedException();
        public CredentialRecord Get(Guid id) => Records.Single(r => r.Id == id);
        public void Update(CredentialRecord record) => throw new NotSupportedException();
        public void Delete(Guid id) => throw new NotSupportedException();
        public void AssignCategory(Guid credentialId, Guid? categoryId) => throw new NotSupportedException();
    }

    // State/transaction properties use a fast deterministic KDF; a separate test
    // exercises the real PBKDF2 implementation with its production work factor.
    private sealed class FastKdf : IKeyDerivationService
    {
        public KdfParameters Parameters => KdfParameters.Default;
        public byte[] GenerateSalt(KdfParameters parameters) => RandomNumberGenerator.GetBytes(parameters.SaltLengthBytes);
        public byte[] DeriveKey(ReadOnlySpan<char> password, byte[] salt, KdfParameters parameters)
            => SHA256.HashData(Encoding.UTF8.GetBytes(password.ToString()).Concat(salt).ToArray());
    }
    private sealed class Connector : IDatabaseConnector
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
