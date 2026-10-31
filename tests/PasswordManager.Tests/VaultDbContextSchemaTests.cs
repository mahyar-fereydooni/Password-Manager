using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using PasswordManager.DataAccess;
using PasswordManager.DataAccess.Entities;

namespace PasswordManager.Tests;

/// <summary>
/// Metadata-only assertions over the <see cref="VaultDbContext"/> EF model.
/// These build the design-time relational model from <c>OnModelCreating</c> and
/// inspect it directly — no PostgreSQL instance is contacted and no connection
/// is opened, so the checks run anywhere the build runs.
/// </summary>
public class VaultDbContextSchemaTests
{
    private static VaultDbContext CreateContext()
    {
        // A design-time-style context: UseNpgsql only configures the provider's
        // model conventions. No connection is opened by reading metadata.
        var options = new DbContextOptionsBuilder<VaultDbContext>()
            .UseNpgsql("Host=localhost;Database=schema_model_only")
            .Options;
        return new VaultDbContext(options);
    }

    // The design-time model carries relational-only configuration (check
    // constraints, jsonb column types) that the read-optimized runtime model
    // omits, so schema assertions resolve entities through it.
    private static IEntityType Entity(VaultDbContext ctx, Type clrType) =>
        ctx.GetService<IDesignTimeModel>().Model.FindEntityType(clrType)!;

    [Fact]
    public void VaultConfig_maps_to_single_row_table_with_jsonb_kdf_params()
    {
        using var ctx = CreateContext();
        var entity = Entity(ctx, typeof(VaultConfigEntity));

        Assert.Equal("vault_config", entity.GetTableName());

        var kdf = entity.FindProperty(nameof(VaultConfigEntity.KdfParams))!;
        Assert.Equal("kdf_params", kdf.GetColumnName());
        Assert.Equal("jsonb", kdf.GetColumnType());

        var checks = entity.GetCheckConstraints().ToList();
        Assert.Contains(checks, c => c.Sql.Contains("id = 1"));
    }

    [Fact]
    public void Credential_stores_each_sensitive_field_as_three_bytea_columns()
    {
        using var ctx = CreateContext();
        var entity = Entity(ctx, typeof(CredentialEntity));

        Assert.Equal("credential", entity.GetTableName());

        string[] expectedColumns =
        [
            "service_name_ct", "service_name_nonce", "service_name_tag",
            "username_ct", "username_nonce", "username_tag",
            "password_ct", "password_nonce", "password_tag",
            "service_address_ct", "service_address_nonce", "service_address_tag",
        ];

        var columns = entity.GetProperties()
            .Select(p => p.GetColumnName())
            .ToHashSet();

        foreach (var column in expectedColumns)
        {
            Assert.Contains(column, columns);
        }

        // Every required encrypted triple is a non-null bytea; the optional
        // service-address triple is nullable.
        foreach (var required in expectedColumns.Where(c => !c.StartsWith("service_address")))
        {
            var prop = entity.GetProperties().Single(p => p.GetColumnName() == required);
            Assert.Equal("bytea", prop.GetColumnType());
            Assert.False(prop.IsNullable, $"{required} should be NOT NULL");
        }

        foreach (var optional in expectedColumns.Where(c => c.StartsWith("service_address")))
        {
            var prop = entity.GetProperties().Single(p => p.GetColumnName() == optional);
            Assert.True(prop.IsNullable, $"{optional} should be nullable");
        }
    }

    [Fact]
    public void Credential_has_no_plaintext_string_column()
    {
        using var ctx = CreateContext();
        var entity = Entity(ctx, typeof(CredentialEntity));

        // No mapped property on the credential entity is a string: every
        // sensitive field is bytea, preserving "no plaintext at rest".
        Assert.DoesNotContain(
            entity.GetProperties(),
            p => p.ClrType == typeof(string));
    }

    [Fact]
    public void Credential_has_service_address_all_or_none_check()
    {
        using var ctx = CreateContext();
        var entity = Entity(ctx, typeof(CredentialEntity));

        Assert.Contains(
            entity.GetCheckConstraints(),
            c => c.Name == "service_address_all_or_none");
    }

    [Fact]
    public void Category_has_length_check_and_unique_normalized_index()
    {
        using var ctx = CreateContext();
        var entity = Entity(ctx, typeof(CategoryEntity));

        Assert.Equal("category", entity.GetTableName());

        Assert.Contains(
            entity.GetCheckConstraints(),
            c => c.Sql.Contains("char_length(name)") && c.Sql.Contains("1 AND 50"));

        var normalized = entity.FindProperty(nameof(CategoryEntity.NameNormalized))!;
        var uniqueIndex = entity.GetIndexes()
            .SingleOrDefault(i => i.IsUnique && i.Properties.Contains(normalized));
        Assert.NotNull(uniqueIndex);
    }

    [Fact]
    public void CredentialCategory_has_composite_key_and_cascade_deletes()
    {
        using var ctx = CreateContext();
        var entity = Entity(ctx, typeof(CredentialCategoryEntity));

        Assert.Equal("credential_category", entity.GetTableName());

        var key = entity.FindPrimaryKey()!;
        var keyColumns = key.Properties.Select(p => p.GetColumnName()).ToHashSet();
        Assert.Equal(new HashSet<string> { "credential_id", "category_id" }, keyColumns);

        var foreignKeys = entity.GetForeignKeys().ToList();
        Assert.Equal(2, foreignKeys.Count);
        Assert.All(foreignKeys, fk => Assert.Equal(DeleteBehavior.Cascade, fk.DeleteBehavior));
    }
}
