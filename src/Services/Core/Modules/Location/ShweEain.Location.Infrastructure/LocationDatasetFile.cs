using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ShweEain.Location.Application;

namespace ShweEain.Location.Infrastructure;

/// <summary>Reads a dataset JSON file (data/seed/location). Unknown and missing fields are rejected, so typos and gaps are not silently ignored.</summary>
public static class LocationDatasetFile
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        // Missing fields are errors, not defaults (unknown is never zero/false), and null is refused where the
        // record type does not allow it.
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
    };

    /// <summary>Parses the file and returns it with the SHA-256 checksum of its exact bytes.</summary>
    public static async Task<(LocationDataset Dataset, string Checksum)> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        return Parse(bytes);
    }

    public static (LocationDataset Dataset, string Checksum) Parse(byte[] utf8Json)
    {
        ArgumentNullException.ThrowIfNull(utf8Json);
        LocationDataset? dataset;
        try
        {
            dataset = JsonSerializer.Deserialize<LocationDataset>(utf8Json, Options);
        }
        catch (JsonException ex)
        {
            throw new DatasetValidationException([$"Invalid JSON at {ex.Path ?? "$"}: {ex.Message}"]);
        }

        if (dataset is null)
        {
            throw new DatasetValidationException(["The file is empty."]);
        }

        var checksum = Convert.ToHexStringLower(SHA256.HashData(utf8Json));
        return (dataset, checksum);
    }
}
