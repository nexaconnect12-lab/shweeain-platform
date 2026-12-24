using System.Formats.Tar;
using System.Text.RegularExpressions;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using ShweEain.Media.Application;
using ShweEain.Media.Infrastructure.Persistence;

namespace ShweEain.Media.Infrastructure;

/// <summary>What a photo export or import did. <paramref name="Missing"/>: in the database, but not in storage (export) or in the archive (import).</summary>
public sealed record MediaCopyResult(int Copied, int Missing, int Skipped);

/// <summary>Photo storage compared with the database. An orphan is a stored object without a database row.</summary>
public sealed record MediaVerification(int Expected, IReadOnlyList<string> Missing, IReadOnlyList<string> WrongSize, IReadOnlyList<string> Orphans)
{
    public bool Complete => Missing.Count == 0 && WrongSize.Count == 0;
}

/// <summary>
/// Copies photos out of and back into storage and checks them against the database (NFR-DR-01, ADR-0021). For operators
/// (Core.Tools). The database decides which photos exist: an archive taken after the database backup may hold newer
/// photos, and importing those would leave objects that no clean-up ever finds.
/// </summary>
public sealed partial class MediaBackup(MediaDbContext db, IMediaStorage storage, IAmazonS3? s3 = null, S3StorageOptions? options = null)
{
    private const int PageSize = 500;

    /// <summary>Objects younger than this are never orphans: an upload stores the object before its row.</summary>
    public static readonly TimeSpan OrphanMinAge = TimeSpan.FromHours(1);

    /// <summary>Writes every photo in the database to <paramref name="output"/> as a tar archive.</summary>
    public async Task<MediaCopyResult> ExportAsync(Stream output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        var (copied, missing) = (0, 0);
        var writer = new TarWriter(output, TarEntryFormat.Pax, leaveOpen: true);
        await using (writer.ConfigureAwait(false))
        {
            await foreach (var (key, _) in ExpectedAsync(cancellationToken).ConfigureAwait(false))
            {
                var content = await storage.OpenAsync(key, cancellationToken).ConfigureAwait(false);
                if (content is null)
                {
                    missing++;
                    continue;
                }

                await using (content.ConfigureAwait(false))
                {
                    await writer.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, key) { DataStream = content }, cancellationToken).ConfigureAwait(false);
                }

                copied++;
            }
        }

        return new MediaCopyResult(copied, missing, 0);
    }

    /// <summary>
    /// Stores the photos of an archive that the database knows, with the size it records; others are skipped. Running it
    /// again is harmless.
    /// </summary>
    public async Task<MediaCopyResult> ImportAsync(Stream input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (storage is S3MediaStorage { } bucket && options is { CreateBucket: true })
        {
            await bucket.EnsureBucketAsync(cancellationToken).ConfigureAwait(false);
        }

        var expected = new Dictionary<string, int>(StringComparer.Ordinal);
        await foreach (var (key, bytes) in ExpectedAsync(cancellationToken).ConfigureAwait(false))
        {
            expected[key] = bytes;
        }

        var (copied, skipped) = (0, 0);
        var reader = new TarReader(input, leaveOpen: true);
        await using (reader.ConfigureAwait(false))
        {
            while (await reader.GetNextEntryAsync(copyData: false, cancellationToken).ConfigureAwait(false) is { } entry)
            {
                // The name comes from a file: only a photo key the database holds is ever written.
                if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || entry.DataStream is null
                    || !PhotoKey().IsMatch(entry.Name) || !expected.TryGetValue(entry.Name, out var bytes) || entry.Length != bytes)
                {
                    skipped++;
                    continue;
                }

                var content = new byte[bytes];
                await entry.DataStream.ReadExactlyAsync(content, cancellationToken).ConfigureAwait(false);
                await storage.PutAsync(entry.Name, content, MediaService.JpegContentType, cancellationToken).ConfigureAwait(false);
                expected.Remove(entry.Name);
                copied++;
            }
        }

        return new MediaCopyResult(copied, expected.Count, skipped);
    }

    /// <summary>Compares storage with the database without changing anything.</summary>
    public async Task<MediaVerification> VerifyAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Storage first: a photo uploaded during the run then has a row by the time the rows are read.
        var stored = await ListAsync(cancellationToken).ConfigureAwait(false);
        var (count, missing, wrongSize) = (0, new List<string>(), new List<string>());
        await foreach (var (key, bytes) in ExpectedAsync(cancellationToken).ConfigureAwait(false))
        {
            count++;
            if (!stored.Remove(key, out var found))
            {
                // Uploaded after the listing, or really missing: ask storage itself.
                var content = await storage.OpenAsync(key, cancellationToken).ConfigureAwait(false);
                if (content is null)
                {
                    missing.Add(key);
                }
                else
                {
                    await content.DisposeAsync().ConfigureAwait(false);
                }
            }
            else if (found.Bytes != bytes)
            {
                wrongSize.Add(key);
            }
        }

        // Only names Media itself makes: anything else in the bucket is not ours to judge.
        var orphans = stored.Where(o => PhotoKey().IsMatch(o.Key) && o.Value.Modified < now - OrphanMinAge).Select(o => o.Key).Order(StringComparer.Ordinal).ToList();
        return new MediaVerification(count, missing, wrongSize, orphans);
    }

    /// <summary>Deletes objects found as orphans, after checking once more that no row has appeared for them.</summary>
    public async Task<int> DeleteOrphansAsync(IReadOnlyList<string> orphans, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orphans);
        var deleted = 0;
        foreach (var chunk in orphans.Chunk(PageSize))
        {
            var ids = chunk.Select(IdOf).Distinct().ToArray();
            var known = await db.Assets.AsNoTracking().Where(a => ids.Contains(a.Id)).Select(a => a.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
            string[] keys = [.. chunk.Where(k => !known.Contains(IdOf(k)))];
            await storage.DeleteAsync(keys, cancellationToken).ConfigureAwait(false);
            deleted += keys.Length;
        }

        return deleted;
    }

    private static Guid IdOf(string key) => Guid.ParseExact(key.Split('/')[1], "N");

    private async IAsyncEnumerable<(string Key, int Bytes)> ExpectedAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        MediaCleanupCursor? after = null;
        var repository = new MediaRepository(db);
        while (true)
        {
            var page = await repository.ListUploadedBeforeAsync(DateTimeOffset.MaxValue, after, PageSize, cancellationToken).ConfigureAwait(false);
            db.ChangeTracker.Clear();
            foreach (var variant in page.SelectMany(a => a.Variants))
            {
                yield return (variant.StorageKey, variant.Bytes);
            }

            if (page.Count < PageSize)
            {
                yield break;
            }

            after = new MediaCleanupCursor(page[^1].CreatedAt, page[^1].Id);
        }
    }

    private async Task<Dictionary<string, (long Bytes, DateTimeOffset Modified)>> ListAsync(CancellationToken cancellationToken)
    {
        if (s3 is null || options is null)
        {
            throw new MediaStorageUnavailableException("Media storage is not configured.");
        }

        var result = new Dictionary<string, (long, DateTimeOffset)>(StringComparer.Ordinal);
        var request = new ListObjectsV2Request { BucketName = options.Bucket, Prefix = "photos/" };
        try
        {
            ListObjectsV2Response page;
            do
            {
                page = await s3.ListObjectsV2Async(request, cancellationToken).ConfigureAwait(false);
                foreach (var item in page.S3Objects ?? [])
                {
                    // Without a date the object counts as new, so it is never taken for an orphan.
                    var modified = item.LastModified is { } date ? new DateTimeOffset(date.ToUniversalTime()) : DateTimeOffset.MaxValue;
                    result[item.Key] = (item.Size ?? 0, modified);
                }

                request.ContinuationToken = page.NextContinuationToken;
            }
            while (page.IsTruncated == true);
        }
        catch (Exception ex) when (ex is AmazonServiceException or AmazonClientException or HttpRequestException)
        {
            throw new MediaStorageUnavailableException("Media storage could not be listed.", ex);
        }

        return result;
    }

    [GeneratedRegex("^photos/[0-9a-f]{32}/(thumb|medium|large)\\.jpg$")]
    private static partial Regex PhotoKey();
}

public static class MediaBackupExtensions
{
    /// <summary>Registers <see cref="MediaBackup"/>. Requires <c>AddMediaModule()</c>.</summary>
    public static IHostApplicationBuilder AddMediaBackup(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.TryAddScoped<MediaBackup>();
        return builder;
    }
}
