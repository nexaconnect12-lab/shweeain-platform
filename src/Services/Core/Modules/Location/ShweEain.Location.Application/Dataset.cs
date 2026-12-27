using System.Text.Json;

namespace ShweEain.Location.Application;

// Versioned master-data dataset (MRT_SEARCH_DESIGN.md §1: "versioned, idempotent import"). Files live in
// data/seed/location. Each record has a stable natural key, so importing the same file twice changes nothing and a
// new version updates records in place. Records missing from a later version are not deleted: stations are retired
// with closedOn, which keeps history and avoids breaking references.
// Every non-optional field must be present in the file (an omitted coordinate or date is an error, never 0 or
// 0001-01-01); optional fields come last with a null default.

public sealed record LocationDataset
{
    public required string Dataset { get; init; }

    public required int Version { get; init; }

    /// <summary>True for generated data. Real (licensed) data must say false and name its source (D-08).</summary>
    public required bool Synthetic { get; init; }

    public string? Source { get; init; }

    public IReadOnlyList<CountryRecord> Countries { get; init; } = [];

    public IReadOnlyList<AreaRecord> Areas { get; init; } = [];

    public IReadOnlyList<TransitLineRecord> TransitLines { get; init; } = [];

    public IReadOnlyList<TransitStationRecord> TransitStations { get; init; } = [];

    public IReadOnlyList<PostalAddressRecord> PostalAddresses { get; init; } = [];
}

public sealed record NameRecord(string En, string? My = null);

public sealed record CountryRecord(
    string Code,
    NameRecord Name,
    string CurrencyCode,
    string TimeZoneId,
    IReadOnlyList<string> DefaultLanguages,
    string PostalCodePattern,
    bool IsActive,
    string? AddressFormat = null);

/// <summary>
/// <c>Type</c> is <c>region</c>, <c>planning_area</c> or <c>district</c>. <c>Boundary</c> is a GeoJSON Polygon or
/// MultiPolygon (longitude, latitude); it tells which town a looked-up address is in.
/// </summary>
public sealed record AreaRecord(string Key, string CountryCode, string Type, NameRecord Name, string? ParentKey = null, JsonElement? Boundary = null);

/// <summary><c>TransportType</c> is <c>mrt</c> or <c>lrt</c>.</summary>
public sealed record TransitLineRecord(string CountryCode, string Code, string TransportType, string Colour, NameRecord Name, int SortOrder);

public sealed record StationLineRecord(string LineCode, string StationCode, int Sequence);

public sealed record TransitStationRecord(
    string Key,
    string CountryCode,
    NameRecord Name,
    double Latitude,
    double Longitude,
    DateOnly OpenedOn,
    IReadOnlyList<StationLineRecord> Lines,
    DateOnly? ClosedOn = null);

public sealed record PostalAddressRecord(
    string CountryCode,
    string PostalCode,
    string Street,
    double Latitude,
    double Longitude,
    string? Block = null,
    string? Building = null,
    string? AreaKey = null);

public enum ImportStatus
{
    /// <summary>The dataset version was applied (records added or updated as needed).</summary>
    Applied,

    /// <summary>This exact dataset version (same checksum) was applied before; nothing was changed.</summary>
    AlreadyApplied,
}

public sealed record ImportCounts(int Added, int Updated, int Unchanged)
{
    public static readonly ImportCounts None = new(0, 0, 0);
}

public sealed record ImportResult(
    ImportStatus Status,
    string Dataset,
    int Version,
    string Checksum,
    ImportCounts Countries,
    ImportCounts Areas,
    ImportCounts TransitLines,
    ImportCounts TransitStations,
    ImportCounts PostalAddresses);

/// <summary>The dataset is invalid. Nothing was written. Each error names the record (for example <c>transitStations[3]</c>).</summary>
public sealed class DatasetValidationException : Exception
{
    public DatasetValidationException(IReadOnlyList<string> errors)
        : base("The location dataset is invalid: " + string.Join("; ", errors)) => Errors = errors;

    public IReadOnlyList<string> Errors { get; }
}

/// <summary>Imports a dataset in one transaction. <paramref name="checksum"/> identifies the exact file content.</summary>
public interface ILocationDatasetImporter
{
    Task<ImportResult> ImportAsync(LocationDataset dataset, string checksum, CancellationToken cancellationToken) =>
        ImportAsync(dataset, checksum, overwriteEdits: false, cancellationToken);

    /// <summary>
    /// Without <paramref name="overwriteEdits"/>, a dataset that would undo a change made in the admin portal is rejected
    /// and every such record is named (ADR-0022).
    /// </summary>
    Task<ImportResult> ImportAsync(LocationDataset dataset, string checksum, bool overwriteEdits, CancellationToken cancellationToken);
}

/// <summary>Writes every current master-data record to the outbox, for a search read model that missed earlier imports.</summary>
public interface ILocationEventPublisher
{
    /// <summary>Returns the number of events written (0 when no dataset was ever imported).</summary>
    Task<int> RepublishAllAsync(CancellationToken cancellationToken);
}
