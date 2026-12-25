using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ShweEain.Location.Application;
using ShweEain.Location.Domain;
using ShweEain.Location.Infrastructure.Persistence;

namespace ShweEain.Location.Infrastructure;

/// <summary>
/// Single changes from the admin portal (ADR-0022). Each one is recorded as an import run named
/// <see cref="LocationDatasetImporter.PortalDataset"/>: its ID is the event version, so search applies edits and
/// imports in the order they happened, and the run keeps who changed what in the same transaction. Edits and imports
/// share one advisory lock.
/// </summary>
internal sealed class LocationEditor(LocationDbContext db, LocationOptions options, TimeProvider clock) : ILocationEditor
{
    private readonly record struct Fact(string Label, string? Value);

    public async Task<EditableLocationData> GetAsync(CancellationToken cancellationToken)
    {
        var country = options.DefaultCountryCode;
        var lines = await db.TransitLines.Where(l => l.CountryCode == country).OrderBy(l => l.SortOrder).ThenBy(l => l.Code).ToListAsync(cancellationToken).ConfigureAwait(false);
        var stations = await Stations().ToListAsync(cancellationToken).ConfigureAwait(false);
        var areas = await db.Areas.Where(a => a.CountryCode == country).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new EditableLocationData(
            [.. lines.Select(l => new EditableTransitLine(l.Id, l.Code, EnumText.ToText(l.TransportType), l.Colour, NameDto.From(l.Name), l.SortOrder, l.EditedAt, Revision(l)))],
            [.. stations.OrderBy(s => s.Name.En, StringComparer.Ordinal).Select(s => new EditableStation(
                s.Id, s.Key, NameDto.From(s.Name), s.Location.Latitude, s.Location.Longitude, s.OpenedOn, s.ClosedOn,
                [.. s.Lines.OrderBy(l => l.Line.SortOrder).Select(l => new StationLineRecord(l.Line.Code, l.StationCode, l.Sequence))], s.EditedAt, Revision(s)))],
            [.. areas.OrderBy(a => a.Type).ThenBy(a => a.Name.En, StringComparer.Ordinal).Select(a => new EditableArea(
                a.Id, a.Key, EnumText.ToText(a.Type), NameDto.From(a.Name), a.Parent?.Key, a.EditedAt, Revision(a)))]);
    }

    public Task<LocationChange> CreateStationAsync(Guid editorId, string key, StationEdit edit, CancellationToken cancellationToken) =>
        EditAsync(editorId, async (work, ct) =>
        {
            ArgumentNullException.ThrowIfNull(edit);
            var stations = await Stations().ToListAsync(ct).ConfigureAwait(false);
            var normalized = LocationCodes.ExternalKey(key);
            RequireFree(stations.Any(s => s.Key == normalized), normalized);
            var station = TransitStation.Create(normalized, options.DefaultCountryCode, Name(edit.Name), GeoPoint.Create(edit.Latitude, edit.Longitude),
                edit.OpenedOn, edit.ClosedOn, await SpecsAsync(edit.Lines, ct).ConfigureAwait(false));
            Place(station, stations, work);
            db.TransitStations.Add(station);
            work.Stations.Add(station);
            return new Edited(() => station.Id, station.Key, [], Facts(station));
        }, cancellationToken);

    public Task<LocationChange> UpdateStationAsync(Guid editorId, int id, long revision, StationEdit edit, CancellationToken cancellationToken) =>
        EditAsync(editorId, async (work, ct) =>
        {
            ArgumentNullException.ThrowIfNull(edit);
            var stations = await Stations().ToListAsync(ct).ConfigureAwait(false);
            var station = Require(stations.Find(s => s.Id == id), revision);
            var before = Facts(station);
            if (!station.Update(Name(edit.Name), GeoPoint.Create(edit.Latitude, edit.Longitude), edit.OpenedOn, edit.ClosedOn, await SpecsAsync(edit.Lines, ct).ConfigureAwait(false)))
            {
                return Unchanged(id, station.Key);
            }

            stations.Remove(station);
            Place(station, stations, work);
            work.Stations.Add(station);
            return new Edited(() => id, station.Key, before, Facts(station));
        }, cancellationToken);

    public Task<LocationChange> CreateLineAsync(Guid editorId, string code, TransitLineEdit edit, CancellationToken cancellationToken) =>
        EditAsync(editorId, async (work, ct) =>
        {
            ArgumentNullException.ThrowIfNull(edit);
            var normalized = LocationCodes.LineCode(code);
            RequireFree(await db.TransitLines.AnyAsync(l => l.CountryCode == options.DefaultCountryCode && l.Code == normalized, ct).ConfigureAwait(false), normalized);
            var line = TransitLine.Create(options.DefaultCountryCode, normalized, Transport(edit.TransportType), edit.Colour, Name(edit.Name), edit.SortOrder);
            db.TransitLines.Add(line);
            work.Lines.Add(line);
            return new Edited(() => line.Id, line.Code, [], Facts(line));
        }, cancellationToken);

    public Task<LocationChange> UpdateLineAsync(Guid editorId, int id, long revision, TransitLineEdit edit, CancellationToken cancellationToken) =>
        EditAsync(editorId, async (work, ct) =>
        {
            ArgumentNullException.ThrowIfNull(edit);
            var line = Require(await db.TransitLines.SingleOrDefaultAsync(l => l.Id == id && l.CountryCode == options.DefaultCountryCode, ct).ConfigureAwait(false), revision);
            var before = Facts(line);
            if (!line.Update(Transport(edit.TransportType), edit.Colour, Name(edit.Name), edit.SortOrder))
            {
                return Unchanged(id, line.Code);
            }

            work.Lines.Add(line);
            return new Edited(() => id, line.Code, before, Facts(line));
        }, cancellationToken);

    public Task<LocationChange> CreateAreaAsync(Guid editorId, string key, string type, AreaEdit edit, CancellationToken cancellationToken) =>
        EditAsync(editorId, async (work, ct) =>
        {
            ArgumentNullException.ThrowIfNull(edit);
            if (!EnumText.TryParse<AreaType>(type, out var parsed))
            {
                throw new LocationDomainException("location.area_type_invalid", "The area type is region, planning_area or district.");
            }

            var areas = await AreasAsync(ct).ConfigureAwait(false);
            var normalized = LocationCodes.ExternalKey(key);
            RequireFree(areas.Any(a => a.Key == normalized), normalized);
            var area = Area.Create(normalized, options.DefaultCountryCode, parsed, Name(edit.Name), Parent(areas, edit.ParentKey));
            db.Areas.Add(area);
            work.Areas.Add(area);
            return new Edited(() => area.Id, area.Key, [], Facts(area));
        }, cancellationToken);

    public Task<LocationChange> UpdateAreaAsync(Guid editorId, int id, long revision, AreaEdit edit, CancellationToken cancellationToken) =>
        EditAsync(editorId, async (work, ct) =>
        {
            ArgumentNullException.ThrowIfNull(edit);
            var areas = await AreasAsync(ct).ConfigureAwait(false);
            var area = Require(areas.Find(a => a.Id == id), revision);
            var before = Facts(area);
            if (!area.Update(area.Type, Name(edit.Name), Parent(areas, edit.ParentKey)))
            {
                return Unchanged(id, area.Key);
            }

            work.Areas.Add(area);
            return new Edited(() => id, area.Key, before, Facts(area));
        }, cancellationToken);

    private async Task<LocationChange> EditAsync(Guid editorId, Func<Work, CancellationToken, Task<Edited>> edit, CancellationToken cancellationToken)
    {
        if (editorId == Guid.Empty)
        {
            throw new ArgumentException("An edit needs an editor.", nameof(editorId));
        }

        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LocationDatasetImporter.AdvisoryLockKey})", ct).ConfigureAwait(false);
            var work = new Work();
            var edited = await edit(work, ct).ConfigureAwait(false);
            if (edited.After is null)
            {
                return new LocationChange(edited.Id(), edited.Key, null);
            }

            var now = clock.GetUtcNow();
            foreach (var record in work.Areas.Concat<IPortalEditable>(work.Lines).Concat(work.Stations))
            {
                record.MarkEdited(now);
            }

            var summary = Summarize(edited.Before, edited.After, work.Moved);
            var details = JsonSerializer.Serialize(new { EditorId = editorId, edited.Key, Change = summary });
            var version = await db.ImportRuns.Where(r => r.Dataset == LocationDatasetImporter.PortalDataset).MaxAsync(r => (int?)r.Version, ct).ConfigureAwait(false) ?? 0;
            var run = new ImportRun
            {
                Dataset = LocationDatasetImporter.PortalDataset,
                Version = version + 1,
                Checksum = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(details))),
                Synthetic = false,
                Source = "Admin portal",
                Summary = details,
                AppliedAt = now,
            };
            db.ImportRuns.Add(run);
            await db.SaveChangesAsync(ct).ConfigureAwait(false); // assigns the IDs the events carry
            db.Outbox.AddRange(work.Areas.Select(a => LocationEvents.AreaChanged(a, run.Id, now))
                .Concat(work.Lines.Select(l => LocationEvents.LineChanged(l, run.Id, now)))
                .Concat(work.Stations.Select(s => LocationEvents.StationChanged(s, run.Id, now))));
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return new LocationChange(edited.Id(), edited.Key, summary);
        }, cancellationToken).ConfigureAwait(false);
    }

    private IQueryable<TransitStation> Stations() =>
        db.TransitStations.Include(s => s.Lines).ThenInclude(l => l.Line).Where(s => s.CountryCode == options.DefaultCountryCode).AsSplitQuery();

    private Task<List<Area>> AreasAsync(CancellationToken ct) => db.Areas.Where(a => a.CountryCode == options.DefaultCountryCode).ToListAsync(ct);

    private long Revision(object entity) => (uint)db.Entry(entity).Property(LocationDbContext.RevisionProperty).CurrentValue!;

    private T Require<T>(T? record, long revision)
        where T : class
    {
        if (record is null)
        {
            throw new LocationDomainException("location.not_found", "The record was not found.");
        }

        return Revision(record) == revision
            ? record
            : throw new LocationDomainException("location.changed", "Someone else changed this record in the meantime.");
    }

    private static void RequireFree(bool taken, string key)
    {
        if (taken)
        {
            throw new LocationDomainException("location.key_taken", $"'{key}' already exists.");
        }
    }

    private async Task<List<StationLineSpec>> SpecsAsync(IReadOnlyList<StationLineRecord> requested, CancellationToken ct)
    {
        var lines = await db.TransitLines.Where(l => l.CountryCode == options.DefaultCountryCode).ToDictionaryAsync(l => l.Code, ct).ConfigureAwait(false);
        return [.. requested.Select(r => lines.TryGetValue(LocationCodes.LineCode(r.LineCode), out var line)
            ? new StationLineSpec(line, r.StationCode, r.Sequence)
            : throw new LocationDomainException("location.line_not_found", $"Line '{r.LineCode}' does not exist."))];
    }

    /// <summary>
    /// Checks a station against all the others: its codes are free, it is not implausibly far away (swapped or mistyped
    /// coordinates), and where its position on a line is taken, the stations from there move on by one up to the next gap.
    /// </summary>
    private void Place(TransitStation station, List<TransitStation> others, Work work)
    {
        if (others.Count > 0 && others.Min(o => DistanceMeters(o.Location, station.Location)) > options.MaxStationGapMeters)
        {
            throw new LocationDomainException("location.station_too_far", string.Create(CultureInfo.InvariantCulture,
                $"This point is more than {options.MaxStationGapMeters / 1000.0:0.#} km from every other station. Check latitude and longitude."));
        }

        foreach (var own in station.Lines)
        {
            var onLine = others.SelectMany(o => o.Lines.Where(l => l.Line.Code == own.Line.Code).Select(l => (Station: o, l.StationCode, l.Sequence))).ToList();
            if (onLine.Find(m => m.StationCode == own.StationCode) is { Station: { } holder })
            {
                throw new LocationDomainException("location.station_code_taken", $"{own.StationCode} on line {own.Line.Code} already belongs to {holder.Name.En}.");
            }

            var bySequence = onLine.ToDictionary(m => m.Sequence, m => m.Station);
            for (var position = own.Sequence; bySequence.TryGetValue(position, out var next); position++)
            {
                next.MoveOnLine(own.Line.Code, position + 1);
                work.Moved++;
                if (!work.Stations.Contains(next))
                {
                    work.Stations.Add(next);
                }
            }
        }
    }

    private static double DistanceMeters(GeoPoint a, GeoPoint b)
    {
        const double EarthRadius = 6_371_000;
        var (latA, latB) = (double.DegreesToRadians(a.Latitude), double.DegreesToRadians(b.Latitude));
        var (dLat, dLon) = (latB - latA, double.DegreesToRadians(b.Longitude - a.Longitude));
        var h = Math.Pow(Math.Sin(dLat / 2), 2) + (Math.Cos(latA) * Math.Cos(latB) * Math.Pow(Math.Sin(dLon / 2), 2));
        return 2 * EarthRadius * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    private static Area? Parent(List<Area> areas, string? key) =>
        string.IsNullOrWhiteSpace(key) ? null
            : areas.Find(a => a.Key == LocationCodes.ExternalKey(key)) ?? throw new LocationDomainException("location.area_parent_invalid", $"Area '{key}' does not exist.");

    private static TransportType Transport(string? value) =>
        EnumText.TryParse<TransportType>(value, out var type) ? type : throw new LocationDomainException("location.transport_type_invalid", "The type is mrt or lrt.");

    private static LocalizedName Name(NameRecord? name) => LocalizedName.Create(name?.En, name?.My);

    private static List<Fact> Facts(TransitStation s) =>
    [
        new("English name", s.Name.En), new("Myanmar name", s.Name.My),
        new("position", string.Create(CultureInfo.InvariantCulture, $"{s.Location.Latitude}, {s.Location.Longitude}")),
        new("opened", Date(s.OpenedOn)), new("closed", s.ClosedOn is { } closed ? Date(closed) : null),
        new("lines", string.Join(", ", s.Lines.OrderBy(l => l.Line.Code, StringComparer.Ordinal).Select(l => $"{l.Line.Code} {l.StationCode} no. {l.Sequence}"))),
    ];

    private static List<Fact> Facts(TransitLine l) =>
    [
        new("English name", l.Name.En), new("Myanmar name", l.Name.My), new("type", EnumText.ToText(l.TransportType)),
        new("colour", l.Colour), new("order", l.SortOrder.ToString(CultureInfo.InvariantCulture)),
    ];

    private static List<Fact> Facts(Area a) =>
        [new("English name", a.Name.En), new("Myanmar name", a.Name.My), new("type", EnumText.ToText(a.Type)), new("inside", a.Parent?.Key)];

    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Summarize(List<Fact> before, List<Fact> after, int moved)
    {
        var changes = after.Select((fact, i) => (fact.Label, Old: before.Count > i ? before[i].Value : null, New: fact.Value))
            .Where(c => c.Old != c.New)
            .Select(c => before.Count == 0 ? $"{c.Label}: {c.New}" : $"{c.Label}: {c.Old ?? "none"} → {c.New ?? "none"}");
        var text = string.Join("; ", changes);
        return moved == 0 ? text : string.Create(CultureInfo.InvariantCulture, $"{text}; other stations moved on by one: {moved}");
    }

    private static Edited Unchanged(int id, string key) => new(() => id, key, [], null);

    private sealed record Edited(Func<int> Id, string Key, List<Fact> Before, List<Fact>? After);

    private sealed class Work
    {
        public List<Area> Areas { get; } = [];

        public List<TransitLine> Lines { get; } = [];

        public List<TransitStation> Stations { get; } = [];

        public int Moved { get; set; }
    }
}
