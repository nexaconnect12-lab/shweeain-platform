using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShweEain.Media.Application;
using ShweEain.Media.Domain;
using ShweEain.Media.Infrastructure.Persistence;
using SkiaSharp;

namespace ShweEain.Media.Infrastructure;

internal sealed class MediaRepository(MediaDbContext db) : IMediaRepository
{
    public Task<MediaAsset?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Assets.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<MediaAsset>> FindOfOwnerAsync(Guid ownerId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Assets.AsNoTracking().Where(a => a.OwnerId == ownerId && ids.Contains(a.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<MediaAsset>> ListOfOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Assets.Where(a => a.OwnerId == ownerId).OrderBy(a => a.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<int> CountOfOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
        db.Assets.CountAsync(a => a.OwnerId == ownerId, cancellationToken);

    public Task<bool> HashUploadedByOthersAsync(Guid ownerId, IReadOnlyCollection<string> hashes, CancellationToken cancellationToken) =>
        db.Assets.AnyAsync(a => a.OwnerId != ownerId && hashes.Contains(a.ContentHash), cancellationToken);

    public async Task<IReadOnlyList<MediaAsset>> ListUploadedBeforeAsync(DateTimeOffset cutoff, MediaCleanupCursor? after, int limit, CancellationToken cancellationToken)
    {
        var query = after is null
            ? db.Assets.FromSql($"SELECT * FROM media.media_asset WHERE created_at < {cutoff}")
            : db.Assets.FromSql($"SELECT * FROM media.media_asset WHERE created_at < {cutoff} AND (created_at, id) > ({after.CreatedAt}, {after.Id})");
        return await query.OrderBy(a => a.CreatedAt).ThenBy(a => a.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Add(MediaAsset asset) => db.Assets.Add(asset);

    public void Remove(MediaAsset asset) => db.Assets.Remove(asset);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

/// <summary>
/// SkiaSharp processing (ADR-0013): checks the format and pixel count from the header before decoding, decodes at a
/// reduced scale where the codec supports it, shrinks to the largest variant before anything else, applies the EXIF
/// orientation, flattens transparency onto white and encodes each variant as a new JPEG. Encoded files carry no metadata.
/// Memory per image is bounded by <see cref="MediaOptions.MaxDecodedPixels"/> (full-size decodes) and the 1600 px working
/// copy; the number of images in flight by <see cref="ImageProcessingGate"/> (T-59).
/// </summary>
internal sealed class SkiaImageProcessor : IImageProcessor
{
    private static readonly (PhotoVariant Name, int Edge)[] Sizes = [(PhotoVariant.Large, 1600), (PhotoVariant.Medium, 800), (PhotoVariant.Thumb, 320)];

    public ProcessedImage Process(byte[] upload, MediaOptions options)
    {
        ArgumentNullException.ThrowIfNull(upload);
        ArgumentNullException.ThrowIfNull(options);
        using var data = SKData.CreateCopy(upload);
        using var codec = SKCodec.Create(data) ?? throw Unsupported();
        if (codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
        {
            throw Unsupported();
        }

        var (width, height) = (codec.Info.Width, codec.Info.Height);
        if ((long)width * height > options.MaxPixels)
        {
            throw new MediaDomainException("media.image_too_large", $"Photos may have at most {options.MaxPixels / 1_000_000} megapixels.");
        }

        if (Math.Min(width, height) < options.MinShortEdge)
        {
            throw new MediaDomainException("media.image_too_small", $"Photos need at least {options.MinShortEdge} pixels on the shorter side.");
        }

        using var oriented = DecodeOriented(codec, Sizes[0].Edge, options.MaxDecodedPixels);
        var variants = new List<ProcessedVariant>(Sizes.Length);
        foreach (var (name, edge) in Sizes)
        {
            var scale = Math.Min(1.0, (double)edge / Math.Max(oriented.Width, oriented.Height));
            var w = Math.Max(1, (int)Math.Round(oriented.Width * scale));
            var h = Math.Max(1, (int)Math.Round(oriented.Height * scale));
            using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul)) ?? throw Unsupported();
            surface.Canvas.Clear(SKColors.White);
            using (var image = SKImage.FromPixels(oriented.PeekPixels()))
            {
                surface.Canvas.DrawImage(image, new SKRect(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
            }

            using var snapshot = surface.Snapshot();
            using var jpeg = snapshot.Encode(SKEncodedImageFormat.Jpeg, options.JpegQuality) ?? throw Unsupported();
            variants.Add(new ProcessedVariant(name, w, h, jpeg.ToArray()));
        }

        return new ProcessedImage(variants);
    }

    private static MediaDomainException Unsupported() => new("media.unsupported_image", "Upload a JPEG, PNG or WebP photo.");

    /// <summary>
    /// Decodes, shrinks to at most <paramref name="edge"/> on the longest side (before orienting, so the rotation works on
    /// the small copy) and applies the EXIF orientation.
    /// </summary>
    private static SKBitmap DecodeOriented(SKCodec codec, int edge, int maxDecodedPixels)
    {
        using var decoded = Decode(codec, edge, maxDecodedPixels);
        var scale = Math.Min(1.0, (double)edge / Math.Max(decoded.Width, decoded.Height));
        if (scale >= 1.0)
        {
            return Orient(decoded, codec.EncodedOrigin);
        }

        var w = Math.Max(1, (int)Math.Round(decoded.Width * scale));
        var h = Math.Max(1, (int)Math.Round(decoded.Height * scale));
        using var small = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(small))
        using (var image = SKImage.FromPixels(decoded.PeekPixels()))
        {
            canvas.Clear(SKColors.White);
            canvas.DrawImage(image, new SKRect(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
            canvas.Flush();
        }

        return Orient(small, codec.EncodedOrigin);
    }

    /// <summary>Decodes at the smallest scale the codec offers that still covers <paramref name="edge"/> on the longest side.</summary>
    private static SKBitmap Decode(SKCodec codec, int edge, int maxDecodedPixels)
    {
        var info = codec.Info;
        var desired = Math.Min(1f, (float)edge / Math.Max(info.Width, info.Height));
        var size = codec.GetScaledDimensions(desired);
        if (Math.Max(size.Width, size.Height) < Math.Min(edge, Math.Max(info.Width, info.Height)))
        {
            size = info.Size;
        }

        // Formats without scaled decoding (PNG) come out at full size: refuse what would need too much memory.
        if ((long)size.Width * size.Height > maxDecodedPixels)
        {
            throw new MediaDomainException("media.image_too_large", $"Photos in this format may have at most {maxDecodedPixels / 1_000_000} megapixels; use a JPEG or a smaller image.");
        }

        var target = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var bitmap = new SKBitmap(target);
        var result = codec.GetPixels(target, bitmap.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            bitmap.Dispose();
            throw Unsupported();
        }

        return bitmap;
    }

    private static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var (w, h) = swap ? (source.Height, source.Width) : (source.Width, source.Height);
        var result = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Scale(-1, 1); canvas.Translate(-w, 0); break;
            case SKEncodedOrigin.BottomRight: canvas.RotateDegrees(180); canvas.Translate(-w, -h); break;
            case SKEncodedOrigin.BottomLeft: canvas.Scale(1, -1); canvas.Translate(0, -h); break;
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.RightTop: canvas.RotateDegrees(90); canvas.Translate(0, -w); break;
            case SKEncodedOrigin.RightBottom: canvas.RotateDegrees(-90); canvas.Scale(1, -1); canvas.Translate(-h, -w); break;
            case SKEncodedOrigin.LeftBottom: canvas.RotateDegrees(-90); canvas.Translate(-h, 0); break;
            default: break;
        }

        using (var image = SKImage.FromPixels(source.PeekPixels()))
        {
            canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        }

        canvas.Flush();
        return result;
    }
}

/// <summary>S3 settings (configuration <c>Media:S3</c>). Keys come from user secrets or the environment, never from files.</summary>
public sealed class S3StorageOptions
{
    public const string SectionName = "Media:S3";

    /// <summary>For example <c>http://127.0.0.1:59000</c> (local SeaweedFS). Empty: no storage, uploads answer 503.</summary>
    public string? ServiceUrl { get; set; }

    public string Region { get; set; } = "us-east-1";

    public string Bucket { get; set; } = "shweeain-media";

    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }

    public bool ForcePathStyle { get; set; } = true;

    /// <summary>Create the bucket at start-up if missing (local development only).</summary>
    public bool CreateBucket { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ServiceUrl) && !string.IsNullOrWhiteSpace(Bucket) && !string.IsNullOrWhiteSpace(AccessKey) && !string.IsNullOrWhiteSpace(SecretKey);
}

/// <summary>Private bucket; objects are only ever read by Core.Api, which decides who may see them.</summary>
internal sealed class S3MediaStorage(IAmazonS3 s3, S3StorageOptions options) : IMediaStorage
{
    public async Task PutAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(content, writable: false);
        await CallAsync(() => s3.PutObjectAsync(new PutObjectRequest { BucketName = options.Bucket, Key = key, InputStream = stream, ContentType = contentType, AutoCloseStream = false }, cancellationToken)).ConfigureAwait(false);
    }

    public async Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await s3.GetObjectAsync(new GetObjectRequest { BucketName = options.Bucket, Key = key }, cancellationToken).ConfigureAwait(false);
            var copy = new MemoryStream();
            await response.ResponseStream.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
            copy.Position = 0;
            return copy;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
        catch (Exception ex) when (ex is AmazonServiceException or AmazonClientException or HttpRequestException)
        {
            throw new MediaStorageUnavailableException("Media storage could not be read.", ex);
        }
    }

    public Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        keys.Count == 0 ? Task.CompletedTask : CallAsync(() => s3.DeleteObjectsAsync(new DeleteObjectsRequest
        {
            BucketName = options.Bucket,
            Objects = [.. keys.Select(k => new KeyVersion { Key = k })],
            Quiet = true,
        }, cancellationToken));

    internal async Task EnsureBucketAsync(CancellationToken cancellationToken)
    {
        try
        {
            await s3.PutBucketAsync(new PutBucketRequest { BucketName = options.Bucket }, cancellationToken).ConfigureAwait(false);
        }
        catch (AmazonS3Exception ex) when (ex.ErrorCode is "BucketAlreadyOwnedByYou" or "BucketAlreadyExists")
        {
        }
    }

    private static async Task CallAsync<T>(Func<Task<T>> call)
    {
        try
        {
            await call().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is AmazonServiceException or AmazonClientException or HttpRequestException)
        {
            throw new MediaStorageUnavailableException("Media storage could not be written.", ex);
        }
    }
}

/// <summary>No storage configured: uploads and downloads answer 503, nothing breaks at start-up.</summary>
internal sealed class UnavailableMediaStorage : IMediaStorage
{
    public Task PutAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken) => throw Unavailable();

    public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken) => throw Unavailable();

    public Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken) => throw Unavailable();

    private static MediaStorageUnavailableException Unavailable() => new("No media storage is configured (Media:S3).");
}

/// <summary>Creates the bucket at start-up when <c>Media:S3:CreateBucket</c> is set (local development).</summary>
internal sealed partial class MediaBucketInitializer(IMediaStorage storage, ILogger<MediaBucketInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (storage is not S3MediaStorage s3)
        {
            return;
        }

        try
        {
            await s3.EnsureBucketAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is AmazonServiceException or AmazonClientException or HttpRequestException)
        {
            LogFailed(ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "The media bucket could not be created; uploads fail until storage is reachable.")]
    private partial void LogFailed(Exception ex);
}

/// <summary>Deletes photos no listing or draft uses (<see cref="MediaService.CleanUpUnusedAsync"/>).</summary>
internal sealed partial class MediaCleanupWorker(IServiceScopeFactory scopes, MediaOptions options, TimeProvider clock, ILogger<MediaCleanupWorker> logger) : BackgroundService
{
    private const int BatchSize = 200;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.CleanupIntervalMinutes), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                // Pages through every old photo each run, so photos in use never hold back the unused ones behind them.
                var deleted = 0;
                MediaCleanupCursor? cursor = null;
                do
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var batch = await scope.ServiceProvider.GetRequiredService<MediaService>().CleanUpUnusedAsync(BatchSize, cursor, stoppingToken).ConfigureAwait(false);
                    deleted += batch.Deleted;
                    cursor = batch.Next;
                }
                while (cursor is not null);

                if (deleted > 0)
                {
                    LogDeleted(deleted);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogFailed(ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Media clean-up deleted {Count} unused photos.")]
    private partial void LogDeleted(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Media clean-up failed; it runs again at the next interval.")]
    private partial void LogFailed(Exception ex);
}
