using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess;
using PasswordManager.DataAccess.Repositories;
using PasswordManager.DataAccess.Schema;
using PasswordManager.DataAccess.UnitOfWork;
using PasswordManager.Domain.Encryption;
using PasswordManager.Domain.Persistence;
using PasswordManager.Encryption;
using System.Security.Cryptography;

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
    private static VaultDbContext CreateContext() => new(new DbContextOptionsBuilder<VaultDbContext>()
        .UseNpgsql(Environment.GetEnvironmentVariable("PASSWORD_MANAGER_TEST_DATABASE"))
        .Options);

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
