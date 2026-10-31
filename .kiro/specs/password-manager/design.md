# Design Document

## Overview

The Password Manager is a single-user WPF desktop application on .NET 10 (current LTS) that stores service credentials in a PostgreSQL database, encrypted at rest under a key derived from a master password. The application follows a layered architecture with an MVVM presentation layer, an application/service layer that owns vault and session logic, an encryption component, and a data-access layer over PostgreSQL.

The central security invariants that shape this design are:

- The master password and master key are never persisted. Only a per-vault salt, the KDF parameters, and a verification value are stored (Requirements 1.3, 7.3).
- Every credential field written to the database is AES-256 authenticated ciphertext with a fresh random 96-bit nonce, unique with overwhelming probability within the safe per-key ceiling (~2^32 operations) (Requirements 7.1, 7.2, 7.5).
- The master key lives only in memory while unlocked and is wiped on lock and normal close, with best-effort wiping on catchable crash paths (uncatchable kills fall back to OS memory protection) (Requirements 3.2, 3.5, 3.6, 3.7).
- A master password change re-encrypts the entire vault atomically, with rollback on any failure (Requirements 8.5, 8.7).

### Key Technology Decisions

All packages below are either part of the .NET base class library (first-party, shipped with the runtime) or are official, actively maintained NuGet packages. No deprecated, abandoned, or unofficial packages are used.

| Concern | Decision | Official / Maintained? | Rationale |
|---------|----------|------------------------|-----------|
| Platform | .NET 10 WPF desktop app | First-party (Microsoft, current LTS) | Requested. LTS gives a supported, stable target. |
| UI / MVVM | WPF + `CommunityToolkit.Mvvm` | Official, Microsoft-maintained | Requested. Source-generated observable properties and relay commands; actively maintained by Microsoft. No abandoned MVVM framework (e.g. MVVM Light) is used. |
| Persistence | PostgreSQL via EF Core 10 + `Npgsql.EntityFrameworkCore.PostgreSQL` | Official, actively maintained (EF Core by Microsoft; the Npgsql EF provider by the Npgsql team) | Requested ORM-based persistence. A `DbContext` with entity mappings and `DbSet`s backs repositories and the unit of work; data access uses LINQ queries, EF change tracking, and EF transactions/migrations. All access is async and parameterized — EF parameterizes every query it generates, so the "no string interpolation of untrusted values" guarantee holds. The low-level `Npgsql` driver remains present as a transitive dependency via the EF provider. |
| Symmetric cipher | AES-256-GCM via `System.Security.Cryptography.AesGcm` | First-party (BCL) | Native authenticated encryption (AEAD): confidentiality + integrity in one primitive with no third-party crypto (Requirements 7.1, 7.4). |
| Key derivation | PBKDF2 via `System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2` (HMAC-SHA256) | First-party (BCL) | Native, no third-party KDF. HMAC-SHA256, ≥ 600000 iterations, per-vault salt ≥ 128 bits (Requirement 7.3). See the KDF note below. |
| Randomness | `System.Security.Cryptography.RandomNumberGenerator` | First-party (BCL) | Cryptographically secure salt and nonce generation (Requirements 1.2, 7.2). |
| Secure memory | `System.Security.Cryptography.CryptographicOperations.ZeroMemory` | First-party (BCL) | Zero/clear key byte arrays after use with a non-obsolete API; no reliance on deprecated secure-memory types. |
| Testing (PBT) | `FsCheck` (or `CsCheck`) | Both official/actively maintained | Property-based testing for cryptographic and logic correctness. Not implemented from scratch. |

### Key Derivation Function Note (why PBKDF2, not a memory-hard KDF)

Requirement 7.3 specifies **PBKDF2 with HMAC-SHA256 and at least 600000 iterations, with a per-vault salt of at least 128 bits**. This design satisfies that requirement exactly, using the built-in `Rfc2898DeriveBytes.Pbkdf2` static one-shot method.

.NET's base class library has **no built-in memory-hard KDF** (no native Argon2id or scrypt). Providing a memory-hard KDF would require a third-party package such as `Konscious.Security.Cryptography`, which is **unmaintained and was explicitly rejected**. PBKDF2 was therefore chosen deliberately: it is a standardized, FIPS-approved KDF available first-party in the runtime, it meets the stated requirement, and it introduces zero third-party cryptographic dependencies. The high iteration count (≥ 600000) is the mitigation for PBKDF2 not being memory-hard.

**Accepted risk:** because PBKDF2 is not memory-hard, choosing it over a memory-hard KDF (Argon2id/scrypt) leaves the derived key more exposed to GPU/ASIC-accelerated offline brute force *if* the per-vault salt and the verification value ever leak (for example, through direct database access). The ≥ 600000-iteration floor raises the per-guess cost and mitigates — but does not eliminate — this exposure, since memory-hard functions would additionally impose a memory-bandwidth cost that GPUs/ASICs cannot cheaply parallelize. This residual weakness is knowingly accepted as a consequence of the first-party / actively-maintained-package-only constraint.

**API note:** the design uses the static one-shot form `Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, outputLength)`. The instance-based `Rfc2898DeriveBytes` constructors are being marked obsolete in recent .NET ([SYSLIB0060](https://learn.microsoft.com/dotnet/fundamentals/syslib-diagnostics/syslib0060)) because their `GetBytes` streaming usage is non-standard; the static one-shot is the current recommended API. Content was rephrased for compliance with licensing restrictions.

## Architecture

```mermaid
graph TD
    subgraph Presentation["Presentation Layer (WPF + CommunityToolkit.Mvvm)"]
        Views["Views (XAML)"]
        VMs["ViewModels"]
    end
    subgraph Application["Application / Service Layer"]
        Session["SessionService (lock/unlock state machine)"]
        VaultSvc["CredentialService + CategoryService"]
        MasterSvc["MasterPasswordService (setup, unlock, change)"]
        IdleTimer["IdleTimeoutMonitor"]
    end
    subgraph Crypto["Encryption Component"]
        KDF["KeyDerivationService (PBKDF2/HMAC-SHA256)"]
        AEAD["FieldCipher (AES-256-GCM)"]
        KeyStore["MasterKeyHolder (in-memory, wipeable)"]
    end
    subgraph Data["Data-Access Layer (EF Core 10 + Npgsql provider)"]
        Ctx["VaultDbContext (DbSets + entity configs)"]
        Repos["Repositories (over DbSets)"]
        UoW["UnitOfWork (DbContext transaction / SaveChanges)"]
    end
    DB[("PostgreSQL")]

    Views <--> VMs
    VMs --> Session
    VMs --> VaultSvc
    VMs --> MasterSvc
    Session --> KeyStore
    IdleTimer --> Session
    MasterSvc --> KDF
    MasterSvc --> KeyStore
    VaultSvc --> AEAD
    AEAD --> KeyStore
    VaultSvc --> Repos
    MasterSvc --> Repos
    Repos --> Ctx
    Repos --> UoW
    UoW --> Ctx
    Ctx --> DB
```

### Layer Responsibilities

- **Presentation (MVVM):** Views are XAML with no logic beyond binding. ViewModels (built with `CommunityToolkit.Mvvm` `[ObservableProperty]` / `[RelayCommand]` source generators) expose commands and observable state (locked/unlocked, error messages, credential lists). ViewModels never touch the database or cipher directly; they call the application layer. Master passwords entered by the user are captured through `PasswordBox` and passed as `char[]`/`ReadOnlySpan<char>` that is cleared promptly after use.
- **Application/Service layer:** Owns the lock/unlock state machine, session lifetime, idle auto-lock, and orchestration of validation → encryption → persistence. Business rules (length limits, category uniqueness, atomic re-encryption) live here.
- **Encryption component:** Isolated so that no plaintext-to-ciphertext boundary is bypassed. All credential fields pass through `FieldCipher` before reaching a repository, and the repository layer accepts only opaque ciphertext value objects for credential fields (Requirement 7.6).
- **Data-access layer:** A `VaultDbContext` (EF Core `DbContext`) exposes a `DbSet` per table and holds the EF entity configurations (fluent mappings in `OnModelCreating`). Repositories are implemented over the `DbContext`: they wrap `DbSet` LINQ queries for reads and track entity changes for writes, and the Npgsql EF provider translates every query into parameterized SQL. A `UnitOfWork` wraps multi-statement operations (notably the master-password change) in a single database transaction via `DbContext.Database.BeginTransaction()`, with `SaveChanges` flushing tracked changes and the transaction committing or rolling back as a unit.

### Design boundary enforcing "no plaintext at rest"

The repository API for credentials accepts only `EncryptedField` value objects (an opaque struct wrapping nonce + ciphertext + tag), never a raw `string` for sensitive fields. Because the type system prevents passing a plaintext `string` where an `EncryptedField` is required, persisting an unencrypted sensitive field is a compile-time impossibility, and any runtime bypass attempt is rejected by `FieldCipher`/repository validation (Requirement 7.6).

## Components and Interfaces

### Encryption Component

```csharp
// Value object stored per encrypted field. Nonce is the AES-GCM IV (96-bit).
public readonly record struct EncryptedField(byte[] Nonce, byte[] Ciphertext, byte[] Tag);

// PBKDF2 parameters, persisted with the vault so it stays decryptable if defaults change.
public sealed record KdfParameters(int Iterations, int SaltLengthBytes, int KeyLengthBytes)
{
    // HMAC-SHA256, >= 600000 iterations, 16-byte (128-bit) salt, 32-byte (256-bit) key.
    public static readonly KdfParameters Default = new(Iterations: 600_000, SaltLengthBytes: 16, KeyLengthBytes: 32);
}

public interface IKeyDerivationService
{
    // Uses Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, keyLen).
    byte[] DeriveKey(ReadOnlySpan<char> masterPassword, byte[] salt, KdfParameters parameters);
    byte[] GenerateSalt(KdfParameters parameters);   // RandomNumberGenerator, >= 16 bytes
    KdfParameters Parameters { get; }
}

public interface IFieldCipher
{
    // Generates a fresh random 96-bit nonce per call via RandomNumberGenerator; returns ciphertext + tag.
    EncryptedField Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> key);
    // Throws IntegrityException on tag mismatch; never returns partial/altered data.
    byte[] Decrypt(EncryptedField field, ReadOnlySpan<byte> key);
}

public interface IMasterKeyHolder : IDisposable
{
    bool HasKey { get; }
    void SetKey(byte[] key);   // takes ownership of the buffer
    byte[] UseKey();           // returns reference for the crypto call
    void Wipe();               // CryptographicOperations.ZeroMemory
}
```

**PBKDF2 parameters (`KdfParameters`):** default `Iterations = 600000` (Requirement 7.3 minimum), `SaltLengthBytes = 16` (128 bits), `KeyLengthBytes = 32` (256-bit key for AES-256), `HashAlgorithmName.SHA256`. Iterations may be raised (never below 600000) if target hardware allows while keeping derivation within the timing budgets (setup ≤ 5 s per Requirement 1.7; unlock derivation ≤ 2 s per Requirement 2.4). Parameters are persisted alongside the salt so the vault remains decryptable if defaults change later.

**Nonce generation (Requirement 7.2):** `FieldCipher.Encrypt` draws a fresh 12-byte (96-bit) nonce from `RandomNumberGenerator` on every call. 96 bits is the standard AES-GCM nonce size (`AesGcm.NonceByteSizes`). Uniqueness here is **probabilistic, not guaranteed**: with random 96-bit nonces, distinct-nonce assurance follows the birthday bound. The well-established safe ceiling for AES-GCM with random 96-bit nonces is on the order of **2^32 encryptions under a single key**, at which point the cumulative collision probability remains negligibly small; this design treats **2^32 operations under one `Master_Key` as the safe ceiling**. A personal, single-user vault performs vastly fewer writes than this over its lifetime and will never realistically approach the bound, so 96-bit random nonces are safe here. Key rotation on master-password change (Requirement 8) generates a new salt and therefore a new `Master_Key`, which resets the nonce space and keeps operations comfortably under the ceiling. The nonce is stored with each field so it is available for decryption. The GCM tag uses the maximum 16-byte size (`AesGcm.TagByteSizes.MaxSize`).

**GCM random-nonce ceiling (Requirements 7.2, 8):** because nonces are random 96-bit values rather than a monotonic counter, the applicable limit is the ~2^32 encryptions-per-key birthday-bound safe ceiling described above. This ceiling far exceeds the realistic write volume of a single-user vault, so a nonce collision under one `Master_Key` is not a practical concern. Rotating the `Master_Key` on every master-password change (fresh salt → fresh key → fresh nonce space) is the mechanism that keeps the vault permanently under this limit.

**Verification value (Requirements 1.3, 2.5):** rather than storing the key, the vault stores an encrypted known constant (a fixed verification plaintext) produced under the derived key at setup. On unlock, the candidate key derived from the entered password authenticated-decrypts this verification value; a successful GCM tag check confirms the correct password, and a tag failure means an incorrect password. This proves key correctness without storing the key or password and without leaking key material — the attacker only ever sees AEAD ciphertext of a public constant. The verification constant is **fixed and public by design**; its known-plaintext exposure under AES-GCM is a conscious, accepted choice, because AES-256-GCM is not weakened by an attacker knowing the plaintext (there is no known-plaintext attack that recovers the key or forges tags), and the value carries no secret information.

**Master key handling (Requirements 3.2, 3.5, 3.6, 3.7):** `MasterKeyHolder` holds the 32-byte key in a `byte[]`. `Wipe()` calls `CryptographicOperations.ZeroMemory` over the buffer and drops the reference. Wipe is invoked deterministically on explicit lock, idle timeout, and normal shutdown (`Application.Exit`). For abnormal termination it is invoked on a **best-effort** basis only, via handlers registered on `AppDomain.CurrentDomain.ProcessExit`, `DispatcherUnhandledException`, and `AppDomain.UnhandledException` — i.e. only on *catchable* termination paths where the CLR still runs managed code (Requirement 3.6). These handlers do **not** run on uncatchable paths: `SIGKILL` / `TerminateProcess` (for example, Task Manager "End Task"), power loss, an OS crash, or `Environment.FailFast` all terminate the process without executing them, so wiping is **not guaranteed** on those paths (Requirement 3.7). On such paths the design relies on operating-system memory protections (process-isolated address space reclaimed by the OS on exit) and, at rest, full-disk encryption as the backstop; the vault ciphertext itself remains protected because the key was never persisted.

**Managed key buffer caveat (residual risk):** the master key lives in a managed `byte[]`, which the .NET garbage collector may relocate or copy during heap compaction. Because the GC can leave stale copies of the buffer's contents at the previous memory location, `CryptographicOperations.ZeroMemory` zeroes only the *current* buffer and cannot guarantee that every copy the GC may have made is also cleared. To reduce this exposure the design recommends **pinning** the key buffer for its lifetime (via `GCHandle.Alloc(buffer, GCHandleType.Pinned)` or a `fixed` region) so the GC does not move it, and minimizing intermediate copies of key material (prefer `Span<byte>` slices over the pinned buffer rather than allocating new arrays). This narrows but does not fully eliminate the window; the residual risk of a lingering key copy in managed memory is acknowledged and accepted for this threat model.

### Application / Service Layer

```csharp
public enum VaultState { Disconnected, NeedsSetup, Locked, LockedOut, Unlocked }

public interface ISessionService
{
    VaultState State { get; }
    event EventHandler<VaultState> StateChanged;
    UnlockResult Unlock(ReadOnlySpan<char> masterPassword);
    void Lock();
    void NotifyActivity();      // resets idle timer
}

public interface IMasterPasswordService
{
    SetupResult Setup(ReadOnlySpan<char> password, ReadOnlySpan<char> confirm);
    ChangeResult Change(ReadOnlySpan<char> current, ReadOnlySpan<char> newPw, ReadOnlySpan<char> confirm);
}

public interface ICredentialService
{
    Guid AddCredential(CredentialInput input);              // validates, encrypts, persists
    CredentialView GetCredential(Guid id);                  // decrypts
    void UpdateCredential(Guid id, CredentialInput input);
    void DeleteCredential(Guid id);                         // requires prior confirmation at VM layer
    IReadOnlyList<CredentialSummary> ListCredentials(Guid? categoryId = null);
    void AssignCategory(Guid credentialId, Guid? categoryId);
}

public interface ICategoryService
{
    Guid CreateCategory(string name);
    void DeleteCategory(Guid id);                           // association-preserving
    IReadOnlyList<Category> ListCategories();
}
```

### Presentation Layer (MVVM)

- `UnlockViewModel` — setup vs unlock prompt, validation messages, lockout countdown.
- `VaultViewModel` — credential list (service names only until selected), category filter, add/edit/delete commands, delete-confirmation dialog.
- `CredentialEditViewModel` — field-level validation feedback.
- `ChangeMasterPasswordViewModel` — current/new/confirm, progress indication during re-encryption.

ViewModels subscribe to `ISessionService.StateChanged` and clear all decrypted data from the UI when the state leaves `Unlocked`.

### Data-Access Layer

```csharp
public interface ICredentialRepository
{
    Guid Insert(CredentialRecord record);        // record holds EncryptedField columns only
    CredentialRecord Get(Guid id);
    IReadOnlyList<CredentialRecord> List(Guid? categoryId);
    void Update(CredentialRecord record);
    void Delete(Guid id);
}

public interface IVaultConfigRepository
{
    VaultConfig? Get();
    void Save(VaultConfig config);
}

public interface ICategoryRepository
{
    Guid Insert(Category category);
    bool ExistsByNormalizedName(string normalized);
    void Delete(Guid id);
    IReadOnlyList<Category> List();
}

public interface IUnitOfWork : IDisposable
{
    void Begin(); void Commit(); void Rollback();
}
```

These interface contracts are unchanged by the EF Core move; only their implementations change. Each repository is backed by `VaultDbContext` and its `DbSet`s, where EF entities map one-to-one to the `credential`, `vault_config`, `category`, and `credential_category` tables. Reads are LINQ queries over the relevant `DbSet` (for example, `List(categoryId)` queries the `credential_category` join entity); writes add/attach/update tracked entities, and `IUnitOfWork.Commit` flushes them with `SaveChanges` inside a `DbContext` transaction. EF change tracking plus `SaveChanges` replace the hand-written `INSERT`/`UPDATE`/`DELETE` SQL.

`CredentialRecord` carries `EncryptedField` values for service name, username, password, and (nullable) service address, never plaintext strings. The `EncryptedField` fields map to storage either as EF **owned types** (each `EncryptedField` owned by the `credential` entity, projected to its `_ct` / `_nonce` / `_tag` columns) or as three separate `byte[]` properties per field; either mapping produces the same column layout. The **"no plaintext at rest"** boundary is unchanged: the repository API still accepts only `EncryptedField` value objects for sensitive fields, so EF never receives — and therefore never persists — a raw plaintext `string` for a credential field.

### Database Connectivity and Retry (Requirement 9)

An `IDatabaseConnector` builds and configures the EF `DbContext` — constructing `DbContextOptions` (via `UseNpgsql`) and a pooled `DbContext` factory — and performs health checks through EF (`Database.CanConnect()` / `Database.OpenConnection()`):

- On startup it attempts to connect within a 10-second budget (Requirement 9.1). On success the session reports a ready-to-unlock state (Requirement 9.2).
- If connection fails, it retries up to 3 times with a fixed 5-second interval between attempts before surfacing the connection error and remaining in `Locked`/`Disconnected` (Requirements 9.3, 9.5).
- A lost connection detected mid-session transitions the session to `Disconnected` and surfaces a connection-lost error, regardless of the prior connected state; if the vault was `Unlocked`, the master key is wiped first (Requirement 9.4).
- The retry policy uses an injected clock so it is deterministically testable without real waits.

EF Core's built-in `EnableRetryOnFailure` (the Npgsql provider's execution strategy) MAY be enabled as a defense-in-depth transient-fault layer, but it does **not** replace the design's own policy: the explicit "initial attempt + 3 retries at a fixed 5-second interval driven by the injected clock" remains the contract verified by Property 23, so that policy is what governs the retry behavior and its test.

## Data Models

### Domain Model

```mermaid
erDiagram
    CATEGORY ||--o{ CREDENTIAL_CATEGORY : has
    CREDENTIAL ||--o{ CREDENTIAL_CATEGORY : tagged
    VAULT_CONFIG {
        int id
        bytea salt
        jsonb kdf_params
        bytea verify_nonce
        bytea verify_ciphertext
        bytea verify_tag
        int failed_attempts
        timestamptz lockout_until
    }
    CREDENTIAL {
        uuid id
        bytea service_name_ct
        bytea service_name_nonce
        bytea service_name_tag
        bytea username_ct
        bytea username_nonce
        bytea username_tag
        bytea password_ct
        bytea password_nonce
        bytea password_tag
        bytea service_address_ct
        bytea service_address_nonce
        bytea service_address_tag
        timestamptz created_at
        timestamptz updated_at
    }
    CATEGORY {
        uuid id
        text name
        text name_normalized
    }
    CREDENTIAL_CATEGORY {
        uuid credential_id
        uuid category_id
    }
```

### PostgreSQL Schema (EF Core model + DDL reference)

The schema is now owned by EF Core: the four tables are defined as EF entities (`VaultConfig`, `Credential`, `Category`, and the `CredentialCategory` join entity) with their fluent configuration in `VaultDbContext.OnModelCreating`. The logical schema is identical to the raw-SQL version below — same tables, columns, `CHECK` constraints, the case-insensitive `UNIQUE` on `name_normalized`, the composite primary key on the join table, and `ON DELETE CASCADE`. The fluent configuration maps each piece as follows:

- `vault_config` as a single-row entity with the `CHECK (id = 1)` single-row guard and the `service`-independent columns, configured via `ToTable(t => t.HasCheckConstraint("ck_vault_config_single_row", "id = 1"))`.
- `kdf_params` mapped to a `jsonb` column (`.HasColumnType("jsonb")`), still validated on load as described below.
- `credential` with the `service_address_all_or_none` all-or-none `CHECK` expressed via `ToTable(t => t.HasCheckConstraint(...))`, and `char_length` bounds on `category.name` likewise via `HasCheckConstraint`.
- `category.name_normalized` with a `UNIQUE` index via `HasIndex(c => c.NameNormalized).IsUnique()`.
- `credential_category` as a join entity with a composite key (`HasKey(e => new { e.CredentialId, e.CategoryId })`) and both relationships configured with `.OnDelete(DeleteBehavior.Cascade)`.

The SQL below is retained as a reference for the **target shape** the EF model produces; it is not executed directly. The actual schema is created by EF — `Database.Migrate()` (preferred, for versioned migrations) or `EnsureCreated()` — and schema initialization on startup runs through EF and remains **idempotent** (re-running against an already-initialized database makes no changes).

```sql
-- Reference DDL: the target shape produced by the EF Core model / migrations.
-- Single-row configuration for the vault (master password material).
CREATE TABLE vault_config (
    id                INTEGER PRIMARY KEY DEFAULT 1 CHECK (id = 1),
    salt              BYTEA        NOT NULL,           -- >= 16 bytes (128 bits), from RandomNumberGenerator
    kdf_params        JSONB        NOT NULL,           -- {"iterations":600000,"saltLengthBytes":16,"keyLengthBytes":32,"hash":"SHA256"}
    verify_nonce      BYTEA        NOT NULL,           -- 12-byte AES-GCM nonce
    verify_ciphertext BYTEA        NOT NULL,           -- AES-256-GCM Enc(known constant) under master key
    verify_tag        BYTEA        NOT NULL,           -- 16-byte GCM auth tag
    failed_attempts   INTEGER      NOT NULL DEFAULT 0,
    lockout_until     TIMESTAMPTZ  NULL,               -- non-null while locked out
    updated_at        TIMESTAMPTZ  NOT NULL DEFAULT now()
);

CREATE TABLE credential (
    id                   UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    -- Every sensitive field stored as (ciphertext, nonce, tag). No plaintext columns.
    service_name_ct      BYTEA NOT NULL,
    service_name_nonce   BYTEA NOT NULL,
    service_name_tag     BYTEA NOT NULL,
    username_ct          BYTEA NOT NULL,
    username_nonce       BYTEA NOT NULL,
    username_tag         BYTEA NOT NULL,
    password_ct          BYTEA NOT NULL,
    password_nonce       BYTEA NOT NULL,
    password_tag         BYTEA NOT NULL,
    service_address_ct   BYTEA NULL,                   -- optional field: all three columns null together
    service_address_nonce BYTEA NULL,
    service_address_tag  BYTEA NULL,
    created_at           TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at           TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT service_address_all_or_none CHECK (
        (service_address_ct IS NULL AND service_address_nonce IS NULL AND service_address_tag IS NULL)
        OR
        (service_address_ct IS NOT NULL AND service_address_nonce IS NOT NULL AND service_address_tag IS NOT NULL)
    )
);

CREATE TABLE category (
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    name            TEXT NOT NULL CHECK (char_length(name) BETWEEN 1 AND 50),
    name_normalized TEXT NOT NULL,                    -- lower(name) for case-insensitive uniqueness
    CONSTRAINT uq_category_name UNIQUE (name_normalized)
);

CREATE TABLE credential_category (
    credential_id UUID NOT NULL REFERENCES credential(id) ON DELETE CASCADE,
    category_id   UUID NOT NULL REFERENCES category(id)  ON DELETE CASCADE,
    PRIMARY KEY (credential_id, category_id)
);
```

**Notes on schema decisions:**
- Service name is stored encrypted even though it is displayed in the list; on unlock the list is populated by decrypting only the `service_name` fields (Requirements 5.1, 7.5). No plaintext label is stored, so the database contains only encrypted representations while locked.
- All credential field lengths (service name 1–100, username 1–255, password 1–255, service address 0–2048) are validated in the service layer *before* encryption; the database stores only opaque ciphertext, so length constraints cannot be enforced as SQL `CHECK`s on the encrypted columns.
- `name_normalized` with a UNIQUE constraint enforces case-insensitive category uniqueness at the database level (Requirement 6.3). Category names are not classified as sensitive credential data and are stored in plaintext for lookup/ordering.
- **`kdf_params` validation on load:** because the database is the assumed threat surface, the `KdfParameters` read from the `kdf_params` `jsonb` column are **validated before use**, not trusted blindly. On load the design enforces `iterations >= 600000`, a recognized hash name (`SHA256`), and sane salt/key lengths (salt `>= 16` bytes, key `== 32` bytes for AES-256). If any value is out of range or unrecognized (for example, a tampered row lowering iterations to weaken the KDF), the application **refuses to derive** the key and surfaces an error rather than proceeding with attacker-influenced parameters.
- `ON DELETE CASCADE` on `credential_category` implements category deletion that removes only the associations, leaving credentials intact (Requirement 6.6). Deleting a category row removes its association rows via cascade; the credentials themselves are never deleted.

## Lock / Unlock State Machine

The `SessionService` implements the following state machine. States correspond to `VaultState`.

```mermaid
stateDiagram-v2
    [*] --> Disconnected
    Disconnected --> NeedsSetup: connected AND no master config
    Disconnected --> Locked: connected AND master config exists
    Disconnected --> Disconnected: connect failed (retry up to 3x @ 5s)

    NeedsSetup --> Unlocked: setup succeeds
    NeedsSetup --> NeedsSetup: setup rejected (validation / mismatch)
    NeedsSetup --> Disconnected: connection lost (surface error)

    Locked --> Unlocked: correct password (verify value decrypts)
    Locked --> Locked: wrong password (increment counter)
    Locked --> LockedOut: 5th consecutive failure
    Locked --> Disconnected: connection lost (surface error)

    LockedOut --> Locked: 30s elapsed (reset counter to 0)
    LockedOut --> Disconnected: connection lost (surface error)

    Unlocked --> Locked: user lock action
    Unlocked --> Locked: idle timeout (default 300s)
    Unlocked --> Disconnected: connection lost (wipe key, surface error)
    Unlocked --> [*]: app close (key wiped)
    Locked --> [*]: app close
```

**Transition rules:**
- Entering `Locked` from `Unlocked` always wipes the master key first (Requirement 3.2).
- Empty or over-length unlock submissions are rejected before any derivation and do **not** touch the failed-attempt counter (Requirement 2.3).
- The failed-attempt counter and `lockout_until` are persisted in `vault_config` so a lockout survives an application restart.
- `LockedOut` rejects all unlock attempts until `now() >= lockout_until`, after which the counter resets to 0 (Requirements 2.7, 2.8).
- A lost database connection transitions the session to `Disconnected` and surfaces the connection-lost error **regardless of the prior connected state** (Requirement 9.4). From `Locked`, `LockedOut`, or `NeedsSetup` the transition simply surfaces the error and moves to `Disconnected` (no key is held). From `Unlocked` the master key is wiped first (via `MasterKeyHolder.Wipe()`) before moving to `Disconnected`; the security effect is identical to a lock (key removed from memory), and re-establishing the connection returns the session to `Locked`/`NeedsSetup` as appropriate.
- **Lockout clock trust:** the persisted lockout (`lockout_until` in `vault_config`) is compared against system time (`now()` / `timestamptz`), so the lockout enforcement trusts the system clock. A backward clock change could extend a lockout and a forward jump could shorten (or skip) it. This is an accepted assumption for this threat model, since a local user who controls the machine clock already controls the host.

**Idle auto-lock (Requirement 3.4):** `IdleTimeoutMonitor` tracks the timestamp of the last user activity (fed by `ISessionService.NotifyActivity`). "Activity" is defined precisely as **app-wide user input observed at the window/application level**: the main window subscribes to WPF tunneling input events — `PreviewKeyDown`, `PreviewMouseMove`, `PreviewMouseDown`, and `PreviewMouseWheel` — (equivalently, a single application-wide input hook via `InputManager.Current.PreProcessInput`) and each such event calls `NotifyActivity`. Because these are *preview* (tunneling) events observed at the top of the visual tree, any keyboard or mouse interaction anywhere inside the application window resets the timer. A timer with an injectable clock checks elapsed idle time; when it reaches the configured timeout (default 300 s), it invokes `Lock()`. The clock is injected so the rule is deterministically testable. Note the limitation: only input routed through the monitored WPF surface counts — input that does not reach these handlers (for example, activity in a separate OS window, or system-level events not delivered to the app's input pipeline) will not reset the timer, which is acceptable because such input does not indicate the user is actively using the vault UI.

**Key wipe on termination (Requirements 3.5, 3.6, 3.7):** normal exit wipes deterministically via `Application.Exit`. Abnormal termination is covered on a **best-effort** basis by handlers on `AppDomain.CurrentDomain.ProcessExit`, `DispatcherUnhandledException`, and `AppDomain.UnhandledException`, each calling `MasterKeyHolder.Wipe()` — but only on catchable paths where managed code still runs (Requirement 3.6). Uncatchable terminations — `SIGKILL` / `TerminateProcess` (Task Manager "End Task"), power loss, OS crash, and `Environment.FailFast` — do **not** invoke these handlers, so wiping is not guaranteed on those paths; the backstop is OS memory protection and full-disk encryption (Requirement 3.7). Consequently the corresponding tests can only verify that the registered handlers invoke `Wipe`; they cannot verify that wiping actually occurs on an uncatchable kill.

## Master Password Setup, Unlock, and Change

### Setup (Requirement 1)

1. Validate length (12–128) and confirmation match; reject and stay on prompt otherwise (Requirements 1.4–1.6).
2. Generate a 16-byte salt from `RandomNumberGenerator` (Requirement 1.2).
3. Derive the master key with PBKDF2/HMAC-SHA256 at ≥ 600000 iterations (Requirements 1.2, 7.3).
4. Encrypt the fixed verification constant under the key to produce the verification value (nonce, ciphertext, tag) (Requirement 1.3).
5. Persist salt, KDF params, and verification value; never persist password or key (Requirement 1.3).
6. Complete within 5 seconds and indicate success, then transition to `Unlocked` (Requirement 1.7).

### Unlock (Requirement 2)

1. Reject empty/over-length input without counting a failed attempt (Requirement 2.3).
2. Derive candidate key from entered password + stored salt within 2 seconds (Requirement 2.4).
3. Authenticated-decrypt the stored verification value with the candidate key.
   - Success → `Unlocked`, reset counter to 0 (Requirement 2.5).
   - Failure (GCM tag mismatch) → stay `Locked`, increment counter, show auth failure (Requirement 2.6).
4. On the 5th consecutive failure → `LockedOut` for 30 s, then re-enable and reset counter (Requirements 2.7, 2.8).

### Change (Requirement 8) — atomic re-encryption with rollback

```mermaid
sequenceDiagram
    participant U as User
    participant M as MasterPasswordService
    participant DB as VaultDbContext (EF transaction)
    U->>M: change(current, new, confirm)
    M->>M: verify current == active (else reject, unchanged)
    M->>M: validate new length 12-128 (else reject, unchanged)
    M->>M: derive newKey with new salt (PBKDF2)
    M->>DB: BeginTransaction()
    loop each credential
        M->>M: decrypt with oldKey, re-encrypt with newKey (fresh nonces)
        M->>DB: update tracked credential entity (any failure => throw)
    end
    M->>DB: update vault_config entity (new salt, new verify value)
    M->>DB: SaveChanges()
    alt all succeed
        M->>DB: Commit()
        M-->>U: success (old password no longer unlocks)
    else any failure
        M->>DB: Rollback()
        M-->>U: error (everything identical to before)
    end
```

The entire re-encryption runs inside a single EF Core transaction (`IUnitOfWork` over `DbContext.Database.BeginTransaction()`): the re-encrypted credential entities and the `vault_config` entity are updated through change tracking and flushed with `SaveChanges`, then the transaction commits. If any credential re-encryption or write fails, `SaveChanges`/commit is not reached and the transaction rolls back, leaving every credential, the salt, and the verification value — and therefore the effective master key — exactly as before (Requirements 8.5, 8.7). The old key is retained in memory until commit so remaining credentials can be decrypted during the operation; on successful commit the old key is wiped and replaced by the new key.

## Correctness Properties

*A property is a characteristic or behavior that should hold true across all valid executions of a system — essentially, a formal statement about what the system should do. Properties serve as the bridge between human-readable specifications and machine-verifiable correctness guarantees.*

### Property 1: Encryption round-trip preserves data

*For any* field value (arbitrary byte string) and *any* 256-bit key, decrypting the result of encrypting that value under that key with AES-256-GCM returns the original value unchanged.

**Validates: Requirements 4.6, 5.2, 5.4, 7.1**

### Property 2: No plaintext credential value at rest

*For any* credential written to the database, the persisted bytes of every stored field (ciphertext, nonce, tag columns) contain no occurrence of the plaintext of any of that credential's field values.

**Validates: Requirements 7.5, 7.1**

### Property 3: Nonce collision-freedom within the safe bound

*For any* sequence of up to 2^32 encryption operations performed under the same Master_Key, the 96-bit nonces generated from the CSPRNG are pairwise distinct with overwhelming probability; the design treats 2^32 operations under one key as the safe ceiling and rotates the key (via master-password change / re-encryption) before approaching it.

**Validates: Requirements 7.2**

### Property 4: Integrity failure yields no plaintext

*For any* encrypted field, if any byte of its ciphertext, nonce, or authentication tag is altered, authenticated decryption reports an integrity-verification failure, returns no plaintext or altered data, and the stored value is left unchanged.

**Validates: Requirements 5.3, 7.4**

### Property 5: KDF determinism, salt strength, and iteration floor

*For any* master password and salt, PBKDF2/HMAC-SHA256 derivation is deterministic (same inputs yield the same key); *for any* generated salt, its length is at least 128 bits, with generated salts distinct across derivations; and the configured iteration count is at least 600000.

**Validates: Requirements 1.2, 7.3**

### Property 6: Master password length validation

*For any* candidate master password submitted during setup or change, the operation is accepted only if the password length is between 12 and 128 characters inclusive; otherwise it is rejected and the stored master material (salt, verification value) is unchanged.

**Validates: Requirements 1.4, 8.3**

### Property 7: Setup confirmation match

*For any* pair of a password and a confirmation entry, master password setup succeeds only when the two entries are identical and the password length is valid; otherwise setup is rejected and no master password is configured.

**Validates: Requirements 1.5, 1.6**

### Property 8: Master material is never stored in plaintext

*For any* master password, after setup completes the persisted verification record is authenticated ciphertext of the fixed verification constant and contains neither the master password nor the master key bytes.

**Validates: Requirements 1.3**

### Property 9: Unlock verification and attempt counter

*For any* configured vault and *any* candidate password, the unlock transitions to the unlocked state and resets the failed-attempt counter to zero if and only if the candidate password equals the configured master password; otherwise the vault stays locked and the failed-attempt counter increases by exactly one.

**Validates: Requirements 2.5, 2.6**

### Property 10: Empty or over-length unlock input is not a failed attempt

*For any* empty or over-128-character unlock submission, the vault rejects it with a validation message and the failed-attempt counter is unchanged.

**Validates: Requirements 2.3**

### Property 11: Lockout after five consecutive failures

*For any* sequence of unlock attempts, the vault enters the locked-out state exactly when five consecutive failed attempts occur, rejects further attempts until the 30-second lockout elapses, and resets the failed-attempt counter to zero when the lockout period expires.

**Validates: Requirements 2.7, 2.8**

### Property 12: Idle timeout auto-locks

*For any* sequence of activity and idle-time advances under a controlled clock, the vault transitions to the locked state exactly when the elapsed time since the last user activity reaches the configured inactivity timeout (default 300 s).

**Validates: Requirements 3.4**

### Property 13: Master key is wiped on lock

*For any* master key held in memory, after a lock transition the key holder reports no key present and its backing buffer contains only zero bytes.

**Validates: Requirements 3.2, 3.5, 3.6**

### Property 14: Credential field validation

*For any* credential input, saving is accepted if and only if the service name, username, and password are each non-whitespace and within their maximum lengths (100 / 255 / 255) and the optional service address is within 2048 characters; when rejected, the reported invalid field corresponds to a field that actually violates its rule.

**Validates: Requirements 4.1, 4.2, 4.3, 4.4, 4.5, 5.5**

### Property 15: Rejected edit preserves the stored credential

*For any* stored credential and *any* invalid edit — specifically including an edit that makes a required field (service name, username, or password) empty or whitespace-only, or that makes any field exceed its maximum length (100 / 255 / 255 / 2048) — saving the edit is rejected on the **edit path**, the reported invalid field corresponds to a field that actually violates its rule, and the persisted credential record is byte-for-byte identical to its value before the save.

**Validates: Requirements 5.5**

### Property 16: Category name length validation

*For any* submitted category name, creation succeeds only if the name length is between 1 and 50 characters inclusive; otherwise it is rejected and existing categories are unchanged.

**Validates: Requirements 6.1, 6.2**

### Property 17: Case-insensitive category uniqueness

*For any* existing category name and *any* candidate name that equals it under case-insensitive comparison, creating the candidate is rejected.

**Validates: Requirements 6.3**

### Property 18: Listing by category returns exactly the associated set

*For any* set of credentials with arbitrary category assignments and *any* category, listing credentials for that category returns exactly the credentials associated with it (and an empty list when none are associated).

**Validates: Requirements 4.8, 6.5**

### Property 19: Deleting a category preserves its credentials

*For any* category containing credentials, deleting the category removes only the category associations while retaining every affected credential in the vault.

**Validates: Requirements 6.6**

### Property 20: Master password change requires the correct current password

*For any* re-entered current password, a master password change proceeds only if it equals the active master password; otherwise the change is rejected and the salt, verification value, and master key remain unchanged.

**Validates: Requirements 8.2**

### Property 21: Master password change rotates the key

*For any* successful change from an old password to a new valid password, unlocking with the new password succeeds and unlocking with the old password fails, and the new salt differs from the prior salt.

**Validates: Requirements 8.4, 8.6**

### Property 22: Atomic re-encryption rolls back on failure

*For any* vault and *any* failure injected at any point during a master password change re-encryption, the resulting persisted state (all credentials, salt, verification value) is identical to the pre-change state, and the old password still unlocks the vault.

**Validates: Requirements 8.5, 8.7**

### Property 23: Connection retry policy

*For any* number of consecutive connection failures, the application makes at most the initial attempt plus 3 retries spaced at the fixed 5-second interval, and surfaces the connection error only after the retries are exhausted.

**Validates: Requirements 9.5**

### Property 24: Write failure preserves persisted data

*For any* database write that fails, the operation surfaces an error, does not indicate success, and leaves the previously persisted vault data unchanged.

**Validates: Requirements 9.6**

## Error Handling

| Condition | Handling | Requirement |
|-----------|----------|-------------|
| Master password fails validation (length / confirm) | Reject, keep user on prompt, show specific message | 1.4, 1.6 |
| Empty / over-length unlock input | Validation message, do not count as failed attempt | 2.3 |
| Wrong master password | Stay locked, increment counter, auth-failure message | 2.6 |
| 5 consecutive failures | Enter `LockedOut`, block attempts for 30 s, then reset | 2.7, 2.8 |
| Decryption integrity failure | Throw `IntegrityException`, show "could not be decrypted", return no data, leave stored value unchanged | 5.3, 7.4 |
| Invalid credential field on save | Reject save, identify invalid field, retain stored credential | 4.2–4.5, 5.5 |
| Attempt to write an unencrypted field | Type boundary + `FieldCipher`/repository rejects the write and reports an error | 7.6 |
| Duplicate category name (case-insensitive) | Reject via DB unique constraint on `name_normalized` + pre-check, show "already exists" | 6.3 |
| Change: wrong current password | Reject, keep key / salt / verification value unchanged | 8.2 |
| Change: re-encryption failure | Roll back transaction, restore all prior state, report failure | 8.5, 8.7 |
| Connection cannot be established | Retry 3× at 5 s, then error, remain locked | 9.3, 9.5 |
| Connection lost mid-session | Handle from any prior connected state (`NeedsSetup` / `Locked` / `LockedOut` / `Unlocked`); surface connection-lost error, wipe the master key if unlocked, transition to `Disconnected` | 9.4 |
| Database write failure | Error message, no success signal, preserve prior data (transaction rollback) | 9.6 |

**Cross-cutting principles:**
- All credential writes and the master-password change occur inside EF Core transactions (`DbContext.Database.BeginTransaction()` + `SaveChanges`) so failures leave the vault unchanged.
- Cryptographic failures never leak partial plaintext; key buffers are zeroed via `CryptographicOperations.ZeroMemory` on error paths.
- User-facing messages state what happened without revealing whether a password was "close"; all wrong-password cases are treated identically.

## Testing Strategy

This feature is well suited to property-based testing because its core is pure, input-varying logic: an AEAD cipher (`AesGcm`), a KDF (PBKDF2), validation functions, and deterministic state machines (lock/unlock, lockout, idle, retry). These have universal "for all inputs …" properties that benefit from randomized coverage. Infrastructure-bound behavior (PostgreSQL connectivity) is covered by integration tests, and hardware-dependent timing/setup checks by smoke tests.

### Property-Based Tests

- **Library:** [`FsCheck`](https://fscheck.github.io/FsCheck/) (or [`CsCheck`](https://github.com/AnthonyLloyd/CsCheck)) — both are official, actively maintained .NET property-based testing libraries. Property-based testing is **not** implemented from scratch.
- **Iterations:** each property test runs a **minimum of 100** generated cases (the default for both libraries; raised where cheap).
- **Tagging:** each property test carries a comment in the form
  `// Feature: password-manager, Property {number}: {property_text}`
  linking it to the property in this document.
- **Coverage:** one property-based test per correctness property (Properties 1–24). Cryptographic properties (1–5, 8) exercise the real `AesGcm`/PBKDF2 code. Validation and state-machine properties (6–7, 9–22) use in-memory fakes of the (unchanged) repository interfaces and an injectable clock so 100+ iterations run cheaply and deterministically — these fakes implement `ICredentialRepository`/`IVaultConfigRepository`/`ICategoryRepository`/`IUnitOfWork` directly and do not involve EF Core. The atomic-rollback property (22) and write-failure property (24) use a fault-injecting fake repository/unit-of-work. The connection-retry property (23) uses a fake connector plus a fake clock so no real time elapses.

Notable generators:
- Credential inputs: strings spanning under/at/over the length boundaries (100 / 255 / 2048) and whitespace-only strings, to exercise Property 14.
- Master passwords: strings around the 12 and 128 boundaries, to exercise Properties 6–7.
- Tampering: for Property 4, flip one random byte in the ciphertext, nonce, or tag.
- Unlock sequences: random interleavings of correct/incorrect attempts, to exercise Properties 9 and 11.

### Unit / Example Tests

Focused example tests cover behavior that does not vary meaningfully with input:
- Prompt for master password creation when no config exists (Requirement 1.1).
- Start in `Locked` when a master password is configured (Requirement 2.1).
- No decrypted data shown while locked; credential access denied while locked (Requirements 2.2, 3.3).
- Lock action transitions to `Locked` (Requirement 3.1).
- Confirmation message on successful save (Requirement 4.7).
- List shows a service-name entry per stored credential while unlocked (Requirement 5.1).
- Delete requires confirmation, then removes from DB and list (Requirements 5.6, 5.7).
- Rejecting a write of an unencrypted field object (Requirement 7.6).
- `Application.Exit`, `ProcessExit`, and unhandled-exception handlers invoke `MasterKeyHolder.Wipe` (Requirements 3.5, 3.6). These tests verify only that the registered handlers call `Wipe`; they **cannot** verify wiping on an uncatchable kill (`SIGKILL` / `TerminateProcess` / power loss / OS crash / `Environment.FailFast`), which by definition does not run managed handlers (Requirement 3.7).
- Rejecting an **edit** that empties or whitespaces a required field, or that oversizes any field, leaves the stored credential unchanged (edit path of Requirement 5.5; complements the add-path coverage in Property 14 and is covered by Property 15).
- Change initiation available only while unlocked (Requirement 8.1).

### Integration Tests

Integration tests exercise the real `VaultDbContext` (EF Core) against a disposable **real PostgreSQL** instance via [Testcontainers](https://dotnet.testcontainers.org/). A real PostgreSQL instance is preferred over the EF Core in-memory provider because the in-memory provider does **not** enforce the `CHECK` constraints (single-row `id = 1`, service-address all-or-none, category-name length) or the `UNIQUE` index on `name_normalized`, so only a real database validates the schema guarantees this design depends on. Against that instance:
- Connect within the 10 s budget and reach ready-to-unlock (Requirements 9.1, 9.2).
- Connection failure surfaces an error and stays locked (Requirement 9.3).
- Connection loss transitions to `Disconnected` and surfaces the error from any prior connected state, wiping the master key if the vault was unlocked (Requirement 9.4).
- End-to-end: setup → add credential → lock → unlock → read back, confirming persistence and encryption at rest.

### Smoke / Timing Tests

Single-execution checks for hardware-dependent budgets with the chosen PBKDF2 iteration count:
- Setup completes within 5 seconds (Requirement 1.7).
- Candidate-key derivation completes within 2 seconds (Requirement 2.4).
- Category association write completes within 2 seconds (Requirement 6.4).

If these budgets are not met on target hardware, the PBKDF2 iteration count is tuned (never below the 600000 floor from Requirement 7.3) and the smoke tests re-run.

## Requirements Traceability

| Requirement | Design coverage |
|-------------|-----------------|
| 1 Master password setup | Setup flow; `MasterPasswordService`; Properties 5, 6, 7, 8; example 1.1; smoke 1.7; `vault_config` schema |
| 2 Unlocking | Unlock flow; state machine; Properties 9, 10, 11; examples 2.1, 2.2; smoke 2.4 |
| 3 Locking | State machine; `IdleTimeoutMonitor`; `MasterKeyHolder` (best-effort crash wipe, 3.6/3.7); Properties 12, 13; examples 3.1, 3.3, 3.5, 3.6/3.7 |
| 4 Adding a credential | `CredentialService`; `FieldCipher`; Properties 1, 2, 14, 18; example 4.7 |
| 5 Viewing / editing | `CredentialService`; Properties 1, 4, 14, 15; examples 5.1, 5.6, 5.7 |
| 6 Categorizing | Category schema + `credential_category`; Properties 16, 17, 18, 19; smoke 6.4 |
| 7 Encryption at rest | Encryption component; Properties 1, 2, 3, 4, 5, 8; example 7.6 |
| 8 Master password change | Change flow (atomic transaction); Properties 6, 20, 21, 22; example 8.1 |
| 9 Database connectivity | Data-access layer, retry policy; Properties 23, 24; integration 9.1–9.4 |
