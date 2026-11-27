using System.Security.Cryptography;
using PasswordManager.Domain.Encryption;
using PasswordManager.Encryption;

namespace PasswordManager.Tests;

public class EncryptionTests
{
    [Fact]
    public void Cipher_round_trips_and_rejects_tampering()
    {
        var cipher = new FieldCipher();
        var key = RandomNumberGenerator.GetBytes(32);
        byte[] plaintext = [1, 2, 3, 4];
        var field = cipher.Encrypt(plaintext, key);
        Assert.Equal(plaintext, cipher.Decrypt(field, key));
        field.Ciphertext[0] ^= 1;
        Assert.Throws<IntegrityException>(() => cipher.Decrypt(field, key));
    }

    [Fact]
    public void Cipher_generates_distinct_nonces_for_repeated_encryptions()
    {
        var cipher = new FieldCipher();
        var key = RandomNumberGenerator.GetBytes(32);
        var nonces = Enumerable.Range(0, 1000)
            .Select(_ => Convert.ToHexString(cipher.Encrypt([42], key).Nonce))
            .ToHashSet();
        Assert.Equal(1000, nonces.Count);
    }

    [Fact]
    public void Wipe_zeroes_the_owned_key_buffer()
    {
        using var holder = new MasterKeyHolder();
        var key = RandomNumberGenerator.GetBytes(32);
        holder.SetKey(key);
        holder.Wipe();
        Assert.False(holder.HasKey);
        Assert.All(key, b => Assert.Equal(0, b));
    }
}
