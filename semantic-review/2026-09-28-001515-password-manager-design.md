# Password manager design review — encryption, requirements coverage, and correctness properties

The design targets a single-user WPF/.NET 10 vault backed by PostgreSQL, with per-field AES-256-GCM ciphertext, a PBKDF2-derived master key, a verification-value unlock scheme, an in-memory wipeable key holder, and an atomic transactional master-password change. The architecture is clean and layered, the "no plaintext at rest" boundary is enforced through an `EncryptedField` value object rather than convention, and requirements traceability is thorough (24 properties mapped to acceptance criteria, plus error-handling and traceability matrices). The crypto primitives are all first-party BCL, and the package constraint is met.

The blocking issues are narrow but real: one correctness property (nonce uniqueness) makes a claim that random-nonce generation cannot satisfy, the GCM random-nonce collision bound is never stated as an operational limit, and the crash-wipe guarantee (Req 3.6) is promised more strongly than process-exit handlers can deliver. A handful of requirement-coverage gaps and schema/state-machine ambiguities should be resolved before coding.

Watch for:
- **[P0, confirmed]** Property 3 asserts pairwise-distinct nonces under a fixed key, but nonces are drawn randomly — this is probabilistic, not guaranteed. The property is not truthfully testable as written.
- **[P0, likely]** Crash key-wipe (Req 3.6) relies on `ProcessExit`/unhandled-exception handlers, which do not run on `SIGKILL`, power loss, or `Environment.FailFast`. The guarantee is overstated.
- **[P1, confirmed]** The AES-GCM random-nonce safety ceiling (~2^32 encryptions per key) is never documented as an operational bound.
- **[P1, confirmed]** Req 9.4 (connection lost) only has a transition out of `Unlocked`; loss while `Locked`/`LockedOut` is unspecified.
- **[P1, likely]** Master key lives in a managed `byte[]`; the GC can relocate/copy it, so `ZeroMemory` on one buffer cannot guarantee no residual copies. This caveat is absent.

**Verdict**: NEEDS_CHANGES

## High-level view

The encryption primitives are sound — AES-256-GCM, PBKDF2/HMAC-SHA256 at 600k iterations, CSPRNG salts and nonces, all BCL — and the verification-value scheme is a standard, safe way to avoid storing key material. The weak points are the claims made around the primitives: nonce uniqueness is asserted as a guarantee when random generation only makes it probable, and the GCM random-nonce message ceiling is never surfaced as a constraint the system lives under.

The key-lifetime story is mostly well handled — wipe on lock, idle, and normal exit — but the crash path (Req 3.6) is promised with more certainty than the runtime allows, and holding the key in a movable managed array undercuts the wiping guarantee. Both need an explicit "best-effort, with these limits" framing rather than an unqualified promise.

Requirements coverage is strong and traceable, with a few gaps: the connection-lost transition is defined for one source state only, and empty-input rejection on the edit path is covered implicitly rather than called out. The 24 properties are largely well-formed; the main defect is Property 3, plus a couple worth tightening.

The PostgreSQL schema is correct — the all-or-none `service_address` CHECK, single-row `vault_config` guard, and cascade-based category deletion all match their requirements. Storing `service_name` encrypted while displaying it is the right call for "no plaintext at rest," at the cost of decrypting the whole list on unlock. The state machine and atomic-change transaction are well specified, with persisted lockout surviving restart. Package constraints are fully met, though the PBKDF2-over-Argon2 trade-off should be recorded as an accepted risk.

<details>
<summary>Issues (11)</summary>

1. **Property 3 nonce-uniqueness is unprovable** [P0] — Random 96-bit nonces are not guaranteed pairwise-distinct. Either reframe the property as a probabilistic bound (collision-free below a stated message count) or switch to a counter/deterministic nonce construction to make the guarantee real.
2. **Crash-wipe overstated (Req 3.6)** [P0] — `ProcessExit` and unhandled-exception handlers do not run on `SIGKILL`, power loss, task-manager kill, or `FailFast`. Document this as best-effort and note that OS-level memory protection is the real backstop, or the requirement cannot be truthfully claimed.
3. **GCM random-nonce ceiling undocumented** [P1] — State the ~2^32-encryptions-per-key safe limit for 96-bit random nonces and confirm it comfortably exceeds any realistic vault write volume; tie key rotation on password change to this bound.
4. **Connection-lost transition incomplete (Req 9.4)** [P1] — The state machine only handles `Unlocked --> Locked` on connection loss. Specify behavior when the connection drops while `Locked`, `LockedOut`, or `NeedsSetup`.
5. **Managed key buffer defeats reliable wipe** [P1] — A `byte[]` on the managed heap can be relocated/copied by the GC, leaving un-zeroable copies. Note the limitation; consider pinning the buffer for its lifetime and minimizing copies.
6. **PBKDF2 is not memory-hard** [P1] — Deliberate, requirement-driven choice, but the design should state the residual GPU/ASIC brute-force exposure explicitly so it is an accepted risk, not a silent one.
7. **Edit empty-field rejection (Req 5.5) coverage** [P2] — Property 15 covers "invalid edit preserves record" and Property 14 covers empty/whitespace, but confirm the edit path (not just add) rejects empty required fields and identifies the field.
8. **Verification constant known-plaintext** [P2] — A fixed public verification plaintext is fine under GCM; state that its known-plaintext exposure is a conscious, accepted choice.
9. **Idle-timeout activity source (Req 3.4)** [P2] — Auto-lock depends on ViewModels calling `NotifyActivity`. Global input outside bound controls (menus, OS-level focus) may not feed the monitor; specify what counts as activity.
10. **`kdf_params` trust on read** [P2] — KDF parameters are read from `jsonb` and drive derivation. Since the DB is the attack surface Req 7 assumes is exposed, tampering with `iterations` down to 1 would weaken derivation; validate a floor (>=600000) on load.
11. **Lockout clock source** [P2] — `lockout_until` uses `now()`/timestamptz; a backward system-clock change could extend or a forward jump could shorten lockout. Note the clock-trust assumption for the persisted lockout.

</details>

<details>
<summary>Details</summary>

### Nonce uniqueness: a guarantee the generator can't make

Property 3 states that "for any sequence of encryption operations performed under the same master key, every generated 96-bit nonce is pairwise distinct." The `FieldCipher` design draws each nonce from `RandomNumberGenerator` per call. Random draws don't produce distinct values — they produce values very unlikely to collide until you approach the birthday bound, which for 96-bit nonces becomes non-negligible around 2^32 messages under a single key. [confirmed]

This matters in two ways. The property as written is not testable: a property-based test cannot assert "pairwise distinct" of a random generator without being probabilistically flaky or testing the generator rather than the system. And Requirement 7.2 ("no initialization vector is reused under the same Master_Key") is an absolute uniqueness requirement that random generation satisfies only probabilistically.

Two clean resolutions: reframe Property 3 and the Req 7.2 interpretation as a probabilistic bound — no reuse below N encryptions per key, N chosen well under 2^32 — and document that a master-password change rotates the key and resets the nonce space; or switch to a deterministic nonce (a per-key monotonic counter, persisted or derived), which makes the "no reuse" guarantee actually true and the property directly testable, at the cost of tracking a counter across restarts. For a personal vault the random-nonce approach is defensible, but the design should state the bound, not claim distinctness it cannot deliver.

### Crash wipe promises more than the runtime delivers

Requirement 3.6 requires the master key removed from memory "before process termination completes" on unexpected termination. The design covers this with `AppDomain.CurrentDomain.ProcessExit`, `DispatcherUnhandledException`, and `AppDomain.UnhandledException`. Those handlers run for managed exceptions and graceful exit, but not on `SIGKILL`/`TerminateProcess` (task manager "End task"), power loss, OS crash, or `Environment.FailFast`. In those cases the key bytes remain in physical memory until reclaimed. [likely]

This is a genuine limit of any user-space process, so it's an over-promise rather than a fixable flaw. Frame 3.6 as best-effort wiping on all *catchable* termination paths and acknowledge that hard kills and power loss are outside application control (mitigated only by OS memory hygiene and full-disk encryption). The crash-path tests in the strategy can only verify that the *handlers* call `Wipe`, not that wiping occurs on an uncatchable kill — make that distinction explicit so the test isn't mistaken for a guarantee.

### AES-GCM random-nonce ceiling and key lifetime

The operational ceiling deserves its own line in the design: with 96-bit random nonces under a fixed key, safe usage caps around 2^32 encryptions. A personal vault will never approach this, so the risk is acceptable — but it should be stated, along with the fact that a full-vault re-encryption on password change starts a fresh key with a fresh nonce space. [confirmed]

The master key is held in a `byte[]` inside `MasterKeyHolder`, wiped via `CryptographicOperations.ZeroMemory`. On the managed heap the GC can relocate the array during compaction, leaving a stale copy at the old location that `ZeroMemory` never touches. The password is already handled well (`char[]`/`ReadOnlySpan<char>` via `PasswordBox`), but the derived key has the same exposure. Pinning the key buffer (`GCHandle`/`fixed`) for its lifetime and minimizing intermediate copies reduces this; at minimum the design should acknowledge that guaranteed wiping is not achievable in managed memory and treat it as a residual risk. [likely]

### Verification-value scheme

Encrypting a fixed public constant under the derived key and checking the GCM tag on unlock is a standard alternative to storing key material. One thing to state explicitly: the verification constant is fixed and public by intent, so its known-plaintext status under GCM is a conscious, accepted exposure. Confirm unlock derivation stays within the 2-second budget (Req 2.4) at 600k iterations on target hardware — already covered by the smoke tests. [confirmed]

### PostgreSQL schema

The schema matches the requirements. Two design choices carry consequences worth recording. Storing `service_name` encrypted while it's the primary list display is the correct call for "no plaintext at rest" (Req 7.5) — a directly-accessed database reveals no labels — but it forces decrypting every service-name field on unlock, and any name-based sort or search must run post-decryption in memory rather than in SQL. And because credential field lengths are validated in the service layer before encryption (correct — you can't CHECK ciphertext length), there is no database-level backstop for those limits; service-layer validation is the sole enforcement point. [confirmed]

The `kdf_params` JSONB is read back and drives derivation. Since Requirement 7 assumes the database itself is the threat surface ("even if the database is accessed directly"), an attacker who can write to the DB could lower `iterations` to weaken a subsequent derivation, or the value could be corrupted. Validating a floor (iterations >= 600000, known hash name, sane key/salt lengths) on load closes this cheaply. [confirmed]

### State machine and concurrency

The lock/unlock/lockout machine is well specified: empty/over-length input is rejected before derivation and doesn't touch the failure counter (Req 2.3), the counter and `lockout_until` persist in `vault_config` so lockout survives a restart (Req 2.7/2.8), and entering `Locked` from `Unlocked` always wipes the key first (Req 3.2). The atomic master-password change holds the old key in memory until commit so in-flight credentials stay decryptable, re-encrypts with fresh nonces under the new key, and rolls back the whole transaction on any failure — Property 22's fault-injection-at-any-point framing tests this well. [confirmed]

Two gaps. Connection loss (Req 9.4) is modeled only as `Unlocked --> Locked`; the design doesn't say what happens if the connection drops while `Locked`, `LockedOut`, or `NeedsSetup`. Presumably it surfaces the error and stays put (or moves to `Disconnected`), but it should be stated so implementation and tests are unambiguous. [confirmed] And the persisted lockout compares against `now()`; a backward system-clock change could extend a lockout and a forward jump could end one early — a minor, acceptable trust assumption for this threat model, but name it. [possible]

Idle auto-lock (Req 3.4) is driven by ViewModels calling `NotifyActivity` on input. Activity that doesn't flow through bound controls — native menus, window-manager focus changes, or interactions that don't raise the wired events — may not reset the timer, causing premature locks or missed activity. Define precisely what counts as activity feeding the monitor. [likely]

### Correctness properties

The 24 properties are mostly well-formed, each cites the criteria it validates, and the mapping is accurate on spot-check (Property 22 → 8.5/8.7, Property 19 → 6.6, Property 11 → 2.7/2.8). The testing split — real `AesGcm`/PBKDF2 for the crypto properties, in-memory fakes plus an injected clock for state/validation, fault-injecting fakes for rollback (22) and write-failure (24) — is appropriate.

The one substantive defect is Property 3, covered above. Two minor tightenings: Property 9 ("if and only if the candidate equals the configured password") is technically "iff the derived key authenticates the verification value" — equivalent for correct passwords, but the phrasing hides the astronomically unlikely case of a different password deriving an authenticating key, worth a word so the test asserts the right thing. And Property 15 covers rejected *edits* preserving the record, but confirm a property or example covers the empty-required-field case *on edit* (Req 5.5) as distinct from add-time validation (Property 14), since the properties lean toward the add path. [confirmed]

No property appears entirely missing — the example/integration/smoke tests cover the non-varying and infrastructure-bound criteria (1.1, 2.1, 2.2, 3.1, 3.3, 4.7, 5.1, 5.6, 5.7, 7.6, 9.1–9.4, and the timing budgets).

### Package and technology constraint

The constraint is met. Every cryptographic and platform primitive is first-party BCL: `AesGcm`, `Rfc2898DeriveBytes.Pbkdf2`, `RandomNumberGenerator`, `CryptographicOperations.ZeroMemory`. `CommunityToolkit.Mvvm` (Microsoft), `Npgsql` (official, maintained), and `FsCheck`/`CsCheck` (both maintained) round it out. The design explicitly rejects the unmaintained `Konscious.Security.Cryptography` Argon2 package, and the SYSLIB0060 note about using the static one-shot `Pbkdf2` over the obsolete instance constructors is correct and current. [confirmed]

One residual to record explicitly: choosing PBKDF2 over a memory-hard KDF (Argon2id/scrypt) to honor the first-party constraint leaves the derived key more exposed to GPU/ASIC-accelerated offline brute force if the salt and verification value leak. The 600k iteration floor mitigates but does not eliminate this. State it as an accepted trade-off tied to the package constraint. [likely]

</details>

<details>
<summary>File map</summary>

- `.kiro/specs/password-manager/design.md` — reviewed in full (Overview, Architecture, Components/Interfaces, Data Models + DDL, State Machine, Setup/Unlock/Change flows, 24 Correctness Properties, Error Handling, Testing Strategy, Traceability).
- `.kiro/specs/password-manager/requirements.md` — source of truth; 9 requirements with EARS-style acceptance criteria and glossary.

No code exists yet; this is a design-document review.

</details>
