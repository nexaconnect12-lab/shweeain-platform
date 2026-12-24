
namespace ShweEain.Reference.Domain;

public enum RuleKind
{
    /// <summary>Maximum people living in the whole property (INV-06).</summary>
    MaxOccupancy = 0,

    /// <summary>Minimum lease in months (INV-07).</summary>
    MinLeaseMonths = 1,
}

/// <summary>Only <see cref="Approved"/> rules are enforced; rules need legal review before activation (ADR-0008, D-19).</summary>
public enum LegalReviewStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
}

/// <summary>
/// A regulatory rule as versioned data (ADR-0008): for a country, property type and optional flat type or minimum
/// floor area, a value that is in force from <see cref="EffectiveFrom"/> until (not including)
/// <see cref="EffectiveTo"/>. Property and flat types are the Listing context's snake_case values (<c>hdb</c>,
/// <c>four_room</c>).
/// </summary>
public sealed class RegulatoryRule
{
    public const int MaxSourceLength = 500;

    private RegulatoryRule()
    {
        Key = string.Empty;
        CountryCode = string.Empty;
        PropertyType = string.Empty;
        SourceUrl = string.Empty;
    }

    public int Id { get; private set; }

    public string Key { get; private set; }

    public string CountryCode { get; private set; }

    public RuleKind Kind { get; private set; }

    public string PropertyType { get; private set; }

    /// <summary>Applies only to this flat type; <c>null</c> = every flat type.</summary>
    public string? FlatType { get; private set; }

    /// <summary>Applies only from this floor area (m²); <c>null</c> = any size. Never applies when the area is unknown.</summary>
    public decimal? MinFloorAreaSqm { get; private set; }

    public int Value { get; private set; }

    public DateOnly EffectiveFrom { get; private set; }

    /// <summary>First day the rule no longer applies; <c>null</c> = open-ended.</summary>
    public DateOnly? EffectiveTo { get; private set; }

    public string SourceUrl { get; private set; }

    public DateOnly? ReviewedOn { get; private set; }

    public LegalReviewStatus ReviewStatus { get; private set; }

    public static RegulatoryRule Create(string key, string countryCode, RuleDefinition definition)
    {
        var rule = new RegulatoryRule { Key = ReferenceCodes.RuleKey(key), CountryCode = ReferenceCodes.CountryCode(countryCode) };
        rule.Update(definition);
        return rule;
    }

    /// <summary>Applies new values. Returns <c>true</c> if anything changed.</summary>
    public bool Update(RuleDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!Enum.IsDefined(definition.Kind) || !Enum.IsDefined(definition.ReviewStatus))
        {
            throw new ReferenceDomainException("reference.rule_kind_invalid", "Unknown rule kind or review status.");
        }

        var propertyType = ReferenceCodes.Key(definition.PropertyType);
        var flatType = string.IsNullOrWhiteSpace(definition.FlatType) ? null : ReferenceCodes.Key(definition.FlatType);
        if (definition.MinFloorAreaSqm is <= 0 or > 100_000)
        {
            throw new ReferenceDomainException("reference.rule_area_invalid", "A minimum floor area must be positive.");
        }

        if (definition.Value is < 1 or > 1000)
        {
            throw new ReferenceDomainException("reference.rule_value_invalid", "A rule value must be between 1 and 1000.");
        }

        if (definition.EffectiveTo is { } to && to <= definition.EffectiveFrom)
        {
            throw new ReferenceDomainException("reference.rule_dates_invalid", "A rule must end after it starts.");
        }

        var source = definition.SourceUrl?.Trim();
        if (source is null || source.Length > MaxSourceLength || !Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ReferenceDomainException("reference.rule_source_invalid", "A rule needs an https source URL.");
        }

        if (definition.ReviewStatus == LegalReviewStatus.Approved && definition.ReviewedOn is null)
        {
            throw new ReferenceDomainException("reference.rule_review_missing", "An approved rule needs a review date.");
        }

        var changed = Kind != definition.Kind || PropertyType != propertyType || FlatType != flatType
            || MinFloorAreaSqm != definition.MinFloorAreaSqm || Value != definition.Value
            || EffectiveFrom != definition.EffectiveFrom || EffectiveTo != definition.EffectiveTo
            || SourceUrl != source || ReviewedOn != definition.ReviewedOn || ReviewStatus != definition.ReviewStatus;

        Kind = definition.Kind;
        PropertyType = propertyType;
        FlatType = flatType;
        MinFloorAreaSqm = definition.MinFloorAreaSqm;
        Value = definition.Value;
        EffectiveFrom = definition.EffectiveFrom;
        EffectiveTo = definition.EffectiveTo;
        SourceUrl = source;
        ReviewedOn = definition.ReviewedOn;
        ReviewStatus = definition.ReviewStatus;
        return changed;
    }

    public bool IsInForceOn(DateOnly date) => EffectiveFrom <= date && (EffectiveTo is null || date < EffectiveTo);

    /// <summary>Whether the rule's conditions cover a property. A rule with a minimum area never covers an unknown area.</summary>
    public bool Covers(string propertyType, string? flatType, decimal? floorAreaSqm) =>
        PropertyType == propertyType
        && (FlatType is null || FlatType == flatType)
        && (MinFloorAreaSqm is null || floorAreaSqm >= MinFloorAreaSqm);

    /// <summary>Same conditions (scope) as another rule, regardless of dates and value.</summary>
    public bool HasSameScope(RegulatoryRule other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return CountryCode == other.CountryCode && Kind == other.Kind && PropertyType == other.PropertyType
            && FlatType == other.FlatType && MinFloorAreaSqm == other.MinFloorAreaSqm;
    }

    /// <summary>Whether the two rules are both in force on at least one day.</summary>
    public bool OverlapsInTime(RegulatoryRule other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var thisEndsAfterOtherStarts = EffectiveTo is null || EffectiveTo > other.EffectiveFrom;
        var otherEndsAfterThisStarts = other.EffectiveTo is null || other.EffectiveTo > EffectiveFrom;
        return thisEndsAfterOtherStarts && otherEndsAfterThisStarts;
    }
}

/// <summary>The editable values of a rule.</summary>
public sealed record RuleDefinition(
    RuleKind Kind,
    string PropertyType,
    string? FlatType,
    decimal? MinFloorAreaSqm,
    int Value,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string SourceUrl,
    DateOnly? ReviewedOn,
    LegalReviewStatus ReviewStatus);

/// <summary>Finds the rule that governs a property on a date.</summary>
public static class RuleMatcher
{
    /// <summary>
    /// The most specific approved rule in force: a flat-type rule beats a general one, then the largest minimum area
    /// that the property reaches. Returns <c>null</c> when no approved rule applies (the caller then flags the listing
    /// for review instead of blocking, INV-06).
    /// </summary>
    public static RegulatoryRule? FindApplicable(
        IEnumerable<RegulatoryRule> rules, string countryCode, RuleKind kind, string propertyType, string? flatType, decimal? floorAreaSqm, DateOnly onDate)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return rules
            .Where(r => r.ReviewStatus == LegalReviewStatus.Approved && r.CountryCode == countryCode && r.Kind == kind)
            .Where(r => r.IsInForceOn(onDate) && r.Covers(propertyType, flatType, floorAreaSqm))
            .OrderByDescending(r => r.FlatType is not null)
            .ThenByDescending(r => r.MinFloorAreaSqm ?? 0)
            .ThenBy(r => r.Key, StringComparer.Ordinal)
            .FirstOrDefault();
    }
}
