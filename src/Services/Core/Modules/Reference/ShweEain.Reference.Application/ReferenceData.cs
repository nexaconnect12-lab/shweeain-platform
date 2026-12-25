using System.ComponentModel.DataAnnotations;
using ShweEain.Reference.Domain;

namespace ShweEain.Reference.Application;

/// <summary>Settings of the Reference module (configuration section <c>Reference</c>).</summary>
public sealed class ReferenceOptions
{
    public const string SectionName = "Reference";

    /// <summary>How long the in-process copy of amenities and rules is reused before reloading (0 = always reload).</summary>
    [Range(0, 3600)]
    public int CacheSeconds { get; set; } = 300;
}

public sealed record ReferenceNameDto(string En, string? My)
{
    public static ReferenceNameDto From(ReferenceName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return new ReferenceNameDto(name.En, name.My);
    }
}

public sealed record AmenityDto(int Id, string Key, string CategoryKey, ReferenceNameDto Name, string IconKey, bool IsActive, int SortOrder);

public sealed record LifestyleOptionDto(string Key, ReferenceNameDto Name, bool IsActive, int SortOrder);

public sealed record AmenityCategoryDto(string Key, ReferenceNameDto Name, int SortOrder, IReadOnlyList<AmenityDto> Amenities);

/// <summary>Rule kinds in the module API (the domain's <see cref="RuleKind"/>, so callers need no domain reference).</summary>
public enum RegulatoryRuleKind
{
    MaxOccupancy,
    MinLeaseMonths,
}

/// <summary>The rule that governs a property (only approved rules in force are returned).</summary>
public sealed record RegulatoryRuleDto(string Key, RegulatoryRuleKind Kind, int Value, string SourceUrl, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

/// <summary>What to look a rule up for. Property and flat types use the Listing context's snake_case values.</summary>
public sealed record RuleQuery(string CountryCode, RegulatoryRuleKind Kind, string PropertyType, string? FlatType, decimal? FloorAreaSqm, DateOnly OnDate);

/// <summary>
/// Public API of the Reference module for other modules (BOUNDED_CONTEXTS.md §4 rule 5): they read amenities and
/// rules through it, never from the tables. Answers come from an in-process copy refreshed every
/// <see cref="ReferenceOptions.CacheSeconds"/>.
/// </summary>
public interface IReferenceData
{
    /// <summary>Every amenity, active or not, by ID (existing listings may keep inactive ones).</summary>
    Task<IReadOnlyDictionary<int, AmenityDto>> GetAmenitiesAsync(CancellationToken cancellationToken);

    /// <summary>Amenities grouped by category, in display order; hidden ones are included, for ads that still name them.</summary>
    Task<IReadOnlyList<AmenityCategoryDto>> GetAmenityCatalogAsync(CancellationToken cancellationToken);

    Task<RegulatoryRuleDto?> FindRuleAsync(RuleQuery query, CancellationToken cancellationToken);

    /// <summary>Every lifestyle item, active or not, in display order (existing ads may keep retired ones).</summary>
    Task<IReadOnlyList<LifestyleOptionDto>> GetLifestyleOptionsAsync(CancellationToken cancellationToken);
}

/// <summary>Reads everything the module API serves. Implemented by the infrastructure.</summary>
public interface IReferenceStore
{
    Task<ReferenceSnapshot> LoadAsync(CancellationToken cancellationToken);
}

/// <summary>All reference data at one moment (small: tens of amenities and rules).</summary>
public sealed record ReferenceSnapshot(IReadOnlyList<AmenityCategory> Categories, IReadOnlyList<Amenity> Amenities, IReadOnlyList<RegulatoryRule> Rules, IReadOnlyList<LifestyleOption>? LifestyleOptions = null);

/// <summary>Holds the last snapshot for the process. Registered as a singleton.</summary>
public sealed class ReferenceCache : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private (ReferenceSnapshot Snapshot, DateTimeOffset LoadedAt)? _current;

    public async Task<ReferenceSnapshot> GetAsync(IReferenceStore store, TimeSpan maxAge, TimeProvider clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(clock);
        if (Fresh(maxAge, clock) is { } snapshot)
        {
            return snapshot;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Fresh(maxAge, clock) is { } loaded)
            {
                return loaded;
            }

            var fresh = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
            _current = (fresh, clock.GetUtcNow());
            return fresh;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>Drops the cached copy (after an import in the same process).</summary>
    public void Invalidate() => _current = null;

    private ReferenceSnapshot? Fresh(TimeSpan maxAge, TimeProvider clock) =>
        _current is { } c && maxAge > TimeSpan.Zero && clock.GetUtcNow() - c.LoadedAt < maxAge ? c.Snapshot : null;
}

/// <summary>Implementation of <see cref="IReferenceData"/> over the cache.</summary>
public sealed class ReferenceDataService(IReferenceStore store, ReferenceCache cache, ReferenceOptions options, TimeProvider clock) : IReferenceData
{
    public async Task<IReadOnlyDictionary<int, AmenityDto>> GetAmenitiesAsync(CancellationToken cancellationToken)
    {
        var snapshot = await SnapshotAsync(cancellationToken).ConfigureAwait(false);
        return snapshot.Amenities.ToDictionary(a => a.Id, ToDto);
    }

    public async Task<IReadOnlyList<AmenityCategoryDto>> GetAmenityCatalogAsync(CancellationToken cancellationToken)
    {
        var snapshot = await SnapshotAsync(cancellationToken).ConfigureAwait(false);
        return snapshot.Categories
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Key, StringComparer.Ordinal)
            .Select(c => new AmenityCategoryDto(
                c.Key,
                ReferenceNameDto.From(c.Name),
                c.SortOrder,
                snapshot.Amenities.Where(a => a.CategoryId == c.Id)
                    .OrderBy(a => a.SortOrder).ThenBy(a => a.Key, StringComparer.Ordinal)
                    .Select(ToDto).ToList()))
            .Where(c => c.Amenities.Count > 0)
            .ToList();
    }

    public async Task<RegulatoryRuleDto?> FindRuleAsync(RuleQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var snapshot = await SnapshotAsync(cancellationToken).ConfigureAwait(false);
        var rule = RuleMatcher.FindApplicable(snapshot.Rules, query.CountryCode, ToDomain(query.Kind), query.PropertyType, query.FlatType, query.FloorAreaSqm, query.OnDate);
        return rule is null ? null : new RegulatoryRuleDto(rule.Key, FromDomain(rule.Kind), rule.Value, rule.SourceUrl, rule.EffectiveFrom, rule.EffectiveTo);
    }

    public async Task<IReadOnlyList<LifestyleOptionDto>> GetLifestyleOptionsAsync(CancellationToken cancellationToken)
    {
        var snapshot = await SnapshotAsync(cancellationToken).ConfigureAwait(false);
        return [.. (snapshot.LifestyleOptions ?? [])
            .OrderBy(o => o.SortOrder).ThenBy(o => o.Key, StringComparer.Ordinal)
            .Select(o => new LifestyleOptionDto(o.Key, ReferenceNameDto.From(o.Name), o.IsActive, o.SortOrder))];
    }

    private Task<ReferenceSnapshot> SnapshotAsync(CancellationToken cancellationToken) =>
        cache.GetAsync(store, TimeSpan.FromSeconds(options.CacheSeconds), clock, cancellationToken);

    private static AmenityDto ToDto(Amenity a) =>
        new(a.Id, a.Key, a.Category.Key, ReferenceNameDto.From(a.Name), a.IconKey, a.IsActive, a.SortOrder);

    private static RuleKind ToDomain(RegulatoryRuleKind kind) => kind switch
    {
        RegulatoryRuleKind.MaxOccupancy => RuleKind.MaxOccupancy,
        RegulatoryRuleKind.MinLeaseMonths => RuleKind.MinLeaseMonths,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static RegulatoryRuleKind FromDomain(RuleKind kind) => kind switch
    {
        RuleKind.MaxOccupancy => RegulatoryRuleKind.MaxOccupancy,
        RuleKind.MinLeaseMonths => RegulatoryRuleKind.MinLeaseMonths,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
