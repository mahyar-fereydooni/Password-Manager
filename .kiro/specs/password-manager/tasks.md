# Implementation Plan: Password Manager

## Overview

This plan builds the .NET 10 WPF password manager incrementally, milestone by milestone, so that each milestone delivers a coherent, demonstrable increment that builds on the previous one. The order front-loads the security core (encryption engine) and its persistence, then reaches the first user-visible MVP at Milestone 3 (set master password + unlock/lock a vault), the second MVP at Milestone 4 (store and retrieve encrypted credentials), and layers categorization, locking hardening, master-password change, and the full WPF UI on top.

Implementation language is **C# on .NET 10 WPF** (the design specifies concrete C# types, so no language selection is required). Every dependency is either first-party (.NET BCL) or an official, actively maintained NuGet package: `CommunityToolkit.Mvvm` for the UI, **EF Core 10 + `Npgsql.EntityFrameworkCore.PostgreSQL`** (official/maintained — EF Core by Microsoft, the Npgsql EF provider by the Npgsql team) for persistence, and `FsCheck` (or `CsCheck`) for property tests. No unmaintained or unofficial packages are introduced anywhere.

Property-based test tasks are marked optional with `*` and each carries the design's required tag comment:
`// Feature: password-manager, Property {number}: {property_text}`. All 24 correctness properties are covered by at least one property-based test task.

## Tasks

### Milestone 0 — Project scaffolding & foundations

_Goal: a compiling, DI-wired .NET 10 WPF solution with the layered project layout, official package references, PostgreSQL connection configuration, and a working test project. Nothing user-facing yet, but every later milestone builds on this._

- [x] 1. Create solution structure and layered projects
  - [x] 1.1 Create the .NET 10 WPF solution and project layout
    - Create solution with projects: `PasswordManager.Presentation` (WPF app), `PasswordManager.Application` (services), `PasswordManager.Encryption` (crypto component), `PasswordManager.DataAccess` (EF Core / `DbContext` + repositories), and a shared `PasswordManager.Domain` for value objects/records
    - Set all projects to target .NET 10; presentation project is `net10.0-windows` with `<UseWPF>true</UseWPF>`
    - Establish project references matching the layered architecture (Presentation → Application → Encryption + DataAccess → Domain); no reverse references
    - _Requirements: 1, 7 (architecture); Design: Architecture, Layer Responsibilities_

  - [x] 1.2 Add official/maintained package references
    - Add `CommunityToolkit.Mvvm` to the presentation project
    - Add `Microsoft.EntityFrameworkCore` and `Npgsql.EntityFrameworkCore.PostgreSQL` (which brings the low-level `Npgsql` driver in transitively) to the data-access project
    - Do not add any deprecated/unofficial packages (no MVVM Light, no Konscious.Security.Cryptography); crypto and KDF come from the BCL only
    - _Requirements: 6, 7, 9; Design: Key Technology Decisions_

  - [x] 1.3 Create the test project with the property-based testing library
    - Create `PasswordManager.Tests` referencing the non-WPF projects
    - Add a test runner (xUnit) and the official property-based library `FsCheck` (or `CsCheck`); configure a default of at least 100 generated cases per property
    - Add a placeholder passing test to confirm the harness runs
    - _Requirements: 7; Design: Testing Strategy_

- [x] 2. Wire dependency injection and configuration
  - [x] 2.1 Set up DI container and service registration skeleton
    - Configure a host/DI container (`Microsoft.Extensions.DependencyInjection` / `Microsoft.Extensions.Hosting`, first-party) in the WPF `App` startup
    - Register interface-to-implementation bindings as empty/stub registrations for `IKeyDerivationService`, `IFieldCipher`, `IMasterKeyHolder`, `ISessionService`, `IMasterPasswordService`, `ICredentialService`, `ICategoryService`, repositories, `IUnitOfWork`, and `IDatabaseConnector` (implementations filled in later milestones)
    - _Requirements: architecture; Design: Components and Interfaces_

  - [x] 2.2 Add PostgreSQL connection configuration and an injectable clock abstraction
    - Add configuration (`appsettings.json` + options binding) for the PostgreSQL connection string and tunable settings (idle timeout default 300s, lockout duration 30s, connect budget 10s, retry count 3, retry interval 5s)
    - Define and register an `IClock` abstraction (default = system clock) so timeouts, lockout, idle, and retry are deterministically testable
    - _Requirements: 2.7, 3.4, 9.1, 9.5; Design: Database Connectivity and Retry, Idle auto-lock, Lockout clock trust_

### Milestone 1 — Core encryption engine (the security heart)

_Goal: the isolated, unit-testable cryptographic core. No database, no UI. At the end, the AEAD cipher, KDF, and wipeable key holder are proven correct by property tests. Depends on Milestone 0._

- [x] 3. Implement encryption value objects and KDF
  - [x] 3.1 Implement `EncryptedField` and `KdfParameters`
    - Add `readonly record struct EncryptedField(byte[] Nonce, byte[] Ciphertext, byte[] Tag)` in Domain
    - Add `sealed record KdfParameters(int Iterations, int SaltLengthBytes, int KeyLengthBytes)` with `Default = (600_000, 16, 32)` and a `Validate()` that enforces `Iterations >= 600000`, `SaltLengthBytes >= 16`, `KeyLengthBytes == 32`, hash = SHA256; reject and throw on out-of-range/unrecognized values (kdf_params tamper defense)
    - _Requirements: 7.3; Design: Encryption Component, kdf_params validation on load_

  - [x] 3.2 Implement `IKeyDerivationService` (PBKDF2/HMAC-SHA256)
    - `DeriveKey` uses `Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, keyLen)` (static one-shot)
    - `GenerateSalt` uses `RandomNumberGenerator` and returns `>= 16` bytes; validate `KdfParameters` before deriving
    - _Requirements: 1.2, 7.3; Design: Key Derivation Function Note_

  - [x]* 3.3 Write property test for KDF determinism, salt strength, and iteration floor
    - `// Feature: password-manager, Property 5: KDF determinism, salt strength, and iteration floor`
    - **Property 5** — same (password, salt, params) yields identical key; generated salts are `>= 128` bits and distinct across derivations; configured iterations `>= 600000`
    - **Validates: Requirements 1.2, 7.3**

- [x] 4. Implement the AEAD field cipher
  - [x] 4.1 Implement `IFieldCipher` (AES-256-GCM)
    - `Encrypt` draws a fresh 12-byte (96-bit) nonce from `RandomNumberGenerator` per call, uses `AesGcm` with a 16-byte tag, returns `EncryptedField`
    - `Decrypt` throws an `IntegrityException` on tag mismatch, never returns partial/altered data
    - Reject any attempt to persist a raw plaintext sensitive field: the repository boundary accepts only `EncryptedField` (enforced by type), and `FieldCipher`/repository validation rejects a bypass at runtime
    - _Requirements: 7.1, 7.2, 7.4, 7.6; Design: Encryption Component, Design boundary enforcing "no plaintext at rest"_

  - [ ]* 4.2 Write property test for encryption round-trip
    - `// Feature: password-manager, Property 1: Encryption round-trip preserves data`
    - **Property 1** — for any byte string and any 256-bit key, `Decrypt(Encrypt(v)) == v`
    - **Validates: Requirements 4.6, 5.2, 5.4, 7.1**

  - [ ]* 4.3 Write property test for nonce collision-freedom within the safe bound
    - `// Feature: password-manager, Property 3: Nonce collision-freedom within the safe bound`
    - **Property 3** — over a large sampled sequence of encryptions under one key, generated 96-bit nonces are pairwise distinct (sampled well below the 2^32 ceiling); documents the ceiling/rotation strategy
    - **Validates: Requirements 7.2**

  - [ ]* 4.4 Write property test for integrity failure yielding no plaintext
    - `// Feature: password-manager, Property 4: Integrity failure yields no plaintext`
    - **Property 4** — flipping any byte of ciphertext, nonce, or tag causes decryption to report an integrity failure, return no data, and leave the stored value unchanged
    - **Validates: Requirements 5.3, 7.4**

- [x] 5. Implement the wipeable master key holder
  - [x] 5.1 Implement `IMasterKeyHolder`
    - Hold the 32-byte key in a `byte[]`; `SetKey` takes ownership; `UseKey` returns the buffer for crypto calls; `Wipe` calls `CryptographicOperations.ZeroMemory` and drops the reference; `HasKey` reflects state
    - Pin the key buffer for its lifetime (`GCHandle.Alloc(..., Pinned)`) and minimize intermediate copies (per the managed-buffer residual-risk note)
    - _Requirements: 3.2, 3.5, 3.6; Design: Master key handling, Managed key buffer caveat_

  - [ ]* 5.2 Write property test for master key wiped on lock/wipe
    - `// Feature: password-manager, Property 13: Master key is wiped on lock`
    - **Property 13** — after `Wipe()`, `HasKey` is false and the backing buffer contains only zero bytes
    - **Validates: Requirements 3.2, 3.5, 3.6**

  - [ ]* 5.3 Write property test that master material is never stored in plaintext
    - `// Feature: password-manager, Property 8: Master material is never stored in plaintext`
    - **Property 8** — after producing the verification record for any master password, the persisted verify bytes are authenticated ciphertext of the fixed constant and contain neither the password nor the key bytes (exercises the setup verification-value production against real AesGcm/PBKDF2)
    - **Validates: Requirements 1.3**

- [x] 6. Checkpoint — encryption core
  - Ensure all tests pass, ask the user if questions arise.

### Milestone 2 — Database schema & data access

_Goal: the PostgreSQL schema defined via the EF Core model, repositories and a UnitOfWork over a `VaultDbContext` (LINQ queries + EF change tracking, EF transactions), and a resilient connector. At the end, encrypted records can be persisted and read back through EF — which still emits parameterized SQL. Depends on Milestone 1 (EncryptedField) and Milestone 0 (config/clock)._

- [x] 7. Create the database schema
  - [x] 7.1 Define the EF Core entity model and `VaultDbContext`
    - Define the EF entity model (`VaultConfig`, `Credential`, `Category`, and the `CredentialCategory` join entity) and the `VaultDbContext` with fluent `OnModelCreating` configuration producing the same logical schema: single-row `CHECK (id = 1)` guard on `vault_config`, the `service_address_all_or_none` CHECK on `credential`, the `category.name` 1–50 `char_length` CHECK, a UNIQUE index on `name_normalized`, the composite PK + `ON DELETE CASCADE` on the `CredentialCategory` join entity, and `jsonb` mapping for `kdf_params`
    - Provide idempotent startup schema initialization through EF (`Database.Migrate()` or `EnsureCreated()`)
    - Replace the prior raw-Npgsql schema init (`VaultSchema.cs` / `NpgsqlSchemaInitializer.cs`) — the hand-written DDL no longer matches this task and must give way to the EF model/`DbContext`
    - _Requirements: 1.3, 6.3, 6.6, 7.5; Design: PostgreSQL Schema (EF Core model + DDL reference), Notes on schema decisions_

- [x] 8. Implement repositories, unit of work, and connector
  - [x] 8.1 Implement `IUnitOfWork` over the `VaultDbContext`
    - Implement `Begin`/`Commit`/`Rollback` via `DbContext.Database.BeginTransaction()` plus `SaveChanges`; all repositories share the same `DbContext` and so participate in the ambient transaction
    - _Requirements: 8.5, 9.6; Design: Data-Access Layer_

  - [x] 8.2 Implement `ICredentialRepository`, `IVaultConfigRepository`, `ICategoryRepository`
    - Implement the repositories over the `VaultDbContext` `DbSet`s with LINQ queries and EF change tracking (EF generates parameterized SQL; no raw string interpolation of values); `CredentialRecord`/entities carry `EncryptedField` columns (EF owned types or separate `byte[]` ct/nonce/tag properties), never plaintext strings
    - Category repo exposes `ExistsByNormalizedName` and stores `name_normalized = lower(name)`
    - _Requirements: 4.6, 5.4, 6.1, 7.5, 7.6; Design: Data-Access Layer_

  - [x] 8.3 Implement `IDatabaseConnector` with connect budget and retry policy
    - Build and configure the EF `DbContext` (`DbContextOptions` via `UseNpgsql`, pooled context factory) and health-check via EF (`Database.CanConnect()` / `Database.OpenConnection()`); attempt connect within a 10s budget; on failure retry up to 3 times at a fixed 5s interval using the injected `IClock`; surface the connection error only after retries are exhausted
    - Expose a health/connection-lost signal used later by the session state machine
    - _Requirements: 9.1, 9.2, 9.3, 9.5; Design: Database Connectivity and Retry_

  - [ ]* 8.4 Write property test for the connection retry policy
    - `// Feature: password-manager, Property 23: Connection retry policy`
    - **Property 23** — for any number of consecutive failures, at most initial attempt + 3 retries occur at the fixed 5s interval (fake connector + fake clock, no real waits), and the error surfaces only after retries are exhausted
    - **Validates: Requirements 9.5**

  - [ ]* 8.5 Write property test for write-failure preserving persisted data
    - `// Feature: password-manager, Property 24: Write failure preserves persisted data`
    - **Property 24** — for any injected write failure, the operation surfaces an error, never signals success, and the previously persisted data is unchanged (fault-injecting fake repo/transaction)
    - **Validates: Requirements 9.6**

  - [ ]* 8.6 Write property test that no plaintext credential value is stored at rest
    - `// Feature: password-manager, Property 2: No plaintext credential value at rest`
    - **Property 2** — for any credential written, the persisted bytes of every stored field contain no occurrence of any field's plaintext
    - **Validates: Requirements 7.5, 7.1**

- [x] 9. Checkpoint — data access
  - Ensure all tests pass, ask the user if questions arise.

### Milestone 3 — Master password setup & unlock (FIRST DEMONSTRABLE MVP)

_Goal: a user can set a master password and unlock/lock the vault. Depends on Milestones 1 and 2. This is the first MVP increment._

- [x] 10. Implement master password setup
  - [x] 10.1 Implement `MasterPasswordService.Setup`
    - Validate length (12–128) and confirmation match; on failure reject and leave master material unchanged
    - Generate 16-byte salt, derive key (PBKDF2 ≥ 600000), encrypt the fixed verification constant, persist salt + kdf_params + verification value; never persist password/key; transition to `Unlocked` on success
    - _Requirements: 1.2, 1.3, 1.4, 1.5, 1.6; Design: Setup (Requirement 1), Verification value_

  - [ ]* 10.2 Write property test for master password length validation
    - `// Feature: password-manager, Property 6: Master password length validation`
    - **Property 6** — accepted only if length is 12–128 inclusive; otherwise rejected and stored master material unchanged
    - **Validates: Requirements 1.4, 8.3**

  - [ ]* 10.3 Write property test for setup confirmation match
    - `// Feature: password-manager, Property 7: Setup confirmation match`
    - **Property 7** — setup succeeds only when confirmation equals password and length is valid; otherwise rejected and no master password configured
    - **Validates: Requirements 1.5, 1.6**

- [x] 11. Implement the session state machine and unlock
  - [x] 11.1 Implement `ISessionService` states and unlock flow
    - Implement `VaultState` machine (Disconnected, NeedsSetup, Locked, LockedOut, Unlocked) with `StateChanged` event
    - `Unlock`: reject empty/over-128 input without counting a failure; derive candidate key; authenticated-decrypt the verification value; success → `Unlocked` + reset counter; failure → stay `Locked` + increment counter + auth-failure message
    - `Lock`: wipe the master key first, then transition to `Locked`
    - Startup routing: connected + no config → `NeedsSetup`; connected + config → `Locked`
    - _Requirements: 2.1, 2.2, 2.3, 2.4, 2.5, 2.6, 3.1, 3.2, 3.3; Design: Lock / Unlock State Machine, Unlock (Requirement 2)_

  - [x] 11.2 Implement persisted failed-attempt counter and lockout
    - Persist `failed_attempts` and `lockout_until` in `vault_config`; on 5th consecutive failure enter `LockedOut` for 30s; reject attempts until `now() >= lockout_until` (injected clock), then reset counter to 0
    - _Requirements: 2.7, 2.8; Design: Transition rules, Lockout clock trust_

  - [ ]* 11.3 Write property test for unlock verification and attempt counter
    - `// Feature: password-manager, Property 9: Unlock verification and attempt counter`
    - **Property 9** — unlock succeeds and resets counter iff candidate equals configured password; otherwise stays locked and counter increases by exactly one
    - **Validates: Requirements 2.5, 2.6**

  - [ ]* 11.4 Write property test that empty/over-length unlock input is not a failed attempt
    - `// Feature: password-manager, Property 10: Empty or over-length unlock input is not a failed attempt`
    - **Property 10** — empty or over-128-char submissions are rejected with a validation message and the counter is unchanged
    - **Validates: Requirements 2.3**

  - [ ]* 11.5 Write property test for lockout after five consecutive failures
    - `// Feature: password-manager, Property 11: Lockout after five consecutive failures`
    - **Property 11** — enters LockedOut exactly at 5 consecutive failures, rejects until 30s elapse, resets counter to 0 when the lockout expires (fake clock, random correct/incorrect interleavings)
    - **Validates: Requirements 2.7, 2.8**

  - [ ]* 11.6 Write example tests for setup prompt, locked-start, and locked-state access
    - Prompt for creation when no config exists (Req 1.1); start in `Locked` when configured (Req 2.1); no decrypted data shown and credential access denied while locked (Reqs 2.2, 3.3); lock action transitions to `Locked` (Req 3.1)
    - _Requirements: 1.1, 2.1, 2.2, 3.1, 3.3_

- [~] 12. Checkpoint — first MVP: set master password, unlock/lock
  - Ensure all tests pass, ask the user if questions arise.

### Milestone 4 — Credential CRUD (SECOND MVP increment)

_Goal: a user can store and retrieve encrypted credentials with validation and encrypt-on-write/decrypt-on-read. Depends on Milestones 1, 2, 3._

- [x] 13. Implement credential input validation
  - [x] 13.1 Implement field validation for credential inputs
    - Validate service name (1–100, non-whitespace), username (1–255, non-whitespace), password (1–255, non-whitespace), optional service address (0–2048); reject with the specific invalid-field message; used by both add and edit paths
    - _Requirements: 4.1, 4.2, 4.3, 4.4, 4.5, 5.5; Design: Notes on schema decisions (validation in service layer)_

  - [ ]* 13.2 Write property test for credential field validation
    - `// Feature: password-manager, Property 14: Credential field validation`
    - **Property 14** — save accepted iff name/username/password are non-whitespace and within max lengths and service address within 2048; on rejection the reported field actually violates its rule (generators around 100/255/2048 and whitespace-only)
    - **Validates: Requirements 4.1, 4.2, 4.3, 4.4, 4.5, 5.5**

- [x] 14. Implement `ICredentialService` CRUD
  - [x] 14.1 Implement add and view (encrypt-on-write / decrypt-on-read)
    - `AddCredential`: validate → encrypt each field via `IFieldCipher` → persist via repository/unit of work; return confirmation
    - `GetCredential`: decrypt fields; on integrity failure surface a "could not be decrypted" error, return no field values, leave the stored record unchanged
    - `ListCredentials`: decrypt only service names for the list
    - _Requirements: 4.1, 4.6, 4.7, 5.1, 5.2, 5.3; Design: CredentialService, ICredentialService_

  - [x] 14.2 Implement edit and delete
    - `UpdateCredential`: validate; on invalid field reject the save, identify the field, and leave the stored record unchanged; on valid input re-encrypt updated fields and persist
    - `DeleteCredential`: remove from database (confirmation enforced at the VM layer)
    - _Requirements: 5.4, 5.5, 5.6, 5.7; Design: ICredentialService_

  - [ ]* 14.3 Write property test that a rejected edit preserves the stored credential
    - `// Feature: password-manager, Property 15: Rejected edit preserves the stored credential`
    - **Property 15** — on the edit path, any invalid edit (required field empty/whitespace or any field over max) is rejected, the reported field actually violates its rule, and the persisted record is byte-for-byte identical to before
    - **Validates: Requirements 5.5**

  - [ ]* 14.4 Write example tests for save confirmation, list entry, and delete confirmation
    - Confirmation message on successful save (Req 4.7); list shows a service-name entry per credential while unlocked (Req 5.1); delete requires confirmation then removes from DB and list (Reqs 5.6, 5.7); reject writing an unencrypted field object (Req 7.6)
    - _Requirements: 4.7, 5.1, 5.6, 5.7, 7.6_

- [x] 15. Checkpoint — second MVP: store and retrieve encrypted credentials
  - Ensure all tests pass, ask the user if questions arise.

### Milestone 5 — Categorization

_Goal: create/delete categories (case-insensitive uniqueness), assign, filter, and association-preserving delete. Depends on Milestone 4._

- [x] 16. Implement `ICategoryService` and association handling
  - [x] 16.1 Implement category create/delete with normalized-name uniqueness
    - `CreateCategory`: validate length 1–50; reject case-insensitive duplicates via `name_normalized` pre-check plus the DB UNIQUE constraint; persist
    - `DeleteCategory`: association-preserving (remove `credential_category` rows via cascade; keep credentials)
    - _Requirements: 6.1, 6.2, 6.3, 6.6; Design: ICategoryService, Notes on schema decisions_

  - [x] 16.2 Implement assign and filter-by-category
    - `AssignCategory` persists the association; `ListCredentials(categoryId)` returns exactly the associated set (empty list when none)
    - _Requirements: 4.8, 6.4, 6.5; Design: ICredentialService, ICategoryService_

  - [ ]* 16.3 Write property test for category name length validation
    - `// Feature: password-manager, Property 16: Category name length validation`
    - **Property 16** — creation succeeds only for names 1–50 chars; otherwise rejected and existing categories unchanged
    - **Validates: Requirements 6.1, 6.2**

  - [ ]* 16.4 Write property test for case-insensitive category uniqueness
    - `// Feature: password-manager, Property 17: Case-insensitive category uniqueness`
    - **Property 17** — any candidate equal to an existing name under case-insensitive comparison is rejected
    - **Validates: Requirements 6.3**

  - [ ]* 16.5 Write property test for listing by category returning exactly the associated set
    - `// Feature: password-manager, Property 18: Listing by category returns exactly the associated set`
    - **Property 18** — for arbitrary assignments and any category, listing returns exactly the associated credentials (empty when none)
    - **Validates: Requirements 4.8, 6.5**

  - [ ]* 16.6 Write property test that deleting a category preserves its credentials
    - `// Feature: password-manager, Property 19: Deleting a category preserves its credentials`
    - **Property 19** — deleting a category removes only associations and retains every affected credential
    - **Validates: Requirements 6.6**

- [x] 17. Checkpoint — categorization
  - Ensure all tests pass, ask the user if questions arise.

### Milestone 6 — Locking hardening & lifecycle

_Goal: idle auto-lock, key wipe on close and best-effort on catchable crash paths, and connection-loss handling from any state. Depends on Milestones 3 (session) and 2 (connector)._

- [x] 18. Implement idle auto-lock
  - [x] 18.1 Implement `IdleTimeoutMonitor` with injectable clock
    - Track last-activity timestamp fed by `ISessionService.NotifyActivity`; on reaching the configurable timeout (default 300s) invoke `Lock()`; clock injected for determinism
    - _Requirements: 3.4; Design: Idle auto-lock_

  - [x] 18.2 Wire application-wide input activity source
    - Main window subscribes to WPF tunneling events `PreviewKeyDown`, `PreviewMouseMove`, `PreviewMouseDown`, `PreviewMouseWheel` (or `InputManager.Current.PreProcessInput`); each calls `NotifyActivity`
    - _Requirements: 3.4; Design: Idle auto-lock_

  - [ ]* 18.3 Write property test for idle timeout auto-lock
    - `// Feature: password-manager, Property 12: Idle timeout auto-locks`
    - **Property 12** — for any interleaving of activity and idle advances under a controlled clock, locks exactly when elapsed idle time since last activity reaches the configured timeout
    - **Validates: Requirements 3.4**

- [x] 19. Implement key-wipe lifecycle and connection-loss handling
  - [x] 19.1 Register key-wipe on close and catchable crash paths
    - Wipe deterministically on normal close (`Application.Exit`); register best-effort handlers on `AppDomain.CurrentDomain.ProcessExit`, `DispatcherUnhandledException`, and `AppDomain.UnhandledException`, each calling `MasterKeyHolder.Wipe()`
    - _Requirements: 3.5, 3.6, 3.7; Design: Key wipe on termination_

  - [x] 19.2 Implement connection-loss transition from any state
    - On a lost connection, surface a connection-lost error and transition to `Disconnected` regardless of prior state; if `Unlocked`, wipe the master key first; re-establishing returns to `Locked`/`NeedsSetup`
    - _Requirements: 9.4; Design: Transition rules, Database Connectivity and Retry_

  - [ ]* 19.3 Write example tests that termination handlers invoke `Wipe`
    - Verify `Application.Exit`, `ProcessExit`, and unhandled-exception handlers call `MasterKeyHolder.Wipe` (cannot verify wiping on uncatchable kills — Req 3.7)
    - _Requirements: 3.5, 3.6_

- [x] 20. Checkpoint — locking hardening
  - Ensure all tests pass, ask the user if questions arise.
  - Verified 2026-12-09: all 5 session tests pass, including idle-boundary key wiping and connection-loss/reconnection transitions; reviewed WPF activity and termination-handler wiring.

### Milestone 7 — Master password change

_Goal: change the master password with current-password re-verification, atomic transactional re-encryption with rollback, and key rotation. Depends on Milestones 3, 4._

- [x] 21. Implement `MasterPasswordService.Change`
  - [x] 21.1 Implement current-password re-verification and new-password validation
    - Re-verify current password against the active master password; on mismatch reject and leave key/salt/verification value unchanged; validate new password length 12–128; on invalid reject and leave state unchanged
    - _Requirements: 8.1, 8.2, 8.3; Design: Change (Requirement 8)_

  - [x] 21.2 Implement atomic re-encryption with rollback and key rotation
    - Derive new key with a new salt; inside a single `IUnitOfWork` transaction re-encrypt every credential with fresh nonces and update `vault_config` (new salt + verification value); commit on success (old password no longer unlocks, wipe old key, install new key); on any failure roll back so all credentials, salt, and verification value are identical to before
    - _Requirements: 8.4, 8.5, 8.6, 8.7; Design: Change — atomic re-encryption with rollback_

  - [x]* 21.3 Write property test that change requires the correct current password
    - `// Feature: password-manager, Property 20: Master password change requires the correct current password`
    - **Property 20** — change proceeds only if re-entered current equals active; otherwise rejected and salt/verification value/key unchanged
    - **Validates: Requirements 8.2**

  - [x]* 21.4 Write property test that change rotates the key
    - `// Feature: password-manager, Property 21: Master password change rotates the key`
    - **Property 21** — after a successful change, the new password unlocks and the old fails, and the new salt differs from the prior salt
    - **Validates: Requirements 8.4, 8.6**

  - [x]* 21.5 Write property test for atomic re-encryption rollback on failure
    - `// Feature: password-manager, Property 22: Atomic re-encryption rolls back on failure`
    - **Property 22** — for any failure injected at any point during re-encryption, the persisted state (all credentials, salt, verification value) is identical to pre-change and the old password still unlocks (fault-injecting fake repo/transaction)
    - **Validates: Requirements 8.5, 8.7**

  - [x]* 21.6 Write example test that change initiation is available only while unlocked
    - _Requirements: 8.1_

- [x] 22. Checkpoint — master password change
  - Ensure all tests pass, ask the user if questions arise.
  - Verified 2026-12-09: solution build succeeds with 0 warnings/errors; full suite has 52 passed, 0 failed, 7 PostgreSQL integration tests skipped (no test database configured). Properties 20–22 run 100 cases each; real PBKDF2 rotation, password boundaries, confirmation, locked-state rejection and connection-loss handling are also covered. The new repository rotation integration test is included but awaits a configured PostgreSQL test database.

### Milestone 8 — UI wiring & polish

_Goal: WPF Views + ViewModels bound to the services, clearing decrypted data when leaving Unlocked, plus integration and smoke/timing tests. Depends on all prior milestones._

- [x] 23. Implement ViewModels
  - [x] 23.1 Implement `UnlockViewModel`
    - Setup-vs-unlock prompt, validation messages, lockout countdown; bound to `IMasterPasswordService.Setup` and `ISessionService.Unlock`; capture passwords via `PasswordBox` as `char[]`/`ReadOnlySpan<char>` cleared promptly
    - _Requirements: 1.1, 1.4, 1.6, 1.7, 2.1, 2.3, 2.6, 2.7; Design: Presentation Layer (MVVM)_

  - [x] 23.2 Implement `VaultViewModel`
    - Credential list (service names until selected), category filter, add/edit/delete commands, delete-confirmation dialog; subscribe to `StateChanged` and clear all decrypted data when state leaves `Unlocked`
    - _Requirements: 2.2, 5.1, 5.2, 5.6, 5.7, 6.5, 3.3; Design: Presentation Layer (MVVM)_

  - [x] 23.3 Implement `CredentialEditViewModel` and `ChangeMasterPasswordViewModel`
    - Field-level validation feedback for credential add/edit; current/new/confirm inputs and re-encryption progress indication for the change flow
    - _Requirements: 4.1–4.5, 5.4, 5.5, 8.1, 8.2, 8.3; Design: Presentation Layer (MVVM)_

- [x] 24. Implement Views and app startup wiring
  - [x] 24.1 Author XAML Views and finalize DI wiring
    - Create Views (Unlock, Vault, Credential edit, Change master password) with binding only, no logic; complete DI registration of all real service/repository/connector implementations; run schema init and startup connect on launch
    - _Requirements: 1.1, 2.1, 9.1, 9.2; Design: Architecture, Layer Responsibilities_

- [x] 25. Integration and timing tests
  - [x] 25.1 Write connectivity and connection-loss integration tests
    - Against a disposable PostgreSQL instance: connect within 10s and reach ready-to-unlock (Reqs 9.1, 9.2); connection failure surfaces error and stays locked (Req 9.3); connection loss transitions to `Disconnected` from any prior connected state and wipes the key if unlocked (Req 9.4)
    - _Requirements: 9.1, 9.2, 9.3, 9.4_

  - [x] 25.2 Write end-to-end persistence integration test
    - Setup → add credential → lock → unlock → read back, confirming persistence and encryption at rest
    - _Requirements: 4.6, 5.2, 7.5_

  - [x] 25.3 Write smoke/timing tests for hardware-dependent budgets
    - Setup ≤ 5s (Req 1.7); candidate-key derivation ≤ 2s (Req 2.4); category association write ≤ 2s (Req 6.4); tune PBKDF2 iterations if needed, never below 600000
    - _Requirements: 1.7, 2.4, 6.4_

- [x] 26. Final checkpoint — full application
  - Ensure all tests pass, ask the user if questions arise.
  - Verified 2026-12-09: 78 tests passed, 0 failed, 0 skipped against disposable PostgreSQL 17 (63 service/integration tests and 15 Windows presentation tests). WPF captures checked at 1080×780 and 820×620 with no binding errors. Setup 538 ms, candidate derivation 242 ms, category assignment 54 ms, startup/schema 1781 ms on this machine. Actual backend termination now disconnects every connected state and wipes the unlocked key. See `docs/testing.md` for reproduction.

## Notes

- Tasks marked with `*` are optional test sub-tasks (property, unit/example, integration, smoke) and can be skipped for a faster MVP; core implementation tasks are never optional.
- Each task references specific requirements and design elements for traceability; property test tasks reference their design property number and carry the required `// Feature: password-manager, Property {n}: ...` tag comment.
- Milestones are ordered so each is independently demonstrable where possible: Milestone 3 is the first MVP (set master password, unlock/lock), Milestone 4 the second (store/retrieve encrypted credentials), and later milestones layer categorization, hardening, password change, and UI.
- All 24 correctness properties are covered: P1 (4.2), P2 (8.6), P3 (4.3), P4 (4.4), P5 (3.3), P6 (10.2), P7 (10.3), P8 (5.3), P9 (11.3), P10 (11.4), P11 (11.5), P12 (18.3), P13 (5.2), P14 (13.2), P15 (14.3), P16 (16.3), P17 (16.4), P18 (16.5), P19 (16.6), P20 (21.3), P21 (21.4), P22 (21.5), P23 (8.4), P24 (8.5).
- Every dependency is first-party (.NET BCL) or official/maintained (`CommunityToolkit.Mvvm`, EF Core 10 + `Npgsql.EntityFrameworkCore.PostgreSQL` for persistence, `FsCheck`/`CsCheck`). No unmaintained/unofficial packages are introduced.

## Task Dependency Graph

```json
{
  "waves": [
    { "id": 0, "tasks": ["1.1"] },
    { "id": 1, "tasks": ["1.2", "1.3"] },
    { "id": 2, "tasks": ["2.1", "2.2"] },
    { "id": 3, "tasks": ["3.1"] },
    { "id": 4, "tasks": ["3.2", "4.1", "5.1"] },
    { "id": 5, "tasks": ["3.3", "4.2", "4.3", "4.4", "5.2", "5.3", "7.1"] },
    { "id": 6, "tasks": ["8.1"] },
    { "id": 7, "tasks": ["8.2", "8.3"] },
    { "id": 8, "tasks": ["8.4", "8.5", "8.6", "10.1"] },
    { "id": 9, "tasks": ["10.2", "10.3", "11.1"] },
    { "id": 10, "tasks": ["11.2"] },
    { "id": 11, "tasks": ["11.3", "11.4", "11.5", "11.6", "13.1"] },
    { "id": 12, "tasks": ["13.2", "14.1"] },
    { "id": 13, "tasks": ["14.2"] },
    { "id": 14, "tasks": ["14.3", "14.4", "16.1"] },
    { "id": 15, "tasks": ["16.2"] },
    { "id": 16, "tasks": ["16.3", "16.4", "16.5", "16.6", "18.1", "19.1", "19.2", "21.1"] },
    { "id": 17, "tasks": ["18.2", "18.3", "19.3", "21.2"] },
    { "id": 18, "tasks": ["21.3", "21.4", "21.5", "21.6", "23.1", "23.2", "23.3"] },
    { "id": 19, "tasks": ["24.1"] },
    { "id": 20, "tasks": ["25.1", "25.2", "25.3"] }
  ]
}
```
