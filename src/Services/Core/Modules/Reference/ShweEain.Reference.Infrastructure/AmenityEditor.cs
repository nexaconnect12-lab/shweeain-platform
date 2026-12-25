using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ShweEain.Reference.Application;
using ShweEain.Reference.Domain;
using ShweEain.Reference.Infrastructure.Persistence;

namespace ShweEain.Reference.Infrastructure;

/// <summary>
/// Single amenity changes from the admin portal (ADR-0022), recorded as an import run with the editor in the same
/// transaction. Shares the importer's lock. Other instances see a change when their cached copy lapses
/// (<see cref="ReferenceOptions.CacheSeconds"/>).
/// </summary>
internal sealed class AmenityEditor(ReferenceDbContext db, ReferenceCache cache, TimeProvider clock) : IAmenityEditor
{
    public async Task<EditableAmenities> GetAsync(CancellationToken cancellationToken)
    {
        var categories = await db.AmenityCategories.OrderBy(c => c.SortOrder).ToListAsync(cancellationToken).ConfigureAwait(false);
        var amenities = await db.Amenities.ToListAsync(cancellationToken).ConfigureAwait(false);
        return new EditableAmenities(
            [.. categories.Select(c => new AmenityCategoryName(c.Key, ReferenceNameDto.From(c.Name)))],
            [.. amenities.OrderBy(a => a.Category.SortOrder).ThenBy(a => a.SortOrder).ThenBy(a => a.Key, StringComparer.Ordinal)
                .Select(a => new EditableAmenity(a.Id, a.Key, a.Category.Key, ReferenceNameDto.From(a.Name), a.IsActive, a.SortOrder, a.EditedAt, Revision(a)))]);
    }

    public Task<AmenityChange> CreateAsync(Guid editorId, string key, AmenityEdit edit, CancellationToken cancellationToken) =>
        EditAsync(editorId, async ct =>
        {
            ArgumentNullException.ThrowIfNull(edit);
            var normalized = ReferenceCodes.Key(key);
            if (await db.Amenities.AnyAsync(a => a.Key == normalized, ct).ConfigureAwait(false))
            {
                throw new ReferenceDomainException("reference.key_taken", $"'{normalized}' already exists.");
            }

            var amenity = Amenity.Create(normalized, await CategoryAsync(edit, ct).ConfigureAwait(false), Name(edit), normalized, edit.IsActive, edit.SortOrder);
            db.Amenities.Add(amenity);
            return (amenity, string.Join("; ", Facts(amenity).Where(f => f.Value is not null).Select(f => $"{f.Label}: {f.Value}")));
        }, cancellationToken);

    public Task<AmenityChange> UpdateAsync(Guid editorId, int id, long revision, AmenityEdit edit, CancellationToken cancellationToken) =>
        EditAsync(editorId, async ct =>
        {
            ArgumentNullException.ThrowIfNull(edit);
            var amenity = await db.Amenities.Include(a => a.Category).SingleOrDefaultAsync(a => a.Id == id, ct).ConfigureAwait(false)
                ?? throw new ReferenceDomainException("reference.not_found", "The amenity was not found.");
            if (Revision(amenity) != revision)
            {
                throw new ReferenceDomainException("reference.changed", "Someone else changed this amenity in the meantime.");
            }

            var before = Facts(amenity);
            if (!amenity.Update(await CategoryAsync(edit, ct).ConfigureAwait(false), Name(edit), amenity.IconKey, edit.IsActive, edit.SortOrder))
            {
                return (amenity, null);
            }

            var changes = before.Zip(Facts(amenity)).Where(p => p.First.Value != p.Second.Value)
                .Select(p => $"{p.First.Label}: {p.First.Value ?? "none"} → {p.Second.Value ?? "none"}");
            return (amenity, string.Join("; ", changes));
        }, cancellationToken);

    private async Task<AmenityChange> EditAsync(Guid editorId, Func<CancellationToken, Task<(Amenity Amenity, string? Summary)>> edit, CancellationToken cancellationToken)
    {
        if (editorId == Guid.Empty)
        {
            throw new ArgumentException("An edit needs an editor.", nameof(editorId));
        }

        var change = await db.Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({ReferenceDatasetImporter.AdvisoryLockKey})", ct).ConfigureAwait(false);
            var (amenity, summary) = await edit(ct).ConfigureAwait(false);
            if (summary is null)
            {
                return new AmenityChange(amenity.Id, amenity.Key, null);
            }

            var now = clock.GetUtcNow();
            amenity.MarkEdited(now);
            var details = JsonSerializer.Serialize(new { EditorId = editorId, amenity.Key, Change = summary });
            var version = await db.ImportRuns.Where(r => r.Dataset == ReferenceDatasetImporter.PortalDataset).MaxAsync(r => (int?)r.Version, ct).ConfigureAwait(false) ?? 0;
            db.ImportRuns.Add(new ReferenceImportRun
            {
                Dataset = ReferenceDatasetImporter.PortalDataset,
                Version = version + 1,
                Checksum = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(details))),
                Synthetic = false,
                Source = "Admin portal",
                Summary = details,
                AppliedAt = now,
            });
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return new AmenityChange(amenity.Id, amenity.Key, summary);
        }, cancellationToken).ConfigureAwait(false);
        cache.Invalidate();
        return change;
    }

    private async Task<AmenityCategory> CategoryAsync(AmenityEdit edit, CancellationToken ct)
    {
        var key = ReferenceCodes.Key(edit.CategoryKey);
        return await db.AmenityCategories.SingleOrDefaultAsync(c => c.Key == key, ct).ConfigureAwait(false)
            ?? throw new ReferenceDomainException("reference.category_not_found", $"Category '{key}' does not exist.");
    }

    private long Revision(Amenity amenity) => (uint)db.Entry(amenity).Property(ReferenceDbContext.RevisionProperty).CurrentValue!;

    private static ReferenceName Name(AmenityEdit edit) => ReferenceName.Create(edit.Name?.En, edit.Name?.My);

    private static List<(string Label, string? Value)> Facts(Amenity a) =>
    [
        ("English name", a.Name.En), ("Myanmar name", a.Name.My), ("group", a.Category.Key),
        ("shown", a.IsActive ? "yes" : "no"), ("order", a.SortOrder.ToString(CultureInfo.InvariantCulture)),
    ];
}
