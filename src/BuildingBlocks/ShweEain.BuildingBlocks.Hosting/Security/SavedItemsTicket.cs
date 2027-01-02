using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ShweEain.BuildingBlocks.Hosting.Security;

/// <summary>
/// Lets Core.Api read one person's saved rooms and searches from Search.Api when that person cannot sign in (K-204,
/// ADR-0032): a signature over the person's ID and an end a few minutes away, made with a key both services hold. It
/// opens nothing but that one reading, and is never given to a client.
/// </summary>
public sealed record SavedItemsTicket(Guid UserId, long Until, string Signature)
{
    public const string Path = "/internal/v1/saved-items";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    /// <summary>The key from configuration: base64 of at least 32 bytes; null when it is missing or not that.</summary>
    public static byte[]? Key(string? base64)
    {
        if (string.IsNullOrEmpty(base64))
        {
            return null;
        }

        var buffer = new byte[base64.Length];
        return Convert.TryFromBase64String(base64, buffer, out var written) && written >= 32 ? buffer[..written] : null;
    }

    public static SavedItemsTicket Create(byte[] key, Guid userId, DateTimeOffset now)
    {
        var until = now.Add(Lifetime).ToUnixTimeSeconds();
        return new SavedItemsTicket(userId, until, Convert.ToBase64String(Sign(key, userId, until)));
    }

    public bool IsValid(byte[] key, DateTimeOffset now)
    {
        Span<byte> given = stackalloc byte[HMACSHA256.HashSizeInBytes];
        return Signature is { Length: 44 }
            && Convert.TryFromBase64String(Signature, given, out var written) && written == given.Length
            && CryptographicOperations.FixedTimeEquals(given, Sign(key, UserId, Until))
            && Until > now.ToUnixTimeSeconds();
    }

    private static byte[] Sign(byte[] key, Guid userId, long until)
    {
        // The configured key also signs page links in Search.Api: a key of its own, so neither can stand in for the other.
        var own = HKDF.DeriveKey(HashAlgorithmName.SHA256, key, 32, info: "shweeain saved-items v1"u8.ToArray());
        Span<byte> data = stackalloc byte[24];
        userId.TryWriteBytes(data);
        BinaryPrimitives.WriteInt64BigEndian(data[16..], until);
        return HMACSHA256.HashData(own, data);
    }
}
