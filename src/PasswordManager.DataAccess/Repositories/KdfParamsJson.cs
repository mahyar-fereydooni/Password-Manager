using System.Text.Json;
using System.Text.Json.Serialization;
using PasswordManager.Domain.Encryption;

namespace PasswordManager.DataAccess.Repositories;

internal static class KdfParamsJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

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

        // Stored parameters could have been altered to weaken key derivation.
        if (!string.Equals(dto.Hash, KdfParameters.HashAlgorithm.Name, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Unrecognized KDF hash '{dto.Hash}'; only {KdfParameters.HashAlgorithm.Name} is accepted.");
        }

        return new KdfParameters(dto.Iterations, dto.SaltLengthBytes, dto.KeyLengthBytes).Validate();
    }

    private sealed record KdfParamsDto(
        [property: JsonPropertyName("iterations")] int Iterations,
        [property: JsonPropertyName("saltLengthBytes")] int SaltLengthBytes,
        [property: JsonPropertyName("keyLengthBytes")] int KeyLengthBytes,
        [property: JsonPropertyName("hash")] string Hash);
}
