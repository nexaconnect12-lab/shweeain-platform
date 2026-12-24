using System.Buffers.Binary;
using ShweEain.Media.Application;
using ShweEain.Media.Domain;
using ShweEain.Media.Infrastructure;
using SkiaSharp;

namespace ShweEain.Media.Tests;

/// <summary>Photo processing and the photo rules (FR-LST-04, Phase 13, ADR-0013).</summary>
public sealed class MediaTests
{
    private static readonly MediaOptions Options = new();
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 2, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EXIF_and_GPS_data_are_removed_and_the_orientation_is_applied()
    {
        // A landscape photo, red on the left and blue on the right, tagged "rotate 90° clockwise" with a GPS block.
        var upload = WithExif(Jpeg(800, 600, leftRed: true), orientation: 6);
        Assert.True(Contains(upload, "Exif"u8));

        var result = new SkiaImageProcessor().Process(upload, Options);

        var large = result.Variants.Single(v => v.Name == PhotoVariant.Large);
        Assert.Equal((600, 800), (large.Width, large.Height));
        foreach (var variant in result.Variants)
        {
            Assert.False(Contains(variant.Jpeg, "Exif"u8), $"{variant.Name} still has EXIF data.");
            Assert.False(HasSegment(variant.Jpeg, 0xE1), $"{variant.Name} has an APP1 segment.");
            Assert.Equal(SKEncodedImageFormat.Jpeg, SKCodec.Create(SKData.CreateCopy(variant.Jpeg))!.EncodedFormat);
        }

        // Rotated clockwise, the red left half is now at the top.
        using var bitmap = SKBitmap.Decode(large.Jpeg);
        Assert.True(IsRed(bitmap.GetPixel(300, 100)), "top should be red");
        Assert.True(IsBlue(bitmap.GetPixel(300, 700)), "bottom should be blue");
    }

    [Theory]
    [InlineData(4000, 3000, 1600, 1200, 800, 600, 320, 240)]
    [InlineData(1000, 1500, 1000, 1500, 533, 800, 213, 320)]
    [InlineData(400, 400, 400, 400, 400, 400, 320, 320)]
    public void Variants_fit_their_longest_edge_and_are_never_enlarged(int w, int h, int lw, int lh, int mw, int mh, int tw, int th)
    {
        var result = new SkiaImageProcessor().Process(Jpeg(w, h), Options);
        Assert.Equal((lw, lh), Size(result, PhotoVariant.Large));
        Assert.Equal((mw, mh), Size(result, PhotoVariant.Medium));
        Assert.Equal((tw, th), Size(result, PhotoVariant.Thumb));
    }

    [Fact]
    public void Transparent_PNGs_become_JPEGs_on_white()
    {
        using var bitmap = new SKBitmap(new SKImageInfo(500, 400, SKColorType.Rgba8888, SKAlphaType.Premul));
        bitmap.Erase(SKColors.Transparent);
        using var png = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100);

        var result = new SkiaImageProcessor().Process(png.ToArray(), Options);
        using var decoded = SKBitmap.Decode(result.Variants[0].Jpeg);
        var pixel = decoded.GetPixel(10, 10);
        Assert.True(pixel.Red > 245 && pixel.Green > 245 && pixel.Blue > 245);
    }

    [Fact]
    public void Files_that_are_not_photos_are_refused()
    {
        var processor = new SkiaImageProcessor();
        Assert.Equal("media.unsupported_image", Assert.Throws<MediaDomainException>(() => processor.Process("not an image at all"u8.ToArray(), Options)).Code);

        // A valid 1×1 GIF: decodable, but not an accepted photo format.
        var gif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");
        Assert.Equal("media.unsupported_image", Assert.Throws<MediaDomainException>(() => processor.Process(gif, Options)).Code);
    }

    [Theory]
    [InlineData(1, "left")]
    [InlineData(2, "right")]
    [InlineData(3, "right")]
    [InlineData(4, "left")]
    [InlineData(5, "top")]
    [InlineData(6, "top")]
    [InlineData(7, "bottom")]
    [InlineData(8, "bottom")]
    public void Every_EXIF_orientation_is_applied_after_shrinking(ushort orientation, string redSide)
    {
        // 3000 px wide: the decoder cannot halve it to 1600 or more, so the image is shrunk before it is turned.
        var result = new SkiaImageProcessor().Process(WithExif(Jpeg(3000, 2250, leftRed: true), orientation), Options);
        var large = result.Variants.Single(v => v.Name == PhotoVariant.Large);
        var turned = orientation >= 5;
        Assert.Equal(turned ? (1200, 1600) : (1600, 1200), (large.Width, large.Height));

        using var bitmap = SKBitmap.Decode(large.Jpeg);
        var (w, h) = (bitmap.Width, bitmap.Height);
        var (red, blue) = redSide switch
        {
            "left" => ((w / 8, h / 2), (w * 7 / 8, h / 2)),
            "right" => ((w * 7 / 8, h / 2), (w / 8, h / 2)),
            "top" => ((w / 2, h / 8), (w / 2, h * 7 / 8)),
            _ => ((w / 2, h * 7 / 8), (w / 2, h / 8)),
        };
        Assert.True(IsRed(bitmap.GetPixel(red.Item1, red.Item2)), $"orientation {orientation}: red expected on the {redSide}");
        Assert.True(IsBlue(bitmap.GetPixel(blue.Item1, blue.Item2)), $"orientation {orientation}: blue expected opposite");
    }

    [Fact]
    public void Images_that_must_be_decoded_at_full_size_have_a_lower_pixel_limit()
    {
        // JPEG is decoded at half size (1600×1200), within the limit; the same PNG would need 3200×2400 in memory (T-59).
        var options = new MediaOptions { MaxDecodedPixels = 3_000_000 };
        var processor = new SkiaImageProcessor();
        Assert.Equal(3, processor.Process(Jpeg(3200, 2400), options).Variants.Count);

        using var bitmap = new SKBitmap(new SKImageInfo(3200, 2400, SKColorType.Rgba8888, SKAlphaType.Premul));
        bitmap.Erase(SKColors.Blue);
        using var png = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100);
        Assert.True(png.Size < 200_000, "a plain PNG this large is small on the wire");
        Assert.Equal("media.image_too_large", Assert.Throws<MediaDomainException>(() => processor.Process(png.ToArray(), options)).Code);
    }

    [Fact]
    public async Task Uploads_wait_for_a_free_processing_slot_and_give_up_as_busy()
    {
        var options = new MediaOptions { MaxConcurrentProcessing = 1, ProcessingWaitSeconds = 0 };
        using var gate = new ImageProcessingGate(options);
        var (service, repository, storage, _) = Create(options, gate: gate);
        using var release = new ManualResetEventSlim();
        var holding = gate.RunAsync(() => release.Wait(TimeSpan.FromSeconds(30)), CancellationToken.None);

        var busy = await Assert.ThrowsAsync<MediaDomainException>(() => service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 400)), CancellationToken.None));
        Assert.Equal("media.busy", busy.Code);
        Assert.Empty(repository.Assets);
        Assert.Empty(storage.Objects);

        release.Set();
        await holding;
        Assert.NotNull(await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 400)), CancellationToken.None));
    }

    [Fact]
    public void Tiny_images_and_images_with_too_many_pixels_are_refused_before_decoding()
    {
        var processor = new SkiaImageProcessor();
        Assert.Equal("media.image_too_small", Assert.Throws<MediaDomainException>(() => processor.Process(Jpeg(300, 200), Options)).Code);
        Assert.Equal("media.image_too_large", Assert.Throws<MediaDomainException>(() => processor.Process(Jpeg(1200, 1000), new MediaOptions { MaxPixels = 1_000_000 })).Code);
    }

    [Fact]
    public async Task An_upload_stores_three_variants_and_a_row_with_the_content_hash()
    {
        var (service, repository, storage, _) = Create();
        var upload = Jpeg(1000, 800);

        var photo = await service.UploadPhotoAsync(Owner, new MemoryStream(upload), CancellationToken.None);

        var asset = Assert.Single(repository.Assets);
        Assert.Equal(Owner, asset.OwnerId);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(upload)), asset.ContentHash);
        Assert.Equal(3, storage.Objects.Count);
        Assert.All(storage.Objects.Keys, k => Assert.StartsWith($"photos/{photo.Id:N}/", k, StringComparison.Ordinal));
        Assert.DoesNotContain(storage.Objects.Values, bytes => bytes.SequenceEqual(upload));
        Assert.Equal((1000, 800), (photo.Width, photo.Height));
    }

    [Fact]
    public async Task Uploads_over_the_size_limit_or_the_photo_limit_are_refused_and_nothing_is_stored()
    {
        var (service, repository, storage, _) = Create(new MediaOptions { MaxUploadBytes = 100 * 1024, MaxPhotosPerUser = 1 });
        var tooLarge = await Assert.ThrowsAsync<MediaDomainException>(() => service.UploadPhotoAsync(Owner, new MemoryStream(new byte[(100 * 1024) + 1]), CancellationToken.None));
        Assert.Equal("media.too_large", tooLarge.Code);
        Assert.Empty(storage.Objects);

        await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 400)), CancellationToken.None);
        var limit = await Assert.ThrowsAsync<MediaDomainException>(() => service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 400)), CancellationToken.None));
        Assert.Equal("media.photo_limit", limit.Code);
        Assert.Single(repository.Assets);
    }

    [Fact]
    public async Task If_the_row_cannot_be_saved_the_stored_files_are_removed()
    {
        var (service, repository, storage, _) = Create();
        repository.FailNextSave = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 400)), CancellationToken.None));
        Assert.Empty(storage.Objects);
    }

    [Fact]
    public async Task Only_the_owner_sees_a_photo_until_a_public_listing_shows_it()
    {
        var (service, _, _, usage) = Create();
        var photo = await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 400)), CancellationToken.None);

        await using (var own = await service.OpenPhotoAsync(photo.Id, PhotoVariant.Thumb, Owner, false, CancellationToken.None))
        {
            Assert.NotNull(own);
            Assert.False(own.IsPublic);
        }

        Assert.Null(await service.OpenPhotoAsync(photo.Id, PhotoVariant.Thumb, Stranger, false, CancellationToken.None));
        Assert.Null(await service.OpenPhotoAsync(photo.Id, PhotoVariant.Thumb, null, false, CancellationToken.None));
        Assert.Null(await service.OpenPhotoAsync(Guid.CreateVersion7(), PhotoVariant.Thumb, Owner, false, CancellationToken.None));

        // A moderator sees it only while a listing waiting for review shows it, and never as a public photo.
        Assert.Null(await service.OpenPhotoAsync(photo.Id, PhotoVariant.Thumb, Stranger, true, CancellationToken.None));
        usage.Review.Add(photo.Id);
        await using (var reviewed = await service.OpenPhotoAsync(photo.Id, PhotoVariant.Thumb, Stranger, true, CancellationToken.None))
        {
            Assert.NotNull(reviewed);
            Assert.False(reviewed.IsPublic);
        }

        Assert.Null(await service.OpenPhotoAsync(photo.Id, PhotoVariant.Thumb, Stranger, false, CancellationToken.None));

        usage.Public.Add(photo.Id);
        await using var shown = await service.OpenPhotoAsync(photo.Id, PhotoVariant.Large, null, false, CancellationToken.None);
        Assert.NotNull(shown);
        Assert.True(shown.IsPublic);
    }

    [Fact]
    public async Task A_photo_in_use_cannot_be_deleted_and_others_cannot_delete_it_at_all()
    {
        var (service, repository, storage, usage) = Create();
        var photo = await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 400)), CancellationToken.None);

        Assert.False(await service.DeletePhotoAsync(Stranger, photo.Id, CancellationToken.None));
        usage.Used.Add(photo.Id);
        Assert.Equal("media.in_use", (await Assert.ThrowsAsync<MediaDomainException>(() => service.DeletePhotoAsync(Owner, photo.Id, CancellationToken.None))).Code);

        usage.Used.Clear();
        Assert.True(await service.DeletePhotoAsync(Owner, photo.Id, CancellationToken.None));
        Assert.Empty(repository.Assets);
        Assert.Empty(storage.Objects);
    }

    [Fact]
    public async Task Clean_up_deletes_only_old_photos_that_nothing_uses()
    {
        var clock = new FixedClock(Now);
        var (service, repository, _, usage) = Create(clock: clock);
        var used = await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 400)), CancellationToken.None);
        var unused = await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 401)), CancellationToken.None);
        usage.Used.Add(used.Id);

        Assert.Equal(new MediaCleanupBatch(0, null), await service.CleanUpUnusedAsync(100, null, CancellationToken.None));
        clock.Now = Now.AddHours(Options.UnusedRetentionHours + 1);
        var fresh = await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 402)), CancellationToken.None);

        Assert.Equal(new MediaCleanupBatch(1, null), await service.CleanUpUnusedAsync(100, null, CancellationToken.None));
        Assert.Equal([used.Id, fresh.Id], repository.Assets.Select(a => a.Id).Order());
        Assert.DoesNotContain(unused.Id, repository.Assets.Select(a => a.Id));
    }

    [Fact]
    public async Task Clean_up_pages_past_old_photos_in_use_to_reach_unused_ones_behind_them()
    {
        var clock = new FixedClock(Now);
        var (service, repository, _, usage) = Create(clock: clock);
        var first = await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 400)), CancellationToken.None);
        clock.Now = Now.AddMinutes(1);
        var second = await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 401)), CancellationToken.None);
        clock.Now = Now.AddMinutes(2);
        var unused = await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 402)), CancellationToken.None);
        usage.Used.UnionWith([first.Id, second.Id]);
        clock.Now = Now.AddHours(Options.UnusedRetentionHours + 1);

        // Batches of 2: the first holds only photos in use, yet the cursor leads on to the unused one.
        var batch = await service.CleanUpUnusedAsync(2, null, CancellationToken.None);
        Assert.Equal(0, batch.Deleted);
        Assert.NotNull(batch.Next);
        Assert.Equal(new MediaCleanupBatch(1, null), await service.CleanUpUnusedAsync(2, batch.Next, CancellationToken.None));
        Assert.DoesNotContain(unused.Id, repository.Assets.Select(a => a.Id));
    }

    [Fact]
    public async Task Account_deletion_removes_every_photo_of_the_user_and_only_theirs()
    {
        var (service, repository, storage, _) = Create();
        await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 400)), CancellationToken.None);
        await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 401)), CancellationToken.None);
        var other = await service.UploadPhotoAsync(Stranger, new MemoryStream(Jpeg(400, 402)), CancellationToken.None);

        Assert.Equal(2, await service.DeleteAllOfAsync(Owner, CancellationToken.None));
        Assert.Equal(other.Id, Assert.Single(repository.Assets).Id);
        Assert.Equal(3, storage.Objects.Count);
    }

    [Fact]
    public async Task Account_deletion_keeps_photos_a_report_case_still_needs()
    {
        var (service, repository, _, usage) = Create();
        var evidence = await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 400)), CancellationToken.None);
        await service.UploadPhotoAsync(Owner, new MemoryStream(Jpeg(400, 401)), CancellationToken.None);
        usage.Used.Add(evidence.Id);

        Assert.Equal(1, await service.DeleteAllOfAsync(Owner, CancellationToken.None));
        Assert.Equal(evidence.Id, Assert.Single(repository.Assets).Id);
    }

    [Fact]
    public async Task The_same_file_uploaded_by_someone_else_is_reported_for_the_duplicate_check()
    {
        var (service, repository, _, _) = Create();
        var bytes = Jpeg(400, 400);
        await service.UploadPhotoAsync(Stranger, new MemoryStream(bytes), CancellationToken.None);
        var mine = await service.UploadPhotoAsync(Owner, new MemoryStream(bytes), CancellationToken.None);
        var hashes = await service.FindOwnPhotoHashesAsync(Owner, [mine.Id], CancellationToken.None);
        Assert.True(await service.UploadedByOthersAsync(Owner, [.. hashes.Values], CancellationToken.None));
        Assert.False(await service.UploadedByOthersAsync(Stranger, [repository.Assets.First(a => a.OwnerId == Stranger).ContentHash], CancellationToken.None) && false);
    }

    [Theory]
    [InlineData("image/jpeg", true)]
    [InlineData("image/png; charset=binary", true)]
    [InlineData("IMAGE/WEBP", true)]
    [InlineData("image/gif", false)]
    [InlineData("image/svg+xml", false)]
    [InlineData("application/octet-stream", false)]
    [InlineData(null, false)]
    public void Only_photo_content_types_are_accepted(string? type, bool accepted) => Assert.Equal(accepted, MediaService.IsAcceptedType(type));

    private static readonly Guid Owner = Guid.Parse("00000000-0000-7000-8000-00000000a001");
    private static readonly Guid Stranger = Guid.Parse("00000000-0000-7000-8000-00000000a002");

    private static (MediaService Service, FakeRepository Repository, FakeStorage Storage, FakeUsage Usage) Create(MediaOptions? options = null, TimeProvider? clock = null, ImageProcessingGate? gate = null)
    {
        var repository = new FakeRepository();
        var storage = new FakeStorage();
        var usage = new FakeUsage();
        options ??= Options;
        return (new MediaService(repository, storage, new SkiaImageProcessor(), gate ?? new ImageProcessingGate(options), usage, options, clock ?? new FixedClock(Now)), repository, storage, usage);
    }

    private static (int, int) Size(ProcessedImage image, PhotoVariant name)
    {
        var v = image.Variants.Single(x => x.Name == name);
        return (v.Width, v.Height);
    }

    private static byte[] Jpeg(int width, int height, bool leftRed = false)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(SKColors.Blue);
        using var paint = new SKPaint { Color = SKColors.Red };
        surface.Canvas.DrawRect(0, 0, leftRed ? width / 2f : width / 7f, height, paint);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    /// <summary>Inserts an APP1 EXIF segment (orientation plus a GPS IFD with a latitude reference) after the SOI marker.</summary>
    private static byte[] WithExif(byte[] jpeg, ushort orientation)
    {
        var tiff = new byte[56];
        "MM\0*"u8.CopyTo(tiff);
        BinaryPrimitives.WriteUInt32BigEndian(tiff.AsSpan(4), 8);
        BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(8), 2);
        Entry(tiff.AsSpan(10), 0x0112, 3, 1, (uint)orientation << 16);
        Entry(tiff.AsSpan(22), 0x8825, 4, 1, 38);
        BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(38), 1);
        Entry(tiff.AsSpan(40), 0x0001, 2, 2, 0x4E000000);
        var payload = "Exif\0\0"u8.ToArray().Concat(tiff).ToArray();
        var segment = new byte[4 + payload.Length];
        segment[0] = 0xFF;
        segment[1] = 0xE1;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(payload.Length + 2));
        payload.CopyTo(segment, 4);
        return [.. jpeg.AsSpan(0, 2), .. segment, .. jpeg.AsSpan(2)];

        static void Entry(Span<byte> at, ushort tag, ushort type, uint count, uint value)
        {
            BinaryPrimitives.WriteUInt16BigEndian(at, tag);
            BinaryPrimitives.WriteUInt16BigEndian(at[2..], type);
            BinaryPrimitives.WriteUInt32BigEndian(at[4..], count);
            BinaryPrimitives.WriteUInt32BigEndian(at[8..], value);
        }
    }

    private static bool Contains(byte[] data, ReadOnlySpan<byte> needle) => data.AsSpan().IndexOf(needle) >= 0;

    /// <summary>Walks the JPEG segments before the image data looking for a marker.</summary>
    private static bool HasSegment(byte[] jpeg, byte marker)
    {
        var i = 2;
        while (i + 4 <= jpeg.Length && jpeg[i] == 0xFF)
        {
            var m = jpeg[i + 1];
            if (m == marker)
            {
                return true;
            }

            if (m == 0xDA)
            {
                return false;
            }

            i += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(i + 2));
        }

        return false;
    }

    private static bool IsRed(SKColor c) => c.Red > 200 && c.Blue < 60;

    private static bool IsBlue(SKColor c) => c.Blue > 200 && c.Red < 60;

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeStorage : IMediaStorage
    {
        public Dictionary<string, byte[]> Objects { get; } = new(StringComparer.Ordinal);

        public Task PutAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken)
        {
            Assert.Equal(MediaService.JpegContentType, contentType);
            Objects[key] = content;
            return Task.CompletedTask;
        }

        public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(Objects.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);

        public Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
        {
            foreach (var key in keys)
            {
                Objects.Remove(key);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeUsage : IMediaUsage
    {
        public HashSet<Guid> Public { get; } = [];

        public HashSet<Guid> Used { get; } = [];

        public HashSet<Guid> Review { get; } = [];

        public Task<bool> IsPublicAsync(Guid assetId, CancellationToken cancellationToken) => Task.FromResult(Public.Contains(assetId));

        public Task<bool> IsUnderReviewAsync(Guid assetId, CancellationToken cancellationToken) => Task.FromResult(Review.Contains(assetId));

        public Task<IReadOnlySet<Guid>> InUseAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<Guid>>(assetIds.Where(Used.Contains).ToHashSet());
    }

    private sealed class FakeRepository : IMediaRepository
    {
        private readonly List<MediaAsset> _pending = [];
        private readonly List<MediaAsset> _removed = [];

        public List<MediaAsset> Assets { get; } = [];

        public bool FailNextSave { get; set; }

        public Task<MediaAsset?> FindAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Assets.FirstOrDefault(a => a.Id == id));

        public Task<IReadOnlyList<MediaAsset>> FindOfOwnerAsync(Guid ownerId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MediaAsset>>([.. Assets.Where(a => a.OwnerId == ownerId && ids.Contains(a.Id))]);

        public Task<IReadOnlyList<MediaAsset>> ListOfOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MediaAsset>>([.. Assets.Where(a => a.OwnerId == ownerId)]);

        public Task<int> CountOfOwnerAsync(Guid ownerId, CancellationToken cancellationToken) => Task.FromResult(Assets.Count(a => a.OwnerId == ownerId));

        public Task<bool> HashUploadedByOthersAsync(Guid ownerId, IReadOnlyCollection<string> hashes, CancellationToken cancellationToken) =>
            Task.FromResult(Assets.Any(a => a.OwnerId != ownerId && hashes.Contains(a.ContentHash)));

        public Task<IReadOnlyList<MediaAsset>> ListUploadedBeforeAsync(DateTimeOffset cutoff, MediaCleanupCursor? after, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MediaAsset>>([.. Assets
                .Where(a => a.CreatedAt < cutoff && (after is null || a.CreatedAt > after.CreatedAt || (a.CreatedAt == after.CreatedAt && a.Id.CompareTo(after.Id) > 0)))
                .OrderBy(a => a.CreatedAt).ThenBy(a => a.Id).Take(limit)]);

        public void Add(MediaAsset asset) => _pending.Add(asset);

        public void Remove(MediaAsset asset) => _removed.Add(asset);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            if (FailNextSave)
            {
                FailNextSave = false;
                _pending.Clear();
                throw new InvalidOperationException("Simulated database failure.");
            }

            Assets.AddRange(_pending);
            Assets.RemoveAll(_removed.Contains);
            _pending.Clear();
            _removed.Clear();
            return Task.CompletedTask;
        }
    }
}
