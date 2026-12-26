using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ShweEain.Location.Application;
using ShweEain.Location.Domain;
using ShweEain.Location.Infrastructure.Persistence;

namespace ShweEain.Location.Infrastructure;

/// <summary>
/// Applies a <see cref="LocationDataset"/> in one transaction, matching records by natural key (country code, area
/// key, line code, station key, postal code). Rules:
/// <list type="bullet">
/// <item>The same dataset version with the same checksum is a no-op (<see cref="ImportStatus.AlreadyApplied"/>).</item>
/// <item>The same version with different content, or a version lower than one already applied, is rejected.</item>
/// <item>Every record is validated by the domain; any error aborts the whole import (nothing is written).</item>
/// <item>Records absent from the file are kept. Stations are retired with <c>closedOn</c>.</item>
/// </list>
/// Imports are serialised with a transaction-level advisory lock. Every added or changed area, line, station and
/// postal address is written to <c>location.outbox</c> in the same transaction (search replicates them, ADR-0005);
/// the import run's ID is the aggregate version, so later imports always carry higher versions.
/// </summary>
internal sealed class LocationDatasetImporter(LocationDbContext db, TimeProvider clock) : ILocationDatasetImporter, ILocationEventPublisher
{
    internal const long AdvisoryLockKey = 0x5348_5745_4C4F_4331; // "SHWELOC1"

    /// <summary>Import-run name of single changes made in the admin portal; no file may use it.</summary>
    internal const string PortalDataset = "admin-portal";

    public async Task<ImportResult> ImportAsync(LocationDataset dataset, string checksum, bool overwriteEdits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ValidateHeader(dataset, checksum);

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdvisoryLockKey})", ct).ConfigureAwait(false);

            var previous = await db.ImportRuns.AsNoTracking()
                .Where(r => r.Dataset == dataset.Dataset)
                .OrderByDescending(r => r.Version)
                .ToListAsync(ct).ConfigureAwait(false);

            var sameVersion = previous.FirstOrDefault(r => r.Version == dataset.Version);
            if (sameVersion is not null)
            {
                if (sameVersion.Checksum == checksum)
                {
                    return new ImportResult(ImportStatus.AlreadyApplied, dataset.Dataset, dataset.Version, checksum,
                        ImportCounts.None, ImportCounts.None, ImportCounts.None, ImportCounts.None, ImportCounts.None);
                }

                throw new DatasetValidationException([$"Version {dataset.Version} of '{dataset.Dataset}' was already applied with different content. Increase the version."]);
            }

            if (previous.Count > 0 && previous[0].Version > dataset.Version)
            {
                throw new DatasetValidationException([$"Version {previous[0].Version} of '{dataset.Dataset}' is already applied; version {dataset.Version} is older."]);
            }

            var run = new Run(db, overwriteEdits);
            await run.LoadAsync(dataset, ct).ConfigureAwait(false);
            var result = run.Apply(dataset, checksum);

            var importRun = new ImportRun
            {
                Dataset = dataset.Dataset,
                Version = dataset.Version,
                Checksum = checksum,
                Synthetic = dataset.Synthetic,
                Source = dataset.Source,
                Summary = JsonSerializer.Serialize(new { result.Countries, result.Areas, result.TransitLines, result.TransitStations, result.PostalAddresses }),
                AppliedAt = clock.GetUtcNow(),
            };
            db.ImportRuns.Add(importRun);

            // First save assigns the identity IDs the events carry; the outbox rows follow in the same transaction.
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await SaveBoundariesAsync(dataset.Areas, ct).ConfigureAwait(false);
            AddEvents(run.ChangedAreas, run.ChangedLines, run.ChangedStations, run.ChangedPostal, importRun.Id, importRun.AppliedAt);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return result;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the current state of every area, line, station and postal address to the outbox, at the latest import
    /// version. Used once to feed a search read model that missed earlier imports; consumers skip what they already have.
    /// </summary>
    public async Task<int> RepublishAllAsync(CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdvisoryLockKey})", ct).ConfigureAwait(false);
            var version = await db.ImportRuns.MaxAsync(r => (int?)r.Id, ct).ConfigureAwait(false);
            if (version is null)
            {
                return 0;
            }

            var areas = await db.Areas.ToListAsync(ct).ConfigureAwait(false);
            var lines = await db.TransitLines.ToListAsync(ct).ConfigureAwait(false);
            var stations = await db.TransitStations.Include(s => s.Lines).ThenInclude(l => l.Line).ToListAsync(ct).ConfigureAwait(false);
            var postal = await db.PostalAddresses.Include(p => p.Area).ToListAsync(ct).ConfigureAwait(false);
            var count = AddEvents(areas, lines, stations, postal, version.Value, clock.GetUtcNow());
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return count;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Boundaries are only used inside the database, so they are not part of the EF model.</summary>
    private async Task SaveBoundariesAsync(IReadOnlyList<AreaRecord> areas, CancellationToken cancellationToken)
    {
        for (var i = 0; i < areas.Count; i++)
        {
            if (areas[i].Boundary is not { ValueKind: not JsonValueKind.Null } boundary)
            {
                continue;
            }

            var (country, key, json) = (LocationCodes.CountryCode(areas[i].CountryCode), LocationCodes.ExternalKey(areas[i].Key), boundary.GetRawText());
            try
            {
                await db.Database.ExecuteSqlAsync($"""
                    UPDATE location.area SET boundary = ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_SetSRID(ST_GeomFromGeoJSON({json}), 4326)), 3))::geography
                    WHERE country_code = {country} AND key = {key}
                    """, cancellationToken).ConfigureAwait(false);
            }
            catch (PostgresException ex) when (!ex.IsTransient)
            {
                throw new DatasetValidationException([$"areas[{i}]: the boundary is not a GeoJSON polygon ({ex.MessageText})."]);
            }
        }
    }

    private int AddEvents(IEnumerable<Area> areas, IEnumerable<TransitLine> lines, IEnumerable<TransitStation> stations, IEnumerable<PostalAddress> postal, long version, DateTimeOffset at)
    {
        var messages = areas.Select(a => LocationEvents.AreaChanged(a, version, at))
            .Concat(lines.Select(l => LocationEvents.LineChanged(l, version, at)))
            .Concat(stations.Select(s => LocationEvents.StationChanged(s, version, at)))
            .Concat(postal.Select(p => LocationEvents.PostalAddressChanged(p, version, at)))
            .ToList();
        db.Outbox.AddRange(messages);
        return messages.Count;
    }

    private static void ValidateHeader(LocationDataset dataset, string checksum)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(dataset.Dataset) || dataset.Dataset.Length > 80)
        {
            errors.Add("dataset: a name of up to 80 characters is required.");
        }

        if (dataset.Dataset == PortalDataset)
        {
            errors.Add($"dataset: '{PortalDataset}' is reserved.");
        }

        if (dataset.Version < 1)
        {
            errors.Add("version: must be 1 or more.");
        }

        if (!dataset.Synthetic && string.IsNullOrWhiteSpace(dataset.Source))
        {
            errors.Add("source: real (non-synthetic) data must name its source and licence (D-08).");
        }

        if (checksum is not { Length: 64 } || !checksum.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f'))
        {
            errors.Add("checksum: expected a lower-case SHA-256 hex string.");
        }

        if (errors.Count > 0)
        {
            throw new DatasetValidationException(errors);
        }
    }

    /// <summary>State of one import: existing records loaded once, then updated in memory and saved together.</summary>
    private sealed class Run(LocationDbContext db, bool overwriteEdits)
    {
        private readonly List<string> _errors = [];
        private Dictionary<string, Country> _countries = [];
        private Dictionary<(string Country, string Key), Area> _areas = [];
        private Dictionary<(string Country, string Code), TransitLine> _lines = [];
        private Dictionary<(string Country, string Key), TransitStation> _stations = [];
        private Dictionary<(string Country, string Code), PostalAddress> _postal = [];

        public List<Area> ChangedAreas { get; } = [];

        public List<TransitLine> ChangedLines { get; } = [];

        public List<TransitStation> ChangedStations { get; } = [];

        public List<PostalAddress> ChangedPostal { get; } = [];

        public async Task LoadAsync(LocationDataset dataset, CancellationToken ct)
        {
            _countries = await db.Countries.ToDictionaryAsync(c => c.Code, ct).ConfigureAwait(false);
            _areas = await db.Areas.ToDictionaryAsync(a => (a.CountryCode, a.Key), ct).ConfigureAwait(false);
            _lines = await db.TransitLines.ToDictionaryAsync(l => (l.CountryCode, l.Code), ct).ConfigureAwait(false);
            _stations = await db.TransitStations.Include(s => s.Lines).ThenInclude(l => l.Line)
                .ToDictionaryAsync(s => (s.CountryCode, s.Key), ct).ConfigureAwait(false);

            // Postal data can be large: load only the codes this dataset touches.
            var codes = dataset.PostalAddresses.Select(p => PostalKey(p.PostalCode)).Distinct().ToArray();
            _postal = await db.PostalAddresses.Where(p => codes.Contains(p.PostalCode))
                .ToDictionaryAsync(p => (p.CountryCode, p.PostalCode), ct).ConfigureAwait(false);
        }

        public ImportResult Apply(LocationDataset dataset, string checksum)
        {
            var countries = ApplyAll(dataset.Countries, "countries", ApplyCountry);
            var areas = ApplyAll(OrderAreas(dataset.Areas), "areas", ApplyArea);
            CheckAreaHierarchy();
            var lines = ApplyAll(dataset.TransitLines, "transitLines", ApplyLine);
            var stations = ApplyAll(dataset.TransitStations, "transitStations", ApplyStation);
            var postal = ApplyAll(dataset.PostalAddresses, "postalAddresses", ApplyPostal);

            CheckDuplicateKeys(dataset);
            CheckLineCodesAreUnique();

            if (_errors.Count > 0)
            {
                throw new DatasetValidationException(_errors);
            }

            return new ImportResult(ImportStatus.Applied, dataset.Dataset, dataset.Version, checksum, countries, areas, lines, stations, postal);
        }

        private ImportCounts ApplyAll<T>(IEnumerable<(T Record, int Index)> records, string path, Func<T, Change> apply)
        {
            int added = 0, updated = 0, unchanged = 0;
            foreach (var (record, index) in records)
            {
                try
                {
                    switch (apply(record))
                    {
                        case Change.Added: added++; break;
                        case Change.Updated: updated++; break;
                        default: unchanged++; break;
                    }
                }
                catch (LocationDomainException ex)
                {
                    _errors.Add($"{path}[{index}]: {ex.Code}: {ex.Message}");
                }
                catch (DatasetRecordException ex)
                {
                    _errors.Add($"{path}[{index}]: {ex.Message}");
                }
            }

            return new ImportCounts(added, updated, unchanged);
        }

        private ImportCounts ApplyAll<T>(IReadOnlyList<T> records, string path, Func<T, Change> apply) =>
            ApplyAll(records.Select((r, i) => (r, i)), path, apply);

        private Change ApplyCountry(CountryRecord r)
        {
            var code = LocationCodes.CountryCode(r.Code);
            var name = Name(r.Name);
            if (_countries.TryGetValue(code, out var existing))
            {
                return existing.Update(name, r.CurrencyCode, r.TimeZoneId, r.DefaultLanguages ?? [], r.PostalCodePattern, r.AddressFormat, r.IsActive)
                    ? Change.Updated : Change.Unchanged;
            }

            var country = Country.Create(code, name, r.CurrencyCode, r.TimeZoneId, r.DefaultLanguages ?? [], r.PostalCodePattern, r.AddressFormat, r.IsActive);
            _countries[code] = country;
            db.Countries.Add(country);
            return Change.Added;
        }

        private Change ApplyArea(AreaRecord r)
        {
            var country = RequireCountry(r.CountryCode);
            var key = LocationCodes.ExternalKey(r.Key);
            if (!EnumText.TryParse<AreaType>(r.Type, out var type))
            {
                throw new DatasetRecordException($"unknown area type '{r.Type}' (region, planning_area, district).");
            }

            Area? parent = null;
            if (!string.IsNullOrWhiteSpace(r.ParentKey) && !_areas.TryGetValue((country.Code, LocationCodes.ExternalKey(r.ParentKey)), out parent))
            {
                throw new DatasetRecordException($"parent area '{r.ParentKey}' not found.");
            }

            if (_areas.TryGetValue((country.Code, key), out var existing))
            {
                return Track(ChangedAreas, existing, existing.Update(type, Name(r.Name), parent) ? Change.Updated : Change.Unchanged);
            }

            var area = Area.Create(key, country.Code, type, Name(r.Name), parent);
            _areas[(country.Code, key)] = area;
            db.Areas.Add(area);
            return Track(ChangedAreas, area, Change.Added);
        }

        private Change ApplyLine(TransitLineRecord r)
        {
            var country = RequireCountry(r.CountryCode);
            var code = LocationCodes.LineCode(r.Code);
            if (!EnumText.TryParse<TransportType>(r.TransportType, out var transport))
            {
                throw new DatasetRecordException($"unknown transport type '{r.TransportType}' (mrt, lrt).");
            }

            if (_lines.TryGetValue((country.Code, code), out var existing))
            {
                return Track(ChangedLines, existing, existing.Update(transport, r.Colour, Name(r.Name), r.SortOrder) ? Change.Updated : Change.Unchanged);
            }

            var line = TransitLine.Create(country.Code, code, transport, r.Colour, Name(r.Name), r.SortOrder);
            _lines[(country.Code, code)] = line;
            db.TransitLines.Add(line);
            return Track(ChangedLines, line, Change.Added);
        }

        private Change ApplyStation(TransitStationRecord r)
        {
            var country = RequireCountry(r.CountryCode);
            var key = LocationCodes.ExternalKey(r.Key);
            var specs = (r.Lines ?? []).Select(l =>
            {
                var lineCode = LocationCodes.LineCode(l.LineCode);
                return _lines.TryGetValue((country.Code, lineCode), out var line)
                    ? new StationLineSpec(line, l.StationCode, l.Sequence)
                    : throw new DatasetRecordException($"line '{l.LineCode}' not found.");
            }).ToList();
            var point = GeoPoint.Create(r.Latitude, r.Longitude);

            if (_stations.TryGetValue((country.Code, key), out var existing))
            {
                return Track(ChangedStations, existing, existing.Update(Name(r.Name), point, r.OpenedOn, r.ClosedOn, specs) ? Change.Updated : Change.Unchanged);
            }

            var station = TransitStation.Create(key, country.Code, Name(r.Name), point, r.OpenedOn, r.ClosedOn, specs);
            _stations[(country.Code, key)] = station;
            db.TransitStations.Add(station);
            return Track(ChangedStations, station, Change.Added);
        }

        private Change ApplyPostal(PostalAddressRecord r)
        {
            var country = RequireCountry(r.CountryCode);
            var code = country.NormalizePostalCode(r.PostalCode)
                ?? throw new LocationDomainException("location.postal_code_invalid", $"'{r.PostalCode}' does not match the country's postal-code format.");
            var point = GeoPoint.Create(r.Latitude, r.Longitude);
            Area? area = null;
            if (!string.IsNullOrWhiteSpace(r.AreaKey) && !_areas.TryGetValue((country.Code, LocationCodes.ExternalKey(r.AreaKey)), out area))
            {
                throw new DatasetRecordException($"area '{r.AreaKey}' not found.");
            }

            if (_postal.TryGetValue((country.Code, code), out var existing))
            {
                return Track(ChangedPostal, existing, existing.Update(r.Block, r.Street, r.Building, point, area) ? Change.Updated : Change.Unchanged);
            }

            var address = PostalAddress.Create(country, code, r.Block, r.Street, r.Building, point, area);
            _postal[(country.Code, code)] = address;
            db.PostalAddresses.Add(address);
            return Track(ChangedPostal, address, Change.Added);
        }

        private Change Track<T>(List<T> changed, T record, Change change)
        {
            if (record is IPortalEditable editable)
            {
                CheckEdited(editable, KeyOf(record), change);
            }

            if (change != Change.Unchanged)
            {
                changed.Add(record);
            }

            return change;
        }

        /// <summary>A record changed in the portal is only overwritten on request; when the file now says the same, it counts as imported again.</summary>
        private void CheckEdited(IPortalEditable record, string key, Change change)
        {
            if (record.EditedAt is not { } at)
            {
                return;
            }

            if (change == Change.Updated && !overwriteEdits)
            {
                _errors.Add($"'{key}' was changed in the admin portal on {at:yyyy-MM-dd} and this file would undo that. Update the file, or import with --overwrite-edits.");
                return;
            }

            record.ClearEdited();
        }

        private static string KeyOf(object record) => record switch
        {
            Area a => a.Key,
            TransitLine l => l.Code,
            TransitStation s => s.Key,
            _ => throw new ArgumentOutOfRangeException(nameof(record)),
        };

        private Country RequireCountry(string? code)
        {
            var normalized = LocationCodes.CountryCode(code);
            return _countries.TryGetValue(normalized, out var country)
                ? country
                : throw new DatasetRecordException($"country '{normalized}' not found (add it to countries).");
        }

        /// <summary>Within one transit line, station codes and sequence numbers must be unique (across all stations).</summary>
        private void CheckLineCodesAreUnique()
        {
            var memberships = _stations.Values
                .SelectMany(s => s.Lines.Select(l => (Station: s.Key, Line: l.Line, l.StationCode, l.Sequence)))
                .ToList();

            foreach (var group in memberships.GroupBy(m => (m.Line, m.StationCode)).Where(g => g.Count() > 1))
            {
                _errors.Add($"transitStations: station code {group.Key.StationCode} on line {group.Key.Line.Code} is used by {string.Join(", ", group.Select(g => g.Station))}.");
            }

            foreach (var group in memberships.GroupBy(m => (m.Line, m.Sequence)).Where(g => g.Count() > 1))
            {
                _errors.Add($"transitStations: sequence {group.Key.Sequence} on line {group.Key.Line.Code} is used by {string.Join(", ", group.Select(g => g.Station))}.");
            }
        }

        /// <summary>
        /// Checks the final hierarchy, including areas not in this file: changing an area's type can make it as narrow
        /// as an existing child, which a per-record check cannot see.
        /// </summary>
        private void CheckAreaHierarchy()
        {
            foreach (var area in _areas.Values.Where(a => a.Parent is null ? a.Type != AreaType.Region : a.Parent.Type >= a.Type))
            {
                _errors.Add($"areas: '{area.Key}' ({EnumText.ToText(area.Type)}) is not narrower than its parent '{area.Parent?.Key}'.");
            }
        }

        /// <summary>The form <see cref="Country.NormalizePostalCode"/> stores: no whitespace, upper case.</summary>
        private static string PostalKey(string? code) =>
            string.Concat((code ?? string.Empty).Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();

        private void CheckDuplicateKeys(LocationDataset dataset)
        {
            Duplicates("countries", dataset.Countries.Select(c => c.Code?.Trim().ToUpperInvariant()));
            Duplicates("areas", dataset.Areas.Select(a => $"{a.CountryCode?.Trim().ToUpperInvariant()}/{a.Key?.Trim().ToUpperInvariant()}"));
            Duplicates("transitLines", dataset.TransitLines.Select(l => $"{l.CountryCode?.Trim().ToUpperInvariant()}/{l.Code?.Trim().ToUpperInvariant()}"));
            Duplicates("transitStations", dataset.TransitStations.Select(s => $"{s.CountryCode?.Trim().ToUpperInvariant()}/{s.Key?.Trim().ToUpperInvariant()}"));
            Duplicates("postalAddresses", dataset.PostalAddresses.Select(p => $"{p.CountryCode?.Trim().ToUpperInvariant()}/{PostalKey(p.PostalCode)}"));
        }

        private void Duplicates(string path, IEnumerable<string?> keys)
        {
            foreach (var key in keys.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key))
            {
                _errors.Add($"{path}: '{key}' appears more than once.");
            }
        }

        private static IEnumerable<(AreaRecord Record, int Index)> OrderAreas(IReadOnlyList<AreaRecord> areas) =>
            areas.Select((a, i) => (a, i))
                .OrderBy(x => EnumText.TryParse<AreaType>(x.a.Type, out var t) ? (int)t : int.MaxValue)
                .ThenBy(x => x.i);

        private static LocalizedName Name(NameRecord? name) => LocalizedName.Create(name?.En, name?.My);
    }

    private enum Change
    {
        Added,
        Updated,
        Unchanged,
    }

    private sealed class DatasetRecordException(string message) : Exception(message);
}
