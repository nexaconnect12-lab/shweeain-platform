using System.Text;
using System.Text.RegularExpressions;

namespace ShweEain.Listing.Domain;

/// <summary>A broken Listing rule. <see cref="Code"/> is stable (for example <c>listing.price_basis_invalid</c>).</summary>
public sealed class ListingDomainException : Exception
{
    public ListingDomainException(string code, string message)
        : this(code, message, [])
    {
    }

    public ListingDomainException(string code, string message, IReadOnlyList<Violation> violations, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        Violations = violations;
    }

    public string Code { get; }

    /// <summary>Every reason, when several rules block one command (for example publishing).</summary>
    public IReadOnlyList<Violation> Violations { get; }
}

/// <summary>
/// A value that may be unknown (DOMAIN_MODEL.md conventions). <c>default</c> is <see cref="IsKnown"/> = false, so an
/// unset value is never mistaken for zero.
/// </summary>
public readonly record struct Known<T>
    where T : struct
{
    private readonly T _value;

    internal Known(T value)
    {
        _value = value;
        IsKnown = true;
    }

    public bool IsKnown { get; }

    public T Value => IsKnown ? _value : throw new InvalidOperationException("The value is unknown.");

    /// <summary>For storage and transport only (<c>null</c> = unknown).</summary>
    public T? AsNullable() => IsKnown ? _value : null;

    public override string ToString() => IsKnown ? _value.ToString() ?? string.Empty : "unknown";
}

public static class Known
{
    public static Known<T> Of<T>(T value)
        where T : struct => new(value);

    public static Known<T> Unknown<T>()
        where T : struct => default;

    public static Known<T> From<T>(T? value)
        where T : struct => value is { } v ? new Known<T>(v) : default;
}

public enum YesNoUnknown
{
    Unknown = 0,
    Yes = 1,
    No = 2,
}

/// <summary>Text in Myanmar and/or English (DOMAIN_MODEL.md: at least one language). Trimmed and NFC-normalised.</summary>
public sealed record LocalizedText
{
    private LocalizedText(string? my, string? en)
    {
        My = my;
        En = en;
    }

    public string? My { get; }

    public string? En { get; }

    public static LocalizedText Create(string? my, string? en, int maxLength, string field)
    {
        var myanmar = Normalize(my);
        var english = Normalize(en);
        if (myanmar is null && english is null)
        {
            throw new ListingDomainException($"listing.{field}_required", $"The {field} is required in at least one language.");
        }

        if (myanmar?.Length > maxLength || english?.Length > maxLength)
        {
            throw new ListingDomainException($"listing.{field}_too_long", $"The {field} is limited to {maxLength} characters per language.");
        }

        // Unicode only (ADR-0009). Zawgyi detection and conversion is decided separately (D-12).
        if (myanmar is not null && !myanmar.Any(c => c is >= 'က' and <= '႟'))
        {
            throw new ListingDomainException($"listing.{field}_my_invalid", $"The Myanmar {field} contains no Myanmar characters.");
        }

        if ((myanmar ?? string.Empty).Concat(english ?? string.Empty).Any(IsForbidden))
        {
            throw new ListingDomainException($"listing.{field}_invalid", $"The {field} contains control characters.");
        }

        return new LocalizedText(myanmar, english);
    }

    /// <summary>
    /// Control characters (except line feed and tab), invisible format characters such as bidirectional overrides,
    /// zero-width spaces and the BOM, and line/paragraph separators. ZWNJ and ZWJ stay allowed: Myanmar text uses them
    /// (security review L3).
    /// </summary>
    private static bool IsForbidden(char c) =>
        (char.IsControl(c) && c is not '\n' and not '\t')
        || (char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format && c is not '\u200C' and not '\u200D')
        || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator;

    /// <summary>Rebuilds stored text (validated when it was written); <c>null</c> when both languages are empty.</summary>
    internal static LocalizedText? Restore(string? my, string? en) => my is null && en is null ? null : new LocalizedText(my, en);

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Normalize(NormalizationForm.FormC).ReplaceLineEndings("\n");
}

/// <summary>A WGS 84 point. The public point of a property is its block or building, never the unit (INV-10).</summary>
public readonly record struct GeoPoint
{
    private GeoPoint(double latitude, double longitude)
    {
        Latitude = latitude;
        Longitude = longitude;
    }

    public double Latitude { get; }

    public double Longitude { get; }

    public static GeoPoint Create(double latitude, double longitude)
    {
        if (!double.IsFinite(latitude) || !double.IsFinite(longitude) || latitude is < -90 or > 90 || longitude is < -180 or > 180)
        {
            throw new ListingDomainException("listing.point_invalid", "Latitude must be within ±90 and longitude within ±180.");
        }

        return new GeoPoint(latitude, longitude);
    }
}

/// <summary>An amount of money: not negative, at most two decimals, ISO 4217 currency (DOMAIN_MODEL.md, Money).</summary>
public readonly record struct Money
{
    public const decimal MaxAmount = 9_999_999_999.99m;

    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public string Currency { get; }

    public static Money Create(decimal amount, string? currency)
    {
        if (amount is < 0 or > MaxAmount || decimal.Round(amount, 2) != amount)
        {
            throw new ListingDomainException("listing.amount_invalid", "Amounts are not negative and have at most two decimals.");
        }

        return new Money(amount, ListingCodes.Currency(currency));
    }
}

public static partial class ListingCodes
{
    public static string Country(string? value) =>
        Match(value?.Trim().ToUpperInvariant(), CountryPattern(), "listing.country_code_invalid", "A two-letter country code is required.");

    public static string Currency(string? value) =>
        Match(value?.Trim().ToUpperInvariant(), CurrencyPattern(), "listing.currency_invalid", "A three-letter currency code is required.");

    private static string Match(string? value, Regex pattern, string code, string message) =>
        value is not null && pattern.IsMatch(value) ? value : throw new ListingDomainException(code, message);

    [GeneratedRegex(@"\A[A-Z]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CountryPattern();

    [GeneratedRegex(@"\A[A-Z]{3}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyPattern();
}
