using PasswordManager.Application;
using PasswordManager.Application.Abstractions;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Persistence;
using PasswordManager.Encryption;

namespace PasswordManager.Tests;

public class CredentialServiceTests
{
    [Fact]
    public void Crud_encrypts_fields_and_round_trips()
    {
        using var fixture = new Fixture();
        var input = new CredentialInput("Example", "alice", "secret", "https://example.com");
        var id = fixture.Service.AddCredential(input);
        var stored = fixture.Repository.Get(id);
        Assert.False(stored.Password.Ciphertext.AsSpan().SequenceEqual(System.Text.Encoding.UTF8.GetBytes(input.Password)));
        Assert.Equal(new CredentialView(id, input.ServiceName, input.Username, input.Password, input.ServiceAddress), fixture.Service.GetCredential(id));
        Assert.Equal(new CredentialSummary(id, "Example"), Assert.Single(fixture.Service.ListCredentials()));
        fixture.Service.UpdateCredential(id, input with { Password = "updated", ServiceAddress = null });
        Assert.Equal("updated", fixture.Service.GetCredential(id).Password);
        Assert.Null(fixture.Repository.Get(id).ServiceAddress);
        fixture.Service.DeleteCredential(id);
        Assert.Empty(fixture.Service.ListCredentials());
    }

    [Theory]
    [InlineData("", "u", "p", null, "Service name")]
    [InlineData("  ", "u", "p", null, "Service name")]
    [InlineData("n", " ", "p", null, "Username")]
    [InlineData("n", "u", "", null, "Password")]
    public void Invalid_input_is_rejected_on_add_and_edit(string name, string username, string password, string? address, string field)
    {
        using var fixture = new Fixture();
        var id = fixture.Service.AddCredential(new("valid", "user", "password"));
        var original = fixture.Repository.Get(id);
        var input = new CredentialInput(name, username, password, address);
        Assert.Contains(field, Assert.Throws<ArgumentException>(() => fixture.Service.AddCredential(input)).Message);
        Assert.Contains(field, Assert.Throws<ArgumentException>(() => fixture.Service.UpdateCredential(id, input)).Message);
        Assert.Same(original, fixture.Repository.Get(id));
    }

    [Fact]
    public void Length_boundaries_are_enforced()
    {
        using var fixture = new Fixture();
        var valid = new CredentialInput(new string('n', 100), new string('u', 255), new string('p', 255), new string('a', 2048));
        var id = fixture.Service.AddCredential(valid);
        foreach (var input in new[] { valid with { ServiceName = new string('n', 101) }, valid with { Username = new string('u', 256) }, valid with { Password = new string('p', 256) }, valid with { ServiceAddress = new string('a', 2049) } })
            Assert.Throws<ArgumentException>(() => fixture.Service.UpdateCredential(id, input));
        Assert.Equal(valid.Password, fixture.Service.GetCredential(id).Password);
    }

    [Fact]
    public void Corruption_and_locked_state_prevent_access()
    {
        using var fixture = new Fixture();
        var id = fixture.Service.AddCredential(new("name", "user", "password"));
        var stored = fixture.Repository.Get(id);
        stored.Password.Tag[0] ^= 1;
        Assert.Contains("could not be decrypted", Assert.Throws<InvalidOperationException>(() => fixture.Service.GetCredential(id)).Message);
        Assert.Same(stored, fixture.Repository.Get(id));
        fixture.Session.State = VaultState.Locked;
        Assert.Throws<InvalidOperationException>(() => fixture.Service.GetCredential(id));
        Assert.Throws<InvalidOperationException>(() => fixture.Service.ListCredentials());
        Assert.Throws<InvalidOperationException>(() => fixture.Service.DeleteCredential(id));
    }

    [Fact]
    public void Failed_write_is_rolled_back_and_reported()
    {
        using var fixture = new Fixture();
        fixture.Repository.FailInsert = true;
        Assert.Throws<InvalidOperationException>(() => fixture.Service.AddCredential(new("name", "user", "password")));
        Assert.True(fixture.UnitOfWork.RolledBack);
        Assert.Empty(fixture.Repository.List(null));
    }

    [Fact]
    public void Assignments_filter_credentials_and_are_guarded_by_session()
    {
        using var fixture = new Fixture();
        var first = fixture.Service.AddCredential(new("first", "user", "password"));
        var second = fixture.Service.AddCredential(new("second", "user", "password"));
        var category = Guid.NewGuid();
        fixture.Service.AssignCategory(first, category);
        fixture.Service.AssignCategory(first, category);
        Assert.Equal(first, Assert.Single(fixture.Service.ListCredentials(category)).Id);
        Assert.Empty(fixture.Service.ListCredentials(Guid.NewGuid()));
        fixture.Service.AssignCategory(first, null);
        Assert.Empty(fixture.Service.ListCredentials(category));
        Assert.Equal(2, fixture.Service.ListCredentials().Count);
        fixture.Session.State = VaultState.Locked;
        Assert.Throws<InvalidOperationException>(() => fixture.Service.AssignCategory(second, category));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly MasterKeyHolder holder = new();
        public readonly FakeRepository Repository = new();
        public readonly FakeUnitOfWork UnitOfWork = new();
        public readonly FakeSession Session = new();
        public CredentialService Service { get; }
        public Fixture() { holder.SetKey(new byte[32]); Service = new(Repository, UnitOfWork, new FieldCipher(), holder, Session); }
        public void Dispose() => holder.Dispose();
    }

    private sealed class FakeRepository : ICredentialRepository
    {
        private readonly Dictionary<Guid, CredentialRecord> records = new();
        private readonly HashSet<(Guid Credential, Guid Category)> associations = [];
        public bool FailInsert { get; set; }
        public Guid Insert(CredentialRecord record) { if (FailInsert) throw new InvalidOperationException(); var id = Guid.NewGuid(); records.Add(id, record with { Id = id }); return id; }
        public CredentialRecord Get(Guid id) => records[id];
        public IReadOnlyList<CredentialRecord> List(Guid? categoryId) => records.Values.Where(r => categoryId is null || associations.Contains((r.Id, categoryId.Value))).ToList();
        public void Update(CredentialRecord record) => records[record.Id] = record;
        public void UpdateForKeyRotation(CredentialRecord record, ReadOnlySpan<byte> newKey) => Update(record);
        public void Delete(Guid id) => records.Remove(id);
        public void AssignCategory(Guid credentialId, Guid? categoryId)
        {
            if (categoryId is { } id) associations.Add((credentialId, id));
            else associations.RemoveWhere(a => a.Credential == credentialId);
        }
    }
    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public bool RolledBack { get; private set; }
        public void Begin() { }
        public void Commit() { }
        public void Rollback() => RolledBack = true;
        public void Dispose() { }
    }
    private sealed class FakeSession : ISessionService
    {
        public VaultState State { get; set; } = VaultState.Unlocked;
        public event EventHandler<VaultState>? StateChanged { add { } remove { } }
        public void RefreshConnection() { }
        public UnlockResult Unlock(ReadOnlySpan<char> password) => throw new NotSupportedException();
        public void Lock() => State = VaultState.Locked;
        public void NotifyActivity() { }
        public void CheckIdleTimeout() { }
    }
}
