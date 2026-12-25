using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ShweEain.Reference.Domain;

/// <summary>A broken Reference Data rule. <see cref="Code"/> is stable (for example <c>reference.rule_value_invalid</c>).</summary>
public sealed class ReferenceDomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// A label in English and Myanmar. English is required; Myanmar may be missing until translated and reviewed (D-20).
/// Trimmed and normalised to Unicode NFC (ADR-0009).
/// </summary>
public sealed record ReferenceName
{
    public const int MaxLength = 120;

    private ReferenceName(string en, string? my)
    {
        En = en;
        My = my;
    }

    public string En { get; }

    public string? My { get; }

    public static ReferenceName Create(string? en, string? my)
    {
        var english = Normalize(en) ?? throw new ReferenceDomainException("reference.name_required", "An English name is required.");
        var myanmar = Normalize(my);
        if (english.Length > MaxLength || myanmar?.Length > MaxLength)
        {
            throw new ReferenceDomainException("reference.name_too_long", $"Names are limited to {MaxLength} characters.");
        }

        // The search service refuses such names, and they could disguise text (bidirectional overrides). Myanmar script
        // needs the zero-width joiners.
        if (!IsPlainText(english) || (myanmar is not null && !IsPlainText(myanmar)))
        {
            throw new ReferenceDomainException("reference.name_characters_invalid", "The name contains characters that are not allowed.");
        }

        if (myanmar is not null && !myanmar.Any(c => c is >= 'က' and <= '႟'))
        {
            throw new ReferenceDomainException("reference.name_my_invalid", "The Myanmar name contains no Myanmar characters.");
        }

        return new ReferenceName(english, myanmar);
    }

    private static bool IsPlainText(string text) =>
        text.All(c => !char.IsControl(c) && (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format || c is '\u200C' or '\u200D'));

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Normalize(NormalizationForm.FormC);
}

/// <summary>Validation of codes and keys used by Reference Data.</summary>
public static partial class ReferenceCodes
{
    /// <summary>ISO 3166-1 alpha-2, upper case.</summary>
    public static string CountryCode(string? value) =>
        Match(value?.Trim().ToUpperInvariant(), CountryPattern(), "reference.country_code_invalid", "A two-letter country code is required.");

    /// <summary>A lower-case snake_case key, as used in APIs and search filters (<c>washing_machine</c>).</summary>
    public static string Key(string? value) =>
        Match(value?.Trim(), KeyPattern(), "reference.key_invalid", "Keys are 2–40 characters: lower-case letters, digits and underscores, starting with a letter.");

    /// <summary>A rule key (<c>SG-HDB-MIN-LEASE-2026</c>).</summary>
    public static string RuleKey(string? value) =>
        Match(value?.Trim().ToUpperInvariant(), RuleKeyPattern(), "reference.rule_key_invalid", "Rule keys are 2–60 characters: letters, digits and hyphens.");

    private static string Match(string? value, Regex pattern, string code, string message) =>
        value is not null && pattern.IsMatch(value) ? value : throw new ReferenceDomainException(code, message);

    [GeneratedRegex(@"\A[A-Z]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CountryPattern();

    [GeneratedRegex(@"\A[a-z][a-z0-9_]{1,39}\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"\A[A-Z0-9][A-Z0-9-]{0,58}[A-Z0-9]\z", RegexOptions.CultureInvariant)]
    private static partial Regex RuleKeyPattern();
}

/// <summary>A group of amenities shown together (<c>room</c>, <c>home</c>, <c>building</c>).</summary>
public sealed class AmenityCategory
{
    private AmenityCategory()
    {
        Key = string.Empty;
        Name = null!;
    }

    public int Id { get; private set; }

    public string Key { get; private set; }

    public ReferenceName Name { get; private set; }

    public int SortOrder { get; private set; }

    public static AmenityCategory Create(string key, ReferenceName name, int sortOrder)
    {
        var category = new AmenityCategory { Key = ReferenceCodes.Key(key) };
        category.Update(name, sortOrder);
        return category;
    }

    public bool Update(ReferenceName name, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (sortOrder < 0)
        {
            throw new ReferenceDomainException("reference.sort_order_invalid", "The sort order cannot be negative.");
        }

        var changed = !Equals(Name, name) || SortOrder != sortOrder;
        Name = name;
        SortOrder = sortOrder;
        return changed;
    }
}

/// <summary>
/// A feature a listing can offer (DOMAIN_MODEL.md §3). Listings store amenity IDs; inactive amenities stay valid for
/// existing listings but cannot be chosen for new ones.
/// </summary>
public sealed class Amenity
{
    private Amenity()
    {
        Key = string.Empty;
        Name = null!;
        IconKey = string.Empty;
        Category = null!;
    }

    public int Id { get; private set; }

    public string Key { get; private set; }

    public int CategoryId { get; private set; }

    public AmenityCategory Category { get; private set; }

    public ReferenceName Name { get; private set; }

    /// <summary>Icon identifier in the app's icon set (same key rules as amenity keys).</summary>
    public string IconKey { get; private set; }

    public bool IsActive { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>When staff last changed this record in the admin portal; <c>null</c> while it is as imported (ADR-0022).</summary>
    public DateTimeOffset? EditedAt { get; private set; }

    public void MarkEdited(DateTimeOffset at) => EditedAt = at;

    public void ClearEdited() => EditedAt = null;

    public static Amenity Create(string key, AmenityCategory category, ReferenceName name, string iconKey, bool isActive, int sortOrder)
    {
        var amenity = new Amenity { Key = ReferenceCodes.Key(key) };
        amenity.Update(category, name, iconKey, isActive, sortOrder);
        return amenity;
    }

    public bool Update(AmenityCategory category, ReferenceName name, string iconKey, bool isActive, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(name);
        var icon = ReferenceCodes.Key(iconKey);
        if (sortOrder < 0)
        {
            throw new ReferenceDomainException("reference.sort_order_invalid", "The sort order cannot be negative.");
        }

        var changed = !ReferenceEquals(Category, category) || !Equals(Name, name) || IconKey != icon || IsActive != isActive || SortOrder != sortOrder;
        Category = category;
        Name = name;
        IconKey = icon;
        IsActive = isActive;
        SortOrder = sortOrder;
        return changed;
    }
}

/// <summary>
/// A lifestyle item roommates and room seekers may describe themselves with or look for (Phase 15, FR-RMT-01): for
/// example <c>non_smoking</c> or <c>works_night_shifts</c>. Only lawful, non-protected lifestyle items belong here
/// (C-12, T-15): never sex, race, religion, nationality, age or other protected or proxy attributes. Kept as reference
/// data so the list can change after legal review; retired items stay valid on existing ads with <c>isActive</c> false.
/// </summary>
public sealed class LifestyleOption
{
    private LifestyleOption()
    {
        Key = string.Empty;
        Name = null!;
    }

    public int Id { get; private set; }

    public string Key { get; private set; }

    public ReferenceName Name { get; private set; }

    public bool IsActive { get; private set; }

    public int SortOrder { get; private set; }

    public static LifestyleOption Create(string key, ReferenceName name, bool isActive, int sortOrder)
    {
        var option = new LifestyleOption { Key = ReferenceCodes.Key(key) };
        option.Update(name, isActive, sortOrder);
        return option;
    }

    public bool Update(ReferenceName name, bool isActive, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (sortOrder < 0)
        {
            throw new ReferenceDomainException("reference.sort_order_invalid", "The sort order cannot be negative.");
        }

        var changed = !Equals(Name, name) || IsActive != isActive || SortOrder != sortOrder;
        Name = name;
        IsActive = isActive;
        SortOrder = sortOrder;
        return changed;
    }
}
