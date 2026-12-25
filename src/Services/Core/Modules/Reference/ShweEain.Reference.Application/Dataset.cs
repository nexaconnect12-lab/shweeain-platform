namespace ShweEain.Reference.Application;

// Versioned reference dataset (data/seed/reference), imported like the location data: same file again = no change,
// changed content needs a higher version, the whole file is rejected on any error, and records missing from a later
// version are kept (amenities are retired with isActive = false, rules with effectiveTo). Every non-optional field
// must be present; optional fields come last with a null default.

public sealed record ReferenceDataset
{
    public required string Dataset { get; init; }

    public required int Version { get; init; }

    /// <summary>True for generated data. Data taken from real sources must name them (rule sources are per rule).</summary>
    public required bool Synthetic { get; init; }

    public string? Source { get; init; }

    public IReadOnlyList<AmenityCategoryRecord> AmenityCategories { get; init; } = [];

    public IReadOnlyList<AmenityRecord> Amenities { get; init; } = [];

    public IReadOnlyList<RegulatoryRuleRecord> RegulatoryRules { get; init; } = [];

    /// <summary>Lifestyle items for roommate and room wanted ads (dataset version 2, Phase 15).</summary>
    public IReadOnlyList<LifestyleOptionRecord> LifestyleOptions { get; init; } = [];
}

public sealed record NameRecord(string En, string? My = null);

public sealed record AmenityCategoryRecord(string Key, NameRecord Name, int SortOrder);

public sealed record AmenityRecord(string Key, string CategoryKey, NameRecord Name, string IconKey, bool IsActive, int SortOrder);

public sealed record LifestyleOptionRecord(string Key, NameRecord Name, bool IsActive, int SortOrder);

/// <summary>
/// <c>Kind</c> is <c>max_occupancy</c> or <c>min_lease_months</c>; <c>ReviewStatus</c> is <c>pending</c>,
/// <c>approved</c> or <c>rejected</c>. Only approved rules are enforced.
/// </summary>
public sealed record RegulatoryRuleRecord(
    string Key,
    string CountryCode,
    string Kind,
    string PropertyType,
    int Value,
    DateOnly EffectiveFrom,
    string SourceUrl,
    string ReviewStatus,
    string? FlatType = null,
    decimal? MinFloorAreaSqm = null,
    DateOnly? EffectiveTo = null,
    DateOnly? ReviewedOn = null);

public enum ReferenceImportStatus
{
    Applied,
    AlreadyApplied,
}

public sealed record ReferenceImportCounts(int Added, int Updated, int Unchanged)
{
    public static readonly ReferenceImportCounts None = new(0, 0, 0);
}

public sealed record ReferenceImportResult(
    ReferenceImportStatus Status,
    string Dataset,
    int Version,
    string Checksum,
    ReferenceImportCounts AmenityCategories,
    ReferenceImportCounts Amenities,
    ReferenceImportCounts RegulatoryRules,
    ReferenceImportCounts? LifestyleOptions = null);

/// <summary>The dataset was rejected; nothing was written. Each error names the record (<c>amenities[3]: …</c>).</summary>
public sealed class ReferenceDatasetValidationException(IReadOnlyList<string> errors)
    : Exception("The reference dataset is invalid: " + string.Join("; ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

public interface IReferenceDatasetImporter
{
    Task<ReferenceImportResult> ImportAsync(ReferenceDataset dataset, string checksum, CancellationToken cancellationToken) =>
        ImportAsync(dataset, checksum, overwriteEdits: false, cancellationToken);

    /// <summary>Without <paramref name="overwriteEdits"/>, a dataset that would undo a change made in the admin portal is rejected (ADR-0022).</summary>
    Task<ReferenceImportResult> ImportAsync(ReferenceDataset dataset, string checksum, bool overwriteEdits, CancellationToken cancellationToken);
}
