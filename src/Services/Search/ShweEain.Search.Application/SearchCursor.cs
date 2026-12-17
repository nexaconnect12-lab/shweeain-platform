using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ShweEain.Search.Application;

/// <summary>
/// Keyset position (SEARCH_FILTER_SPECIFICATION.md §6): the sort values of the last row, its listing ID, the filter
/// hash and the query's fixed reference time. <paramref name="Keys"/> are invariant-culture strings; the read model
/// knows their types per sort.
/// </summary>
public sealed record SearchCursor(int V, string Sort, IReadOnlyList<string> Keys, Guid LastId, string FilterHash, DateTimeOffset AsOf);

/// <summary>Signs cursors with HMAC-SHA256 so clients cannot forge positions or reference times.</summary>
public sealed class SearchCursorProtector
{
    public const int CurrentVersion = 1;
    private const int MaxLength = 2048;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly byte[] _key;

    public SearchCursorProtector(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length < 32)
        {
            throw new ArgumentException("The cursor key needs at least 32 bytes.", nameof(key));
        }

        _key = key;
    }

    public string Protect(SearchCursor cursor)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(cursor, Json);
        return Base64Url(payload) + "." + Base64Url(HMACSHA256.HashData(_key, payload));
    }

    public bool TryUnprotect(string value, out SearchCursor? cursor)
    {
        cursor = null;
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength)
        {
            return false;
        }

        var dot = value.IndexOf('.', StringComparison.Ordinal);
        if (dot <= 0 || !TryFromBase64Url(value[..dot], out var payload) || !TryFromBase64Url(value[(dot + 1)..], out var signature))
        {
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(signature, HMACSHA256.HashData(_key, payload)))
        {
            return false;
        }

        try
        {
            cursor = JsonSerializer.Deserialize<SearchCursor>(payload, Json);
        }
        catch (JsonException)
        {
            return false;
        }

        return cursor is { V: CurrentVersion, Keys: not null, Sort: not null, FilterHash: not null };
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool TryFromBase64Url(string text, out byte[] bytes)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '=');
        bytes = new byte[s.Length];
        if (Convert.TryFromBase64String(s, bytes, out var written))
        {
            bytes = bytes[..written];
            return true;
        }

        bytes = [];
        return false;
    }
}
