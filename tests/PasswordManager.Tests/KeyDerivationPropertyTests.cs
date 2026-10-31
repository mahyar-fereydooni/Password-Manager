using FsCheck;
using FsCheck.Xunit;
using PasswordManager.Domain.Encryption;
using PasswordManager.Encryption;
using PasswordManager.Encryption.Abstractions;

namespace PasswordManager.Tests;

// Feature: password-manager, Property 5: KDF determinism, salt strength, and iteration floor
/// <summary>
/// Property 5 — same (password, salt, params) yields an identical key;
/// generated salts are >= 128 bits and distinct across derivations; configured
/// iterations >= 600000.
/// <para><b>Validates: Requirements 1.2, 7.3</b></para>
/// </summary>
public class KeyDerivationPropertyTests
{
    private static readonly IKeyDerivationService Service = new KeyDerivationService();

    // Derivation is intentionally expensive (>= 600000 PBKDF2 iterations), so a
    // smaller case count keeps the determinism property fast while still
    // exercising many inputs. Salt-strength/distinctness and the iteration
    // floor run at the default (>= 100) cases.
    private const int DeriveMaxTest = 25;

    [Property(MaxTest = DeriveMaxTest)]
    public bool Same_inputs_yield_identical_key(NonNull<string> password)
    {
        // For an arbitrary master password and a freshly generated salt, deriving
        // twice with the same (password, salt, params) yields the identical key.
        byte[] salt = Service.GenerateSalt(KdfParameters.Default);

        byte[] key1 = Service.DeriveKey(password.Get, salt, KdfParameters.Default);
        byte[] key2 = Service.DeriveKey(password.Get, salt, KdfParameters.Default);

        return key1.SequenceEqual(key2)
            && key1.Length == KdfParameters.Default.KeyLengthBytes;
    }

    [Property(MaxTest = DeriveMaxTest)]
    public bool Different_salt_changes_key(NonNull<string> password)
    {
        byte[] saltA = Service.GenerateSalt(KdfParameters.Default);
        byte[] saltB = Service.GenerateSalt(KdfParameters.Default);

        byte[] keyA = Service.DeriveKey(password.Get, saltA, KdfParameters.Default);
        byte[] keyB = Service.DeriveKey(password.Get, saltB, KdfParameters.Default);

        // Distinct salts (overwhelmingly likely) produce distinct keys.
        return !keyA.SequenceEqual(keyB);
    }

    [Property]
    public bool Generated_salts_are_strong_and_distinct()
    {
        byte[] salt1 = Service.GenerateSalt(KdfParameters.Default);
        byte[] salt2 = Service.GenerateSalt(KdfParameters.Default);

        // >= 128 bits (16 bytes) and distinct across derivations.
        return salt1.Length >= 16
            && salt2.Length >= 16
            && !salt1.SequenceEqual(salt2);
    }

    [Property]
    public bool Configured_iterations_meet_the_floor()
    {
        return Service.Parameters.Iterations >= KdfParameters.MinimumIterations
            && KdfParameters.MinimumIterations >= 600_000;
    }
}
