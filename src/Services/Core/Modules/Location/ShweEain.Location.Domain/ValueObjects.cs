using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ShweEain.Location.Domain;

/// <summary>
/// A name in English and Myanmar. English is required; the Myanmar name may be missing until it is translated and
/// reviewed (D-20). Both are trimmed and normalised to Unicode NFC (DATABASE_DESIGN.md §1, ADR-0009).
/// </summary>
public sealed record LocalizedName
{
    public const int MaxLength = 120;

    private LocalizedName(string en, string? my)
    {
        En = en;
        My = my;
    }

    public string En { get; }

    public string? My { get; }

    public static LocalizedName Create(string? en, string? my)
    {
        var english = Normalize(en);
        if (english is null)
        {
            throw new LocationDomainException("location.name_required", "An English name is required.");
        }

        var myanmar = Normalize(my);
        if (english.Length > MaxLength || myanmar?.Length > MaxLength)
        {
            throw new LocationDomainException("location.name_too_long", $"Names are limited to {MaxLength} characters.");
        }

        // The search service refuses such names, and they could disguise text (bidirectional overrides). Myanmar script
        // needs the zero-width joiners.
        if (!IsPlainText(english) || (myanmar is not null && !IsPlainText(myanmar)))
        {
            throw new LocationDomainException("location.name_characters_invalid", "The name contains characters that are not allowed.");
        }

        // Unicode only (ADR-0009): a Myanmar name must contain characters from the Myanmar block.
        // Zawgyi detection and conversion is decided separately (D-12).
        if (myanmar is not null && !myanmar.Any(IsMyanmarLetter))
        {
            throw new LocationDomainException("location.name_my_invalid", "The Myanmar name contains no Myanmar characters.");
        }

        return new LocalizedName(english, myanmar);
    }

    /// <summary>The name for a language code (<c>my</c> or <c>en</c>), falling back to English.</summary>
    public string For(string language) =>
        string.Equals(language, "my", StringComparison.OrdinalIgnoreCase) && My is not null ? My : En;

    private static bool IsMyanmarLetter(char c) => c is >= 'က' and <= '႟';

    private static bool IsPlainText(string text) =>
        text.All(c => !char.IsControl(c) && (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format || c is '\u200C' or '\u200D'));

    private static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim().Normalize(NormalizationForm.FormC);
    }
}

/// <summary>A WGS 84 point. Stored as PostGIS <c>geography(Point, 4326)</c>.</summary>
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
        if (double.IsNaN(latitude) || latitude is < -90 or > 90 || double.IsNaN(longitude) || longitude is < -180 or > 180)
        {
            throw new LocationDomainException("location.point_invalid", "Latitude must be within ±90 and longitude within ±180.");
        }

        return new GeoPoint(latitude, longitude);
    }
}

/// <summary>Validation and normalisation of the codes used across the context.</summary>
public static partial class LocationCodes
{
    /// <summary>ISO 3166-1 alpha-2, upper case (for example <c>SG</c>).</summary>
    public static string CountryCode(string? value) =>
        Match(value, CountryCodePattern(), "location.country_code_invalid", "Country codes are ISO 3166-1 alpha-2 (two letters).");

    /// <summary>ISO 4217, upper case (for example <c>SGD</c>).</summary>
    public static string CurrencyCode(string? value) =>
        Match(value, CurrencyCodePattern(), "location.currency_code_invalid", "Currency codes are ISO 4217 (three letters).");

    /// <summary>Transit line code such as <c>NSL</c>, <c>EWL</c> or <c>BPL</c>.</summary>
    public static string LineCode(string? value) =>
        Match(value, LineCodePattern(), "location.line_code_invalid", "Line codes are 2 to 4 letters.");

    /// <summary>Station code on a line such as <c>NS24</c>, <c>CE1</c>, <c>STC</c> or <c>BP6</c>.</summary>
    public static string StationCode(string? value) =>
        Match(value, StationCodePattern(), "location.station_code_invalid", "Station codes are 1 to 3 letters followed by up to 2 digits.");

    /// <summary>Stable key of a record in an imported dataset, such as <c>SYN-STN-001</c> or <c>SG-CENTRAL</c>.</summary>
    public static string ExternalKey(string? value) =>
        Match(value, ExternalKeyPattern(), "location.key_invalid", "Keys use upper-case letters, digits and hyphens (2 to 40 characters).");

    private static string Match(string? value, Regex pattern, string code, string message)
    {
        var normalized = value?.Trim().ToUpperInvariant();
        if (normalized is null || !pattern.IsMatch(normalized))
        {
            throw new LocationDomainException(code, message);
        }

        return normalized;
    }

    [GeneratedRegex(@"\A[A-Z]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CountryCodePattern();

    [GeneratedRegex(@"\A[A-Z]{3}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyCodePattern();

    [GeneratedRegex(@"\A[A-Z]{2,4}\z", RegexOptions.CultureInvariant)]
    private static partial Regex LineCodePattern();

    [GeneratedRegex(@"\A(?=.{2,5}\z)[A-Z]{1,3}[0-9]{0,2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex StationCodePattern();

    [GeneratedRegex(@"\A[A-Z0-9][A-Z0-9-]{0,38}[A-Z0-9]\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExternalKeyPattern();

    internal static string LanguageCode(string? value)
    {
        var normalized = value?.Trim().ToLowerInvariant();
        if (normalized is null || normalized.Length != 2 || !normalized.All(char.IsAsciiLetterLower))
        {
            throw new LocationDomainException("location.language_invalid", "Language codes are ISO 639-1 (two letters).");
        }

        return normalized;
    }
}
