using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess;
using PasswordManager.DataAccess.Repositories;
using PasswordManager.DataAccess.Schema;
using PasswordManager.DataAccess.UnitOfWork;
using PasswordManager.Domain.Encryption;
using PasswordManager.Domain.Persistence;
using PasswordManager.Encryption;
using System.Security.Cryptography;
using Npgsql;
using Microsoft.Extensions.Options;
using PasswordManager.DataAccess.Connectivity;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Configuration;
using PasswordManager.Domain.Time;

namespace PasswordManager.Tests;

// Set PASSWORD_MANAGER_TEST_DATABASE to a dedicated, disposable PostgreSQL database.
// The database must not contain unrelated tables or data.
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PASSWORD_MANAGER_TEST_DATABASE")))
            Skip = "Set PASSWORD_MANAGER_TEST_DATABASE to a dedicated PostgreSQL database.";
    }
}

public class PostgresIntegrationTests
{
    [PostgresFact]
    public async Task Rotation_authenticates_new_fields_and_rolls_back_without_replacing_active_key()
    {
        await using var context = CreateContext();
        await new EfSchemaInitializer(context).InitializeAsync();
        using var holder = new MasterKeyHolder();
        holder.SetKey(RandomNumberGenerator.GetBytes(32));
        var oldKey = holder.UseKey();
        var newKey = RandomNumberGenerator.GetBytes(32);
        var cipher = new FieldCipher();
        var repo = new CredentialRepository(context, cipher, holder);
        using var work = new EfUnitOfWork(context);
        var oldField = cipher.Encrypt([1, 2, 3], oldKey);
        work.Begin();
        var id = repo.Insert(new(Guid.Empty, oldField, oldField, oldField, null));
        work.Commit();
        try
        {
            var field = cipher.Encrypt([1, 2, 3], newKey);
            var rotated = new CredentialRecord(id, field, field, field, null);
            Assert.Throws<InvalidOperationException>(() => repo.UpdateForKeyRotation(rotated, newKey));
            work.Begin();
            Assert.Throws<IntegrityException>(() => repo.Update(rotated));
            Assert.Throws<IntegrityException>(() => repo.UpdateForKeyRotation(rotated, oldKey));
            repo.UpdateForKeyRotation(rotated, newKey);
            work.Rollback();
            Assert.Equal(new byte[] { 1, 2, 3 }, cipher.Decrypt(repo.Get(id).Password, oldKey));
            work.Begin();
            repo.UpdateForKeyRotation(rotated, newKey);
            work.Commit();
            Assert.Same(oldKey, holder.UseKey());
            Assert.Equal(new byte[] { 1, 2, 3 }, cipher.Decrypt(repo.Get(id).Password, newKey));
            Assert.Throws<IntegrityException>(() => cipher.Decrypt(repo.Get(id).Password, oldKey));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(newKey);
            work.Begin(); repo.Delete(id); work.Commit();
        }
    }

    [PostgresFact]
    public async Task Categories_filter_assign_and_delete_without_deleting_credentials()
    {
        await using var context = CreateContext();
        await new EfSchemaInitializer(context).InitializeAsync();
        using var holder = new MasterKeyHolder();
        holder.SetKey(RandomNumberGenerator.GetBytes(32));
        var cipher = new FieldCipher();
        var credentials = new CredentialRepository(context, cipher, holder);
        var categories = new CategoryRepository(context);
        using var work = new EfUnitOfWork(context);
        var field = cipher.Encrypt([1], holder.UseKey());
        work.Begin();
        var first = credentials.Insert(new CredentialRecord(Guid.Empty, field, field, field, null));
        var second = credentials.Insert(new CredentialRecord(Guid.Empty, field, field, field, null));
        var cat = categories.Insert(new Category(Guid.Empty, Guid.NewGuid().ToString("N")));
        var other = categories.Insert(new Category(Guid.Empty, Guid.NewGuid().ToString("N")));
        work.Commit();
        try
        {
            work.Begin(); credentials.AssignCategory(first, cat); work.Commit();
            work.Begin(); credentials.AssignCategory(first, cat); credentials.AssignCategory(first, other); work.Commit();
            Assert.Equal(first, Assert.Single(credentials.List(cat)).Id);
            Assert.Equal(first, Assert.Single(credentials.List(other)).Id);
            work.Begin(); categories.Delete(cat); work.Commit();
            Assert.Empty(credentials.List(cat));
            Assert.Equal(first, credentials.Get(first).Id);
            Assert.Equal(second, credentials.Get(second).Id);
            work.Begin(); credentials.AssignCategory(first, null); work.Commit();
            Assert.Empty(credentials.List(other));
            work.Begin();
            Assert.Throws<InvalidOperationException>(() => credentials.AssignCategory(first, Guid.NewGuid()));
            work.Rollback();
        }
        finally
        {
            work.Begin(); credentials.Delete(first); credentials.Delete(second); categories.Delete(cat); categories.Delete(other); work.Commit();
        }
    }

    private static VaultDbContext CreateContext() => new(new DbContextOptionsBuilder<VaultDbContext>()
        .UseNpgsql(Environment.GetEnvironmentVariable("PASSWORD_MANAGER_TEST_DATABASE"))
        .Options);

    [PostgresFact]
    public async Task Connector_publishes_readiness_only_after_initialization_succeeds()
    {
        var connector = new EfDatabaseConnector(new ContextFactory(), new SystemClock(), Options.Create(new VaultOptions { ConnectRetryCount = 0 }));
        var states = new List<ConnectionHealth>();
        connector.ConnectionChanged += (_, e) => states.Add(e.Health);
        await Assert.ThrowsAsync<InvalidOperationException>(() => connector.ConnectAsync(initialize: _ =>
        {
            Assert.Equal(ConnectionHealth.Disconnected, connector.Health);
            throw new InvalidOperationException("schema failure");
        }));
        Assert.DoesNotContain(ConnectionHealth.Connected, states);
        Assert.True(await connector.ConnectAsync(initialize: _ =>
        {
            Assert.Equal(ConnectionHealth.Disconnected, connector.Health);
            return Task.CompletedTask;
        }));
        Assert.Equal(ConnectionHealth.Connected, states.Last());
    }

    private sealed class ContextFactory : IDbContextFactory<VaultDbContext>
    {
        public VaultDbContext CreateDbContext() => CreateContext();
    }

    [PostgresFact]
    public async Task Schema_initialization_rejects_an_existing_unrelated_schema()
    {
        var schema = "pm_test_" + Guid.NewGuid().ToString("N");
        await using var admin = CreateContext();
        // The identifier is generated entirely from a GUID, not user input.
#pragma warning disable EF1002
        await admin.Database.ExecuteSqlRawAsync($"CREATE SCHEMA \"{schema}\"");
        try
        {
            await admin.Database.ExecuteSqlRawAsync($"CREATE TABLE \"{schema}\".unrelated (id integer)");
            var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("PASSWORD_MANAGER_TEST_DATABASE"))
            {
                SearchPath = schema
            };
            await using var context = new VaultDbContext(new DbContextOptionsBuilder<VaultDbContext>().UseNpgsql(connection.ConnectionString).Options);
            await Assert.ThrowsAnyAsync<Exception>(() => new EfSchemaInitializer(context).InitializeAsync());
        }
        finally
        {
            await admin.Database.ExecuteSqlRawAsync($"DROP SCHEMA \"{schema}\" CASCADE");
        }
#pragma warning restore EF1002
    }

    [PostgresFact]
    public async Task Schema_initialization_preserves_existing_data()
    {
        await using var context = CreateContext();
        var initializer = new EfSchemaInitializer(context);
        await initializer.InitializeAsync();
        var repo = new CategoryRepository(context);
        var name = Guid.NewGuid().ToString("N");
        using var work = new EfUnitOfWork(context);
        work.Begin();
        var id = repo.Insert(new Category(Guid.Empty, name));
        work.Commit();
        try
        {
            await initializer.InitializeAsync();
            Assert.Contains(repo.List(), category => category.Id == id && category.Name == name);
        }
        finally
        {
            work.Begin(); repo.Delete(id); work.Commit();
        }
    }

    [PostgresFact]
    public async Task Rollback_and_failed_commit_do_not_leak_changes_into_a_later_commit()
    {
        await using var context = CreateContext();
        await new EfSchemaInitializer(context).InitializeAsync();
        var repo = new CategoryRepository(context);
        using var work = new EfUnitOfWork(context);
        var abandoned = Guid.NewGuid().ToString("N");
        var later = Guid.NewGuid().ToString("N");
        work.Begin();
        repo.Insert(new Category(Guid.Empty, abandoned));
        work.Rollback();
        work.Begin();
        var laterId = repo.Insert(new Category(Guid.Empty, later));
        work.Commit();
        try
        {
            Assert.DoesNotContain(repo.List(), c => c.Name == abandoned);
            work.Begin();
            repo.Insert(new Category(Guid.Empty, later)); // unique constraint fails
            repo.Insert(new Category(Guid.Empty, abandoned));
            Assert.ThrowsAny<Exception>(() => work.Commit());
            work.Begin();
            work.Commit();
            Assert.DoesNotContain(repo.List(), c => c.Name == abandoned);
            Assert.Single(repo.List(), c => c.Name == later);
        }
        finally
        {
            work.Begin(); repo.Delete(laterId); work.Commit();
        }
    }

    [PostgresFact]
    public async Task Repository_accepts_authenticated_fields_and_rejects_bypasses()
    {
        await using var context = CreateContext();
        await new EfSchemaInitializer(context).InitializeAsync();
        using var holder = new MasterKeyHolder();
        holder.SetKey(RandomNumberGenerator.GetBytes(32));
        var cipher = new FieldCipher();
        var repo = new CredentialRepository(context, cipher, holder);
        using var work = new EfUnitOfWork(context);
        var field = cipher.Encrypt([1, 2, 3], holder.UseKey());
        var record = new CredentialRecord(Guid.Empty, field, field, field, null);
        work.Begin();
        var id = repo.Insert(record);
        field.Ciphertext[0] ^= 1; // repository must retain its authenticated copy
        work.Commit();
        try
        {
            Assert.Equal(new byte[] { 1, 2, 3 }, cipher.Decrypt(repo.Get(id).Password, holder.UseKey()));
            var before = repo.List(null).Select(item => item.Id).ToHashSet();
            work.Begin();
            Assert.Throws<IntegrityException>(() => repo.Insert(record));
            var valid = cipher.Encrypt([5], holder.UseKey());
            Assert.Throws<ArgumentException>(() => repo.Insert(new CredentialRecord(Guid.Empty, valid, valid, default, null)));
            Assert.Throws<IntegrityException>(() => repo.Update(new CredentialRecord(id, valid, valid, field, null)));
            work.Commit();
            Assert.True(before.SetEquals(repo.List(null).Select(item => item.Id)));
            Assert.Equal(new byte[] { 1, 2, 3 }, cipher.Decrypt(repo.Get(id).ServiceName, holder.UseKey()));
        }
        finally
        {
            work.Begin(); repo.Delete(id); work.Commit();
        }
    }
}
