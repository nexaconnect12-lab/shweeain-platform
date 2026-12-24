using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using ShweEain.Media.Domain;

namespace ShweEain.Media.Application;

/// <summary>Media settings (configuration section <c>Media</c>).</summary>
public sealed class MediaOptions
{
    public const string SectionName = "Media";

    /// <summary>Largest upload accepted. The app compresses before uploading, so real photos are far smaller.</summary>
    [Range(100 * 1024, 50 * 1024 * 1024)]
    public int MaxUploadBytes { get; set; } = 15 * 1024 * 1024;

    /// <summary>Largest image (width × height) decoded; larger ones are refused before decoding (decompression bombs).</summary>
    [Range(1_000_000, 100_000_000)]
    public int MaxPixels { get; set; } = 40_000_000;

    /// <summary>Smallest accepted shorter edge in pixels.</summary>
    [Range(100, 2000)]
    public int MinShortEdge { get; set; } = 320;

    /// <summary>Photos one user may keep.</summary>
    [Range(1, 10_000)]
    public int MaxPhotosPerUser { get; set; } = 300;

    /// <summary>Photos no listing or draft uses are deleted this many hours after upload.</summary>
    [Range(1, 24 * 90)]
    public int UnusedRetentionHours { get; set; } = 72;

    /// <summary>Runs the clean-up of unused photos in this process.</summary>
    public bool CleanupEnabled { get; set; } = true;

    [Range(1, 1440)]
    public int CleanupIntervalMinutes { get; set; } = 60;

    /// <summary>JPEG quality of the stored variants.</summary>
    [Range(50, 95)]
    public int JpegQuality { get; set; } = 82;

    /// <summary>How long browsers and caches may keep a public photo (seconds). Removal takes effect after this.</summary>
    [Range(0, 86_400)]
    public int PublicCacheSeconds { get; set; } = 300;

    /// <summary>
    /// Pixel limit for images the decoder cannot shrink while decoding (PNG, some WebP): they are decoded at full size,
    /// 4 bytes per pixel, so this bounds the memory one upload needs (16 MP is about 64 MB). JPEG uses <see cref="MaxPixels"/>.
    /// </summary>
    [Range(1_000_000, 100_000_000)]
    public int MaxDecodedPixels { get; set; } = 16_000_000;

    /// <summary>Uploads processed at the same time per instance; further uploads wait (T-59).</summary>
    [Range(1, 64)]
    public int MaxConcurrentProcessing { get; set; } = 2;

    /// <summary>How long an upload waits for a processing slot before it is answered with 503 <c>media.busy</c>.</summary>
    [Range(0, 120)]
    public int ProcessingWaitSeconds { get; set; } = 15;
}

/// <summary>Limits how many images are decoded at once in this process (singleton, sized by <see cref="MediaOptions.MaxConcurrentProcessing"/>).</summary>
public sealed class ImageProcessingGate(MediaOptions options) : IDisposable
{
    private readonly SemaphoreSlim _slots = new(options.MaxConcurrentProcessing, options.MaxConcurrentProcessing);

    /// <summary>Runs <paramref name="work"/> on the thread pool once a slot is free.</summary>
    /// <exception cref="MediaDomainException"><c>media.busy</c> when no slot is free within the wait time.</exception>
    public async Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken)
    {
        if (!await _slots.WaitAsync(TimeSpan.FromSeconds(options.ProcessingWaitSeconds), cancellationToken).ConfigureAwait(false))
        {
            throw new MediaDomainException("media.busy", "Many photos are being processed; try again shortly.");
        }

        try
        {
            return await Task.Run(work, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose() => _slots.Dispose();
}

/// <summary>Where the clean-up stopped: the creation time and ID of the last asset it looked at (keyset paging).</summary>
public sealed record MediaCleanupCursor(DateTimeOffset CreatedAt, Guid Id);

public sealed record MediaCleanupBatch(int Deleted, MediaCleanupCursor? Next);

/// <summary>A processed image: one JPEG per variant, with no metadata (EXIF, GPS, ICC comments are dropped).</summary>
public sealed record ProcessedImage(IReadOnlyList<ProcessedVariant> Variants);

public sealed record ProcessedVariant(PhotoVariant Name, int Width, int Height, byte[] Jpeg);

/// <summary>Decodes, orients, resizes and re-encodes an uploaded image.</summary>
public interface IImageProcessor
{
    /// <exception cref="MediaDomainException"><c>media.unsupported_image</c>, <c>media.image_too_large</c> or <c>media.image_too_small</c>.</exception>
    ProcessedImage Process(byte[] upload, MediaOptions options);
}

/// <summary>Object storage (S3-compatible in production, ADR-0013).</summary>
public interface IMediaStorage
{
    Task PutAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken);

    /// <summary>Null when the object does not exist.</summary>
    Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken);

    Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken);
}

/// <summary>Thrown by storage implementations when the store cannot be reached or is not configured.</summary>
public sealed class MediaStorageUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public interface IMediaRepository
{
    Task<MediaAsset?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<MediaAsset>> FindOfOwnerAsync(Guid ownerId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<IReadOnlyList<MediaAsset>> ListOfOwnerAsync(Guid ownerId, CancellationToken cancellationToken);

    Task<int> CountOfOwnerAsync(Guid ownerId, CancellationToken cancellationToken);

    Task<bool> HashUploadedByOthersAsync(Guid ownerId, IReadOnlyCollection<string> hashes, CancellationToken cancellationToken);

    /// <summary>Assets uploaded before <paramref name="cutoff"/> and after <paramref name="after"/>, oldest first.</summary>
    Task<IReadOnlyList<MediaAsset>> ListUploadedBeforeAsync(DateTimeOffset cutoff, MediaCleanupCursor? after, int limit, CancellationToken cancellationToken);

    void Add(MediaAsset asset);

    void Remove(MediaAsset asset);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Port to the contexts that show media (implemented in Core.Api over the Listing module, ADR-0011 pattern). Without
/// one, nothing is public and everything counts as in use, so nothing is shown to others or cleaned up.
/// </summary>
public interface IMediaUsage
{
    Task<bool> IsPublicAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>True while a listing waiting for review shows the photo (moderators may see it, privately).</summary>
    Task<bool> IsUnderReviewAsync(Guid assetId, CancellationToken cancellationToken);

    Task<IReadOnlySet<Guid>> InUseAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken);
}

public sealed class NoMediaUsage : IMediaUsage
{
    public Task<bool> IsPublicAsync(Guid assetId, CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> IsUnderReviewAsync(Guid assetId, CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<IReadOnlySet<Guid>> InUseAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>>(assetIds.ToHashSet());
}

public sealed record OwnPhoto(Guid Id, DateTimeOffset UploadedAt);

public sealed record PhotoView(Guid Id, int Width, int Height, DateTimeOffset CreatedAt);

/// <summary>A photo file to send: <see cref="IsPublic"/> decides how long caches may keep it.</summary>
public sealed record PhotoContent(Stream Content, long Length, bool IsPublic) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

/// <summary>
/// Photo uploads (FR-LST-04, Phase 13): every upload is decoded and re-encoded on the server, so stored files carry no
/// EXIF or GPS data and cannot be anything but a JPEG; the original bytes are never stored.
/// </summary>
public sealed class MediaService(IMediaRepository repository, IMediaStorage storage, IImageProcessor processor, ImageProcessingGate gate, IMediaUsage usage, MediaOptions options, TimeProvider clock)
{
    public const string JpegContentType = "image/jpeg";

    private static readonly HashSet<string> AcceptedTypes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };

    public static bool IsAcceptedType(string? contentType) => contentType is not null && AcceptedTypes.Contains(contentType.Split(';')[0].Trim());

    /// <summary>Reads at most <see cref="MediaOptions.MaxUploadBytes"/> from <paramref name="body"/>, processes and stores it.</summary>
    public async Task<PhotoView> UploadPhotoAsync(Guid ownerId, Stream body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (await repository.CountOfOwnerAsync(ownerId, cancellationToken).ConfigureAwait(false) >= options.MaxPhotosPerUser)
        {
            throw new MediaDomainException("media.photo_limit", $"Up to {options.MaxPhotosPerUser} photos; delete unused ones first.");
        }

        var upload = await ReadLimitedAsync(body, options.MaxUploadBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new MediaDomainException("media.too_large", $"A photo may be at most {options.MaxUploadBytes / (1024 * 1024)} MB.");
        if (upload.Length == 0)
        {
            throw new MediaDomainException("media.unsupported_image", "The file is empty.");
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(upload));
        var processed = await gate.RunAsync(() => processor.Process(upload, options), cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var asset = MediaAsset.CreatePhoto(Guid.CreateVersion7(now), ownerId, hash, upload.Length, processed.Variants.Select(v => (v.Name, v.Width, v.Height, v.Jpeg.Length)), now);

        // Files first, then the row: a row never points at missing files. If the row cannot be saved, the files are removed.
        foreach (var variant in processed.Variants)
        {
            await storage.PutAsync(MediaVariant.Key(asset.Id, variant.Name), variant.Jpeg, JpegContentType, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            repository.Add(asset);
            await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await storage.DeleteAsync([.. asset.Variants.Select(v => v.StorageKey)], CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        return View(asset);
    }

    /// <summary>
    /// The person's own photos for their data export: those in <paramref name="shown"/> (their exported ads and drafts) and
    /// recent uploads. An older photo outside them is only kept because of a report, which the export must not reveal.
    /// </summary>
    public async Task<IReadOnlyList<OwnPhoto>> ListForExportAsync(Guid ownerId, IReadOnlySet<Guid> shown, CancellationToken cancellationToken)
    {
        var recent = clock.GetUtcNow().AddHours(-options.UnusedRetentionHours);
        return [.. (await repository.ListOfOwnerAsync(ownerId, cancellationToken).ConfigureAwait(false))
            .Where(a => shown.Contains(a.Id) || a.CreatedAt > recent)
            .Select(a => new OwnPhoto(a.Id, a.CreatedAt))];
    }

    /// <summary>
    /// The file of one variant, or null (404) when the photo does not exist or the viewer may not see it: its owner
    /// always may, a moderator while a listing waiting for review shows it, anyone else only while a public listing shows it.
    /// </summary>
    public async Task<PhotoContent?> OpenPhotoAsync(Guid assetId, PhotoVariant variant, Guid? viewerId, bool viewerModerates, CancellationToken cancellationToken)
    {
        if (await repository.FindAsync(assetId, cancellationToken).ConfigureAwait(false) is not { } asset)
        {
            return null;
        }

        var isPublic = await usage.IsPublicAsync(assetId, cancellationToken).ConfigureAwait(false);
        if (!isPublic && viewerId != asset.OwnerId
            && !(viewerModerates && await usage.IsUnderReviewAsync(assetId, cancellationToken).ConfigureAwait(false)))
        {
            return null;
        }

        var file = asset.Variant(variant);
        var stream = await storage.OpenAsync(file.StorageKey, cancellationToken).ConfigureAwait(false);
        return stream is null ? null : new PhotoContent(stream, file.Bytes, isPublic);
    }

    /// <summary>False when the photo does not exist or is someone else's.</summary>
    /// <exception cref="MediaDomainException"><c>media.in_use</c> while a listing or draft uses it.</exception>
    public async Task<bool> DeletePhotoAsync(Guid ownerId, Guid assetId, CancellationToken cancellationToken)
    {
        var asset = await repository.FindAsync(assetId, cancellationToken).ConfigureAwait(false);
        if (asset is null || asset.OwnerId != ownerId)
        {
            return false;
        }

        if ((await usage.InUseAsync([assetId], cancellationToken).ConfigureAwait(false)).Contains(assetId))
        {
            throw new MediaDomainException("media.in_use", "A listing or draft uses this photo; remove it there first.");
        }

        await DeleteAsync(asset, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<IReadOnlyList<PhotoView>> FindOwnPhotosAsync(Guid ownerId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        [.. (await repository.FindOfOwnerAsync(ownerId, ids, cancellationToken).ConfigureAwait(false)).Select(View)];

    /// <summary>Content hashes of the owner's photos among <paramref name="ids"/>, by ID (for the Listing duplicate check).</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> FindOwnPhotoHashesAsync(Guid ownerId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await repository.FindOfOwnerAsync(ownerId, ids, cancellationToken).ConfigureAwait(false)).ToDictionary(a => a.Id, a => a.ContentHash);

    public Task<bool> UploadedByOthersAsync(Guid ownerId, IReadOnlyCollection<string> hashes, CancellationToken cancellationToken) =>
        hashes.Count == 0 ? Task.FromResult(false) : repository.HashUploadedByOthersAsync(ownerId, hashes, cancellationToken);

    /// <summary>
    /// Deletes photos older than <see cref="MediaOptions.UnusedRetentionHours"/> that no listing or draft uses, one batch
    /// per call, starting after <paramref name="after"/>. <see cref="MediaCleanupBatch.Next"/> is null once every old asset was
    /// looked at, so photos in use never block the ones behind them.
    /// </summary>
    public async Task<MediaCleanupBatch> CleanUpUnusedAsync(int batchSize, MediaCleanupCursor? after, CancellationToken cancellationToken)
    {
        var old = await repository.ListUploadedBeforeAsync(clock.GetUtcNow() - TimeSpan.FromHours(options.UnusedRetentionHours), after, batchSize, cancellationToken).ConfigureAwait(false);
        if (old.Count == 0)
        {
            return new MediaCleanupBatch(0, null);
        }

        var used = await usage.InUseAsync([.. old.Select(a => a.Id)], cancellationToken).ConfigureAwait(false);
        var deleted = 0;
        foreach (var asset in old.Where(a => !used.Contains(a.Id)))
        {
            await DeleteAsync(asset, cancellationToken).ConfigureAwait(false);
            deleted++;
        }

        var last = old[^1];
        return new MediaCleanupBatch(deleted, old.Count < batchSize ? null : new MediaCleanupCursor(last.CreatedAt, last.Id));
    }

    /// <summary>
    /// Account deletion: every photo of the user, files first. Safe to repeat. Photos still in use then belong to a
    /// listing kept for a report case (the other listings are gone); the clean-up deletes them once it is erased.
    /// </summary>
    public async Task<int> DeleteAllOfAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var assets = await repository.ListOfOwnerAsync(ownerId, cancellationToken).ConfigureAwait(false);
        if (assets.Count == 0)
        {
            return 0;
        }

        var kept = await usage.InUseAsync([.. assets.Select(a => a.Id)], cancellationToken).ConfigureAwait(false);
        var deleted = 0;
        foreach (var asset in assets.Where(a => !kept.Contains(a.Id)))
        {
            await DeleteAsync(asset, cancellationToken).ConfigureAwait(false);
            deleted++;
        }

        return deleted;
    }

    private async Task DeleteAsync(MediaAsset asset, CancellationToken cancellationToken)
    {
        // Files first: if the row delete then fails, a retry finds the row and deletes (missing) files again.
        await storage.DeleteAsync([.. asset.Variants.Select(v => v.StorageKey)], cancellationToken).ConfigureAwait(false);
        repository.Remove(asset);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static PhotoView View(MediaAsset asset)
    {
        var large = asset.Variant(PhotoVariant.Large);
        return new PhotoView(asset.Id, large.Width, large.Height, asset.CreatedAt);
    }

    /// <summary>Null when the body is longer than <paramref name="limit"/> (reading stops there).</summary>
    private static async Task<byte[]?> ReadLimitedAsync(Stream body, int limit, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
