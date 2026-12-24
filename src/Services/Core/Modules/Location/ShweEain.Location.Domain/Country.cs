using System.Text.RegularExpressions;

namespace ShweEain.Location.Domain;

/// <summary>
/// Country configuration (DOMAIN_MODEL.md §2). Currency, time zone, languages and the postal-code format are data,
/// so a new country needs a dataset entry, not code (CLAUDE.md §2: configuration is never hardcoded).
/// </summary>
public sealed class Country
{
    // A last resort only: input length is bounded and matching is linear. It measures wall-clock time, so it must be far
    // above a slow first run (100 ms rejected valid codes on a busy machine).
    private static readonly TimeSpan PatternTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Longer input is never a postal code (stored codes are at most 12 characters).</summary>
    public const int MaxPostalInputLength = 20;

    // Not mapped (EF maps properties only); built on first use from the stored pattern.
    private Regex? _postalRegex;
    private List<string> _defaultLanguages = [];

    private Country()
    {
        Code = string.Empty;
        CurrencyCode = string.Empty;
        TimeZoneId = string.Empty;
        PostalCodePattern = string.Empty;
        Name = null!;
    }

    public string Code { get; private set; }

    public LocalizedName Name { get; private set; }

    public string CurrencyCode { get; private set; }

    /// <summary>IANA time zone, for example <c>Asia/Singapore</c>. Dates shown to users are in this zone.</summary>
    public string TimeZoneId { get; private set; }

    /// <summary>Language codes in preference order, for example <c>en</c>, <c>my</c>.</summary>
    public IReadOnlyList<string> DefaultLanguages => _defaultLanguages;

    /// <summary>Regular expression for a whole postal code (matched against the full, space-free input).</summary>
    public string PostalCodePattern { get; private set; }

    /// <summary>Display template for addresses, for example <c>{block} {street}, Singapore {postalCode}</c>. Optional.</summary>
    public string? AddressFormat { get; private set; }

    public bool IsActive { get; private set; }

    public static Country Create(
        string code,
        LocalizedName name,
        string currencyCode,
        string timeZoneId,
        IEnumerable<string> defaultLanguages,
        string postalCodePattern,
        string? addressFormat,
        bool isActive)
    {
        var country = new Country { Code = LocationCodes.CountryCode(code) };
        country.Update(name, currencyCode, timeZoneId, defaultLanguages, postalCodePattern, addressFormat, isActive);
        return country;
    }

    /// <summary>Applies new values. Returns <c>true</c> if anything changed.</summary>
    public bool Update(
        LocalizedName name,
        string currencyCode,
        string timeZoneId,
        IEnumerable<string> defaultLanguages,
        string postalCodePattern,
        string? addressFormat,
        bool isActive)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(defaultLanguages);

        var currency = LocationCodes.CurrencyCode(currencyCode);
        var timeZone = ValidateTimeZone(timeZoneId);
        var languages = defaultLanguages.Select(LocationCodes.LanguageCode).Distinct().ToList();
        if (languages.Count == 0)
        {
            throw new LocationDomainException("location.language_required", "A country needs at least one default language.");
        }

        var pattern = ValidatePattern(postalCodePattern);
        var format = string.IsNullOrWhiteSpace(addressFormat) ? null : addressFormat.Trim();

        var changed = !Equals(Name, name) || CurrencyCode != currency || TimeZoneId != timeZone
            || !_defaultLanguages.SequenceEqual(languages) || PostalCodePattern != pattern
            || AddressFormat != format || IsActive != isActive;

        Name = name;
        CurrencyCode = currency;
        TimeZoneId = timeZone;
        _defaultLanguages = languages;
        if (PostalCodePattern != pattern)
        {
            PostalCodePattern = pattern;
            _postalRegex = null;
        }

        AddressFormat = format;
        IsActive = isActive;
        return changed;
    }

    /// <summary>
    /// Removes spaces and checks the code against <see cref="PostalCodePattern"/>.
    /// Returns <c>null</c> when the input is not a valid postal code for this country.
    /// </summary>
    public string? NormalizePostalCode(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        // Bound the work done for public input before any normalisation or matching.
        if (input.Length > MaxPostalInputLength)
        {
            return null;
        }

        var candidate = string.Concat(input.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        try
        {
            _postalRegex ??= BuildPostalRegex(PostalCodePattern);
            return _postalRegex.IsMatch(candidate) ? candidate : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    /// <summary>The current date in this country's time zone.</summary>
    public DateOnly Today(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }

    private static string ValidateTimeZone(string? timeZoneId)
    {
        var id = timeZoneId?.Trim();
        if (string.IsNullOrEmpty(id) || !TimeZoneInfo.TryFindSystemTimeZoneById(id, out _))
        {
            throw new LocationDomainException("location.time_zone_invalid", "The time zone is not a known IANA time zone.");
        }

        return id;
    }

    /// <summary>
    /// Anchored and non-backtracking (<c>\d</c> would also match non-ASCII digits, so country data writes [0-9];
    /// ECMAScript mode cannot be combined with NonBacktracking): matching time is linear in the input, and backreferences or
    /// lookarounds are refused when the pattern is validated.
    /// </summary>
    private static Regex BuildPostalRegex(string pattern) =>
        new($@"\A(?:{pattern})\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, PatternTimeout);

    private static string ValidatePattern(string? pattern)
    {
        var value = pattern?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > 200)
        {
            throw new LocationDomainException("location.postal_pattern_invalid", "A postal-code pattern of up to 200 characters is required.");
        }

        try
        {
            // Validate exactly the expression that runs (anchored), so a pattern that only breaks once wrapped
            // (for example an inline comment swallowing the closing group) is rejected here, not on every lookup.
            _ = BuildPostalRegex(value);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            throw new LocationDomainException("location.postal_pattern_invalid", "The postal-code pattern is not a valid regular expression.");
        }

        return value;
    }
}
