using Microsoft.EntityFrameworkCore;
using PasswordManager.DataAccess.Entities;

namespace PasswordManager.DataAccess;

public sealed class VaultDbContext : DbContext
{
    public VaultDbContext(DbContextOptions<VaultDbContext> options)
        : base(options)
    {
    }

    public DbSet<VaultConfigEntity> VaultConfigs => Set<VaultConfigEntity>();

    public DbSet<CredentialEntity> Credentials => Set<CredentialEntity>();

    public DbSet<CategoryEntity> Categories => Set<CategoryEntity>();

    public DbSet<CredentialCategoryEntity> CredentialCategories => Set<CredentialCategoryEntity>();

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

            entity.Property(e => e.Id)
                .HasColumnName("id")
                .ValueGeneratedNever()
                .HasDefaultValue(1);

            entity.Property(e => e.Salt)
                .HasColumnName("salt")
                .HasColumnType("bytea")
                .IsRequired();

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

            MapRequiredField(entity.Property(e => e.ServiceNameCt), "service_name_ct");
            MapRequiredField(entity.Property(e => e.ServiceNameNonce), "service_name_nonce");
            MapRequiredField(entity.Property(e => e.ServiceNameTag), "service_name_tag");

            MapRequiredField(entity.Property(e => e.UsernameCt), "username_ct");
            MapRequiredField(entity.Property(e => e.UsernameNonce), "username_nonce");
            MapRequiredField(entity.Property(e => e.UsernameTag), "username_tag");

            MapRequiredField(entity.Property(e => e.PasswordCt), "password_ct");
            MapRequiredField(entity.Property(e => e.PasswordNonce), "password_nonce");
            MapRequiredField(entity.Property(e => e.PasswordTag), "password_tag");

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

    private static void MapRequiredField(
        Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<byte[]> property,
        string columnName) =>
        property.HasColumnName(columnName).HasColumnType("bytea").IsRequired();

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
