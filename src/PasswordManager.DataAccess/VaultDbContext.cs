using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess.Entities;

namespace PasswordManager.DataAccess;

/// <summary>
/// The EF Core <see cref="DbContext"/> that owns the vault schema. It exposes a
/// <see cref="DbSet{TEntity}"/> per table and configures the entity mappings in
/// <see cref="OnModelCreating"/> so the produced relational schema is identical
/// to the hand-written reference DDL: a single-row <c>vault_config</c>, the
/// per-field encrypted <c>credential</c> columns with the
/// <c>service_address_all_or_none</c> check, the 1–50 <c>char_length</c> check
/// and case-insensitive <c>UNIQUE</c> index on <c>category</c>, the composite
/// key and cascading deletes on the <c>credential_category</c> join table, and
/// the <c>jsonb</c> mapping for <c>kdf_params</c>.
/// </summary>
public sealed class VaultDbContext : DbContext
{
    public VaultDbContext(DbContextOptions<VaultDbContext> options)
        : base(options)
    {
    }

    /// <summary>The single-row vault configuration.</summary>
    public DbSet<VaultConfigEntity> VaultConfigs => Set<VaultConfigEntity>();

    /// <summary>Encrypted credential records.</summary>
    public DbSet<CredentialEntity> Credentials => Set<CredentialEntity>();

    /// <summary>Categories with case-insensitive unique names.</summary>
    public DbSet<CategoryEntity> Categories => Set<CategoryEntity>();

    /// <summary>Credential-to-category associations.</summary>
    public DbSet<CredentialCategoryEntity> CredentialCategories => Set<CredentialCategoryEntity>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        ConfigureVaultConfig(modelBuilder);
        ConfigureCredential(modelBuilder);
        ConfigureCategory(modelBuilder);
        ConfigureCredentialCategory(modelBuilder);
    }

    private static void ConfigureVaultConfig(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<VaultConfigEntity>(entity =>
        {
            entity.ToTable(
                "vault_config",
                t => t.HasCheckConstraint("ck_vault_config_single_row", "id = 1"));

            entity.HasKey(e => e.Id);

            // The single-row guard: id is pinned to 1 and the application never
            // generates it. Default to 1 at the database level too.
            entity.Property(e => e.Id)
                .HasColumnName("id")
                .ValueGeneratedNever()
                .HasDefaultValue(1);

            entity.Property(e => e.Salt)
                .HasColumnName("salt")
                .HasColumnType("bytea")
                .IsRequired();

            // KdfParameters serialized as JSON, stored in a jsonb column.
            entity.Property(e => e.KdfParams)
                .HasColumnName("kdf_params")
                .HasColumnType("jsonb")
                .IsRequired();

            entity.Property(e => e.VerifyNonce)
                .HasColumnName("verify_nonce")
                .HasColumnType("bytea")
                .IsRequired();

            entity.Property(e => e.VerifyCiphertext)
                .HasColumnName("verify_ciphertext")
                .HasColumnType("bytea")
                .IsRequired();

            entity.Property(e => e.VerifyTag)
                .HasColumnName("verify_tag")
                .HasColumnType("bytea")
                .IsRequired();

            entity.Property(e => e.FailedAttempts)
                .HasColumnName("failed_attempts")
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(e => e.LockoutUntil)
                .HasColumnName("lockout_until")
                .HasColumnType("timestamptz");

            entity.Property(e => e.UpdatedAt)
                .HasColumnName("updated_at")
                .HasColumnType("timestamptz")
                .HasDefaultValueSql("now()")
                .IsRequired();
        });
    }

    private static void ConfigureCredential(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CredentialEntity>(entity =>
        {
            entity.ToTable(
                "credential",
                t => t.HasCheckConstraint(
                    "service_address_all_or_none",
                    """
                    (service_address_ct IS NULL AND service_address_nonce IS NULL AND service_address_tag IS NULL)
                    OR
                    (service_address_ct IS NOT NULL AND service_address_nonce IS NOT NULL AND service_address_tag IS NOT NULL)
                    """));

            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id)
                .HasColumnName("id")
                .HasDefaultValueSql("gen_random_uuid()")
                .ValueGeneratedOnAdd();

            // Each sensitive field is three bytea columns (ct, nonce, tag).
            // No plaintext column exists.
            MapRequiredField(entity.Property(e => e.ServiceNameCt), "service_name_ct");
            MapRequiredField(entity.Property(e => e.ServiceNameNonce), "service_name_nonce");
            MapRequiredField(entity.Property(e => e.ServiceNameTag), "service_name_tag");

            MapRequiredField(entity.Property(e => e.UsernameCt), "username_ct");
            MapRequiredField(entity.Property(e => e.UsernameNonce), "username_nonce");
            MapRequiredField(entity.Property(e => e.UsernameTag), "username_tag");

            MapRequiredField(entity.Property(e => e.PasswordCt), "password_ct");
            MapRequiredField(entity.Property(e => e.PasswordNonce), "password_nonce");
            MapRequiredField(entity.Property(e => e.PasswordTag), "password_tag");

            // Optional field: the three columns are nullable together, guarded
            // by the service_address_all_or_none check constraint.
            MapOptionalField(entity.Property(e => e.ServiceAddressCt), "service_address_ct");
            MapOptionalField(entity.Property(e => e.ServiceAddressNonce), "service_address_nonce");
            MapOptionalField(entity.Property(e => e.ServiceAddressTag), "service_address_tag");

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamptz")
                .HasDefaultValueSql("now()")
                .IsRequired();

            entity.Property(e => e.UpdatedAt)
                .HasColumnName("updated_at")
                .HasColumnType("timestamptz")
                .HasDefaultValueSql("now()")
                .IsRequired();
        });
    }

    /// <summary>Maps a required encrypted-field column to a non-null <c>bytea</c>.</summary>
    private static void MapRequiredField(
        Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<byte[]> property,
        string columnName) =>
        property.HasColumnName(columnName).HasColumnType("bytea").IsRequired();

    /// <summary>Maps an optional encrypted-field column to a nullable <c>bytea</c>.</summary>
    private static void MapOptionalField(
        Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<byte[]?> property,
        string columnName) =>
        property.HasColumnName(columnName).HasColumnType("bytea").IsRequired(false);

    private static void ConfigureCategory(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CategoryEntity>(entity =>
        {
            entity.ToTable(
                "category",
                t => t.HasCheckConstraint(
                    "ck_category_name_length",
                    "char_length(name) BETWEEN 1 AND 50"));

            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id)
                .HasColumnName("id")
                .HasDefaultValueSql("gen_random_uuid()")
                .ValueGeneratedOnAdd();

            entity.Property(e => e.Name)
                .HasColumnName("name")
                .HasColumnType("text")
                .IsRequired();

            entity.Property(e => e.NameNormalized)
                .HasColumnName("name_normalized")
                .HasColumnType("text")
                .IsRequired();

            entity.HasIndex(e => e.NameNormalized)
                .IsUnique()
                .HasDatabaseName("uq_category_name");
        });
    }

    private static void ConfigureCredentialCategory(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CredentialCategoryEntity>(entity =>
        {
            entity.ToTable("credential_category");

            entity.HasKey(e => new { e.CredentialId, e.CategoryId });

            entity.Property(e => e.CredentialId).HasColumnName("credential_id");
            entity.Property(e => e.CategoryId).HasColumnName("category_id");

            entity.HasOne(e => e.Credential)
                .WithMany(c => c.CredentialCategories)
                .HasForeignKey(e => e.CredentialId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Category)
                .WithMany(c => c.CredentialCategories)
                .HasForeignKey(e => e.CategoryId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
