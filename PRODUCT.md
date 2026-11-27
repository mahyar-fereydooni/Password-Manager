# Product

<!-- impeccable:product-schema 1 -->

## Platform

windows

<!-- Native Windows desktop app (WPF). Not web, iOS, or Android. Design work follows
     desktop conventions (keyboard + mouse, windowed, Fluent/WPF idioms), not mobile or web. -->

## Stack

Existing codebase decides the stack; not greenfield at the product level. Confirmed from the spec and design docs:

- .NET 10 (current LTS), WPF desktop application, Windows-only.
- MVVM via `CommunityToolkit.Mvvm` (source-generated observable properties and relay commands).
- PostgreSQL persistence via `Npgsql` (plain driver, parameterized commands, transactions).
- Cryptography is first-party BCL only: AES-256-GCM (`AesGcm`), PBKDF2/HMAC-SHA256 (`Rfc2898DeriveBytes.Pbkdf2`), `RandomNumberGenerator`, `CryptographicOperations.ZeroMemory`.
- Property-based testing via `FsCheck`/`CsCheck`.
- Package constraint: first-party or official, actively maintained packages only. No deprecated, abandoned, or unofficial packages (e.g. `Konscious.Security.Cryptography` is explicitly rejected).

## Users

Primary (and only) user: a single local individual managing their own service credentials on their own Windows machine. They sit down at the desktop app, unlock the vault with a master password, and retrieve or update login details for the services they use. Single-user is a hard product boundary — see Capabilities and Constraints.

## Product Purpose

Password Manager stores, categorizes, and retrieves a user's service credentials (service address, service name, username, password) in a local desktop app, with every credential field encrypted at rest under a key derived from a master password. It exists so the user can keep login details in one place while ensuring that data stays protected both at rest and while the app is running. Success means: the vault is unusable without the master password, no plaintext credential value ever reaches the database, and the key is removed from memory whenever the vault is not actively in use.

## Positioning

A local-only, single-user desktop vault with a strict "no plaintext at rest" boundary enforced through the type system, not convention: the credential repository accepts only opaque encrypted value objects, so persisting an unencrypted sensitive field is a compile-time impossibility. The threat model explicitly assumes the PostgreSQL database itself can be read directly, so even the human-readable service name is stored encrypted, and KDF parameters are validated on load rather than trusted. There is no cloud, no account, no sync — the database is the only attack surface the design defends, and it defends it assuming direct access.

## Operating Context

- The app starts in a locked (or disconnected) state and must connect to a configured PostgreSQL database before anything else (10-second budget, up to 3 retries at 5-second intervals).
- First run with no configured master password prompts the user to create one (12–128 characters, confirmed twice). Subsequent runs start locked and require the master password to unlock.
- While unlocked, the user adds, views, edits, and deletes credentials, and organizes them into categories.
- The vault auto-locks after a configurable inactivity timeout (default 5 minutes) and on explicit lock; locking wipes the master key from memory.
- Five consecutive failed unlock attempts trigger a 30-second lockout; the failed-attempt count and lockout survive an app restart (persisted in the database).
- Changing the master password re-encrypts the entire vault atomically under a new key, with full rollback on any failure.

## Capabilities and Constraints

Capabilities (confirmed from requirements):

- Master password setup, unlock, and change; lockout after 5 failed attempts.
- Lock / unlock state machine with idle auto-lock and lock-on-close; best-effort key wipe on catchable termination paths.
- Credential CRUD with field validation (service name 1–100, username 1–255, password 1–255, optional service address 0–2048 characters).
- Categories (1–50 characters, case-insensitive uniqueness); assign credentials to a category; deleting a category removes associations but retains the credentials.
- Per-field AES-256-GCM encryption with a fresh random 96-bit nonce per field; PBKDF2/HMAC-SHA256 at ≥ 600000 iterations with a per-vault salt ≥ 128 bits; verification-value unlock scheme (no key or password stored).
- PostgreSQL connectivity with startup retry and connection-loss handling (connection loss wipes the key if unlocked and drops to locked/disconnected).

Hard boundaries (confirmed by the user):

- Single local user only. No multi-user, no account system, no sharing, no sync, no cloud. One vault per install.

Accepted-risk constraints (documented in the design, not defects to "fix"):

- PBKDF2 is not memory-hard; the ≥ 600000-iteration floor is the mitigation, chosen to honor the first-party-package-only constraint. Residual offline-brute-force exposure is accepted.
- 96-bit random nonces give probabilistic (not guaranteed) uniqueness; the safe ceiling is ~2^32 encryptions per key, far above any realistic single-user write volume. Key rotation on master-password change resets the nonce space.
- Master key lives in a managed `byte[]`; the GC may leave un-zeroable copies, so wiping is best-effort (mitigated by pinning and minimizing copies).
- Key wipe is not guaranteed on uncatchable termination (SIGKILL, power loss, `FailFast`); OS memory protection and full-disk encryption are the backstop.
- Lockout enforcement trusts the system clock; a local user controlling the clock already controls the host.

## Brand Commitments

- Product name: **Password Manager** (confirmed by the user).
- No other binding brand, voice, logo, or identity commitments have been established. Future visual work decides the rest; nothing here constrains palette, typography, or tone.

## Evidence on Hand

- `.kiro/specs/password-manager/requirements.md` — 9 requirements with EARS-style acceptance criteria and a glossary. Source of truth for product behavior.
- `.kiro/specs/password-manager/design.md` — full technical design: architecture, components/interfaces, PostgreSQL DDL, lock/unlock state machine, setup/unlock/change flows, 24 correctness properties, error handling, testing strategy, traceability.
- `.kiro/specs/password-manager/tasks.md` — implementation task breakdown.
- `semantic-review/2026-09-28-001515-password-manager-design.md` — a design review of the above (verdict NEEDS_CHANGES, with narrow crypto/claims issues to resolve before coding).

No UI exists yet. No real customers, testimonials, benchmarks, pricing, or deployment claims exist — future work must not fabricate any.

## Product Principles

1. **No plaintext at rest at the credential repository boundary.** Sensitive fields are authenticated under the current key before repository writes. The field type alone cannot prove provenance: code with the key can create valid ciphertext, and direct database or EF access bypasses the repository.
2. **The database is the assumed attack surface.** Defend assuming direct database access: encrypt even display labels, validate KDF parameters on load, never trust stored config blindly.
3. **The key lives in memory only as long as it must.** Wipe on lock, idle, connection loss, and normal exit; best-effort on catchable crashes; honest about what the runtime cannot guarantee.
4. **First-party, maintained dependencies only.** Prefer BCL primitives and official packages; accept and document the trade-offs (e.g. PBKDF2 over Argon2) rather than reaching for unmaintained libraries.
5. **State accepted risks plainly.** Where a guarantee is probabilistic or best-effort, say so and record it as an accepted risk rather than overstating it.

## Accessibility & Inclusion

No product-specific accessibility requirement has been established beyond standard desktop expectations (keyboard operability, readable contrast). Record a concrete standard here if one is later adopted.
