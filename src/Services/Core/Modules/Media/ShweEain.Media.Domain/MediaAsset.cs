namespace ShweEain.Media.Domain;

/// <summary>A Media rule was broken. <see cref="Code"/> is the stable problem code (API_DESIGN.md §5).</summary>
public sealed class MediaDomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>The sizes every photo is stored in (FR-LST-04). The original upload is not kept.</summary>
public enum PhotoVariant
{
    /// <summary>Result lists and the wizard: longest edge 320 px.</summary>
    Thumb = 0,

    /// <summary>Listing pages on phones: longest edge 800 px.</summary>
    Medium = 1,

    /// <summary>Full-screen viewing: longest edge 1600 px.</summary>
    Large = 2,
}

/// <summary>One stored size of a photo.</summary>
public sealed class MediaVariant
{
    private MediaVariant()
    {
        StorageKey = string.Empty;
    }

    public PhotoVariant Name { get; private set; }

    public int Width { get; private set; }

    public int Height { get; private set; }

    public int Bytes { get; private set; }

    /// <summary>Object key in storage; made from IDs only, never from the uploaded file name.</summary>
    public string StorageKey { get; private set; }

    public static MediaVariant Create(Guid assetId, PhotoVariant name, int width, int height, int bytes)
    {
        if (width <= 0 || height <= 0 || bytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "A variant has a positive size.");
        }

        return new MediaVariant { Name = name, Width = width, Height = height, Bytes = bytes, StorageKey = Key(assetId, name) };
    }

    public static string Key(Guid assetId, PhotoVariant name) => $"photos/{assetId:N}/{name.ToString().ToLowerInvariant()}.jpg";
}

/// <summary>
/// Aggregate root: a photo a user uploaded (DATABASE_DESIGN.md: <c>media_asset</c>, <c>media_variant</c>). Who may see
/// it is decided by the context that uses it (Listing: photos of active listings are public); the owner always may.
/// </summary>
public sealed class MediaAsset
{
    private readonly List<MediaVariant> _variants = [];

    private MediaAsset()
    {
        ContentHash = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Keycloak <c>sub</c> of the uploader.</summary>
    public Guid OwnerId { get; private set; }

    /// <summary>SHA-256 (hex) of the uploaded bytes, for duplicate detection (FR-LST-11). Not a perceptual hash.</summary>
    public string ContentHash { get; private set; }

    public int OriginalBytes { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyList<MediaVariant> Variants => _variants;

    public static MediaAsset CreatePhoto(Guid id, Guid ownerId, string contentHash, int originalBytes, IEnumerable<(PhotoVariant Name, int Width, int Height, int Bytes)> variants, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(variants);
        if (id == Guid.Empty || ownerId == Guid.Empty)
        {
            throw new ArgumentException("Asset and owner IDs are required.", nameof(id));
        }

        if (contentHash is not { Length: 64 } || !contentHash.All(char.IsAsciiHexDigitLower))
        {
            throw new ArgumentException("A lower-case SHA-256 hex digest is required.", nameof(contentHash));
        }

        var asset = new MediaAsset { Id = id, OwnerId = ownerId, ContentHash = contentHash, OriginalBytes = originalBytes, CreatedAt = now };
        asset._variants.AddRange(variants.Select(v => MediaVariant.Create(id, v.Name, v.Width, v.Height, v.Bytes)));
        if (asset._variants.Select(v => v.Name).Distinct().Count() != Enum.GetValues<PhotoVariant>().Length)
        {
            throw new ArgumentException("Every variant is required exactly once.", nameof(variants));
        }

        return asset;
    }

    public MediaVariant Variant(PhotoVariant name) => _variants.First(v => v.Name == name);
}
