using System.Text.Json;
using System.Text.Json.Serialization;
using PasswordManager.Domain.Encryption;

namespace PasswordManager.DataAccess.Repositories;

/// <summary>
/// Serializes <see cref="KdfParameters"/> to and from the JSON stored in the
/// <c>vault_config.kdf_params</c> <c>jsonb</c> column. The on-disk shape is
/// <c>{"iterations":600000,"saltLengthBytes":16,"keyLengthBytes":32,"hash":"SHA256"}</c>.
/// </summary>
/// <remarks>
/// Because the database is the assumed threat surface, the hash name is checked
/// against the single recognized algorithm and the numeric floors are enforced
/// via <see cref="KdfParameters.Validate"/> on read — a tampered row is rejected
/// rather than used to weaken key derivation (kdf_params tamper defense).
/// </remarks>
internal static class KdfParamsJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>Serializes parameters to the stored JSON shape.</summary>
    public static string Serialize(KdfParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        var dto = new KdfParamsDto(
            parameters.Iterations,
            parameters.SaltLengthBytes,
            parameters.KeyLengthBytes,
            parameters.HashAlgorithmName.Name ?? KdfParameters.HashAlgorithm.Name!);

        return JsonSerializer.Serialize(dto, Options);
    }

    /// <summary>
    /// Deserializes and validates parameters read from storage, refusing an
    /// unrecognized hash name or out-of-range numeric values.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the stored JSON is malformed.</exception>
    public static KdfParameters Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidOperationException("Stored kdf_params JSON is missing or empty.");
        }

        KdfParamsDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<KdfParamsDto>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("Stored kdf_params JSON is malformed.", ex);
        }

        if (dto is null)
        {
            throw new InvalidOperationException("Stored kdf_params JSON is malformed.");
        }

        // kdf_params tamper defense: refuse an unrecognized hash before deriving.
        if (!string.Equals(dto.Hash, KdfParameters.HashAlgorithm.Name, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Unrecognized KDF hash '{dto.Hash}'; only {KdfParameters.HashAlgorithm.Name} is accepted.");
        }

        // Enforce the numeric floors (iterations/salt/key length) before use.
        return new KdfParameters(dto.Iterations, dto.SaltLengthBytes, dto.KeyLengthBytes).Validate();
    }

    private sealed record KdfParamsDto(
        [property: JsonPropertyName("iterations")] int Iterations,
        [property: JsonPropertyName("saltLengthBytes")] int SaltLengthBytes,
        [property: JsonPropertyName("keyLengthBytes")] int KeyLengthBytes,
        [property: JsonPropertyName("hash")] string Hash);
}
