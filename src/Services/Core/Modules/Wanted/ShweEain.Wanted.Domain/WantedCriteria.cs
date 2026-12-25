using System.Text;
using System.Text.RegularExpressions;

namespace ShweEain.Wanted.Domain;

/// <summary>The most a request may pay per month, on one price basis (a price always carries its basis).</summary>
public sealed record Budget
{
    /// <summary>The Listing context's limit for one monthly amount.</summary>
    public const decimal MaxAmount = 100_000m;

    private Budget(decimal max, string currency, PriceBasis basis)
    {
        Max = max;
        Currency = currency;
        Basis = basis;
    }

    public decimal Max { get; }

    public string Currency { get; }

    public PriceBasis Basis { get; }

    public static Budget Create(decimal max, string currency, PriceBasis basis)
    {
        if (max <= 0 || max > MaxAmount || decimal.Round(max, 2) != max)
        {
            throw new WantedDomainException("wanted.budget_invalid", $"The budget must be more than 0 and at most {MaxAmount}, in cents at most.");
        }

        if (currency is not { Length: 3 } || !currency.All(char.IsAsciiLetterUpper))
        {
            throw new WantedDomainException("wanted.currency_invalid", "The currency must be a three-letter ISO code.");
        }

        if (!Enum.IsDefined(basis))
        {
            throw new WantedDomainException("wanted.budget_invalid", "Unknown price basis.");
        }

        return new Budget(max, currency, basis);
    }
}

/// <summary>
/// What a Room Wanted, roommate or group request looks for: a subset of the search filter (SearchFilter v1,
/// SEARCH_FILTER_SPECIFICATION.md), so the same request can run as a search ("rooms for me") and be matched in reverse
/// against a listing ("requests my room fits"). Empty sets mean "any"; they never mean "none" (G-2).
/// </summary>
public sealed partial record WantedCriteria
{
    /// <summary>Filter spec §3.4: groups of 1 to 8 people.</summary>
    public const int MaxPeople = 8;

    /// <summary>Filter spec §3.1: the largest station distance searched.</summary>
    public const int MaxDistanceMeters = 2000;

    public const int MaxFlexibleDays = 60;

    public const int MaxLeaseMonths = 60;

    /// <summary>The most amenities stored; configuration sets the lower limit people see.</summary>
    public const int MaxPreferredAmenities = 20;

    /// <summary>The most areas stored; configuration sets the lower limit people see.</summary>
    public const int MaxAreas = 20;

    private WantedCriteria()
    {
        StationIds = [];
        LineCodes = [];
        AreaIds = [];
        RoomTypes = [];
        Arrangements = [];
        PropertyTypes = [];
        Cooking = [];
        PreferredAmenityIds = [];
        Budget = null!;
    }

    /// <summary>Stations the person wants to live near, sorted and without repeats.</summary>
    public IReadOnlyList<int> StationIds { get; private init; }

    /// <summary>Whole lines (upper-case codes such as <c>EW</c>), sorted and without repeats.</summary>
    public IReadOnlyList<string> LineCodes { get; private init; }

    /// <summary>
    /// Regions and towns (Location) that also suit, sorted and without repeats; a region includes everything in it. With
    /// stations or lines, a room fits when it is near one of those or in one of these areas (Q-6).
    /// </summary>
    public IReadOnlyList<int> AreaIds { get; private init; }

    /// <summary>Walking distance to one of the stations or lines; null without them.</summary>
    public int? MaxDistanceM { get; private init; }

    public Budget Budget { get; private init; }

    /// <summary>The largest deposit the person can pay, in the budget's currency; null = not a constraint.</summary>
    public decimal? MaxDeposit { get; private init; }

    public IReadOnlyList<RoomType> RoomTypes { get; private init; }

    public IReadOnlyList<Arrangement> Arrangements { get; private init; }

    public IReadOnlyList<PropertyType> PropertyTypes { get; private init; }

    public IReadOnlyList<Cooking> Cooking { get; private init; }

    /// <summary>How many people move in together (1 for one person).</summary>
    public int GroupSize { get; private init; }

    /// <summary>The most people the person accepts sharing a room with them (filter spec §3.4); null = any.</summary>
    public int? MaxSharing { get; private init; }

    public DateOnly MoveIn { get; private init; }

    /// <summary>Days after <see cref="MoveIn"/> that still suit.</summary>
    public int FlexibleDays { get; private init; }

    /// <summary>How long the person wants to rent; null = not stated.</summary>
    public int? LeaseMonths { get; private init; }

    /// <summary>
    /// Amenities the person would like (Reference), sorted and without repeats. A wish, not a condition: it is shown to
    /// owners and never leaves a room out of matching or alerts, because many owners do not state every amenity (K-114).
    /// </summary>
    public IReadOnlyList<int> PreferredAmenityIds { get; private init; }

    public bool HasStations => StationIds.Count > 0 || LineCodes.Count > 0;

    public bool HasLocation => HasStations || AreaIds.Count > 0;

    public static WantedCriteria Create(
        IEnumerable<int>? stationIds,
        IEnumerable<string>? lineCodes,
        int? maxDistanceM,
        Budget budget,
        decimal? maxDeposit,
        IEnumerable<RoomType>? roomTypes,
        IEnumerable<Arrangement>? arrangements,
        IEnumerable<PropertyType>? propertyTypes,
        IEnumerable<Cooking>? cooking,
        int groupSize,
        int? maxSharing,
        DateOnly moveIn,
        int flexibleDays,
        int? leaseMonths,
        IEnumerable<int>? preferredAmenityIds = null,
        IEnumerable<int>? areaIds = null)
    {
        ArgumentNullException.ThrowIfNull(budget);
        var stations = (stationIds ?? []).Distinct().Order().ToList();
        if (stations.Any(id => id <= 0))
        {
            throw new WantedDomainException("wanted.station_invalid", "Station IDs are positive numbers.");
        }

        var lines = (lineCodes ?? []).Select(c => c?.Trim().ToUpperInvariant() ?? string.Empty).Distinct().Order(StringComparer.Ordinal).ToList();
        if (lines.Any(c => !LinePattern().IsMatch(c)))
        {
            throw new WantedDomainException("wanted.line_invalid", "Line codes are 2 to 6 letters or digits.");
        }

        var hasStations = stations.Count > 0 || lines.Count > 0;
        if (maxDistanceM is not null && (!hasStations || maxDistanceM < 100 || maxDistanceM > MaxDistanceMeters))
        {
            throw new WantedDomainException("wanted.distance_invalid", $"A walking distance needs stations or lines and is 100 to {MaxDistanceMeters} metres.");
        }

        if (maxDeposit is { } deposit && (deposit < 0 || deposit > Budget.MaxAmount * 12 || decimal.Round(deposit, 2) != deposit))
        {
            throw new WantedDomainException("wanted.deposit_invalid", "The largest deposit must be 0 or more, in cents at most.");
        }

        if (groupSize is < 1 or > MaxPeople)
        {
            throw new WantedDomainException("wanted.group_size_invalid", $"A group is 1 to {MaxPeople} people.");
        }

        if (maxSharing is < 1 or > MaxPeople)
        {
            throw new WantedDomainException("wanted.max_sharing_invalid", $"Sharing is 1 to {MaxPeople} people.");
        }

        if (flexibleDays is < 0 or > MaxFlexibleDays)
        {
            throw new WantedDomainException("wanted.flexible_days_invalid", $"Flexible days are 0 to {MaxFlexibleDays}.");
        }

        if (leaseMonths is < 1 or > MaxLeaseMonths)
        {
            throw new WantedDomainException("wanted.lease_invalid", $"The lease is 1 to {MaxLeaseMonths} months.");
        }

        var amenities = (preferredAmenityIds ?? []).Distinct().Order().ToList();
        if (amenities.Count > MaxPreferredAmenities || amenities.Any(id => id <= 0))
        {
            throw new WantedDomainException("wanted.amenities_invalid", $"Up to {MaxPreferredAmenities} amenity IDs, which are positive numbers.");
        }

        var areas = (areaIds ?? []).Distinct().Order().ToList();
        if (areas.Count > MaxAreas || areas.Any(id => id <= 0))
        {
            throw new WantedDomainException("wanted.area_invalid", $"Up to {MaxAreas} area IDs, which are positive numbers.");
        }

        return new WantedCriteria
        {
            StationIds = stations,
            LineCodes = lines,
            AreaIds = areas,
            MaxDistanceM = hasStations ? maxDistanceM : null,
            Budget = budget,
            MaxDeposit = maxDeposit,
            RoomTypes = Set(roomTypes),
            Arrangements = Set(arrangements),
            PropertyTypes = Set(propertyTypes),
            Cooking = Set(cooking),
            GroupSize = groupSize,
            MaxSharing = maxSharing,
            MoveIn = moveIn,
            FlexibleDays = flexibleDays,
            LeaseMonths = leaseMonths,
            PreferredAmenityIds = amenities,
        };
    }

    /// <summary>Equal content (records compare lists by reference, so this compares them item by item).</summary>
    public bool SameAs(WantedCriteria? other) =>
        other is not null
        && StationIds.SequenceEqual(other.StationIds) && LineCodes.SequenceEqual(other.LineCodes) && AreaIds.SequenceEqual(other.AreaIds) && MaxDistanceM == other.MaxDistanceM
        && Budget == other.Budget && MaxDeposit == other.MaxDeposit
        && RoomTypes.SequenceEqual(other.RoomTypes) && Arrangements.SequenceEqual(other.Arrangements)
        && PropertyTypes.SequenceEqual(other.PropertyTypes) && Cooking.SequenceEqual(other.Cooking)
        && GroupSize == other.GroupSize && MaxSharing == other.MaxSharing
        && MoveIn == other.MoveIn && FlexibleDays == other.FlexibleDays && LeaseMonths == other.LeaseMonths
        && PreferredAmenityIds.SequenceEqual(other.PreferredAmenityIds);

    /// <summary>The same request with a new move-in date (a repost confirms the date).</summary>
    public WantedCriteria WithMoveIn(DateOnly moveIn) => this with { MoveIn = moveIn };

    private static List<T> Set<T>(IEnumerable<T>? values)
        where T : struct, Enum
    {
        var list = (values ?? []).Distinct().Order().ToList();
        return list.All(v => Enum.IsDefined(v)) ? list : throw new WantedDomainException("wanted.value_invalid", $"Unknown {typeof(T).Name} value.");
    }

    [GeneratedRegex(@"\A[A-Z0-9]{2,6}\z", RegexOptions.CultureInvariant)]
    private static partial Regex LinePattern();
}

/// <summary>Free text of an ad in Myanmar and/or English, trimmed and normalised to NFC; at least one is required.</summary>
public sealed record WantedText
{
    private WantedText(string? my, string? en)
    {
        My = my;
        En = en;
    }

    public string? My { get; }

    public string? En { get; }

    public static WantedText Create(string? my, string? en, int maxLength)
    {
        var m = Normalize(my);
        var e = Normalize(en);
        if (m is null && e is null)
        {
            throw new WantedDomainException("wanted.description_required", "Write a few words about yourself in Myanmar or English.");
        }

        if (m?.Length > maxLength || e?.Length > maxLength)
        {
            throw new WantedDomainException("wanted.description_too_long", $"The description is limited to {maxLength} characters.");
        }

        if (m is not null && !m.Any(c => c is >= 'က' and <= '႟'))
        {
            throw new WantedDomainException("wanted.description_my_invalid", "The Myanmar description contains no Myanmar characters.");
        }

        // Invisible characters between digits would hide a phone number from the content screen (T-25, Phase 15
        // security review M1).
        if ((m ?? string.Empty).Concat(e ?? string.Empty).Any(IsForbidden))
        {
            throw new WantedDomainException("wanted.description_invalid", "The description contains control or invisible characters.");
        }

        return new WantedText(m, e);
    }

    /// <summary>
    /// The listing text rule: control characters (except line feed and tab), invisible format characters such as
    /// bidirectional overrides, zero-width spaces and the BOM, and line/paragraph separators. ZWNJ and ZWJ stay allowed
    /// because Myanmar text uses them.
    /// </summary>
    private static bool IsForbidden(char c) =>
        (char.IsControl(c) && c is not '\n' and not '\t')
        || (char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format && c is not '\u200C' and not '\u200D')
        || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator;

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Normalize(NormalizationForm.FormC);
}

/// <summary>Lifestyle keys from reference data (Reference: <c>lifestyle_option</c>): who the person is and what they look for.</summary>
public sealed partial record Lifestyle
{
    public const int MaxItems = 10;

    private Lifestyle(IReadOnlyList<string> aboutMe, IReadOnlyList<string> lookingFor)
    {
        AboutMe = aboutMe;
        LookingFor = lookingFor;
    }

    public static Lifestyle Empty { get; } = new([], []);

    public IReadOnlyList<string> AboutMe { get; }

    public IReadOnlyList<string> LookingFor { get; }

    public IEnumerable<string> AllKeys => AboutMe.Concat(LookingFor);

    public static Lifestyle Create(IEnumerable<string>? aboutMe, IEnumerable<string>? lookingFor) =>
        new(Keys(aboutMe), Keys(lookingFor));

    public bool SameAs(Lifestyle other) =>
        other is not null && AboutMe.SequenceEqual(other.AboutMe) && LookingFor.SequenceEqual(other.LookingFor);

    private static List<string> Keys(IEnumerable<string>? keys)
    {
        var list = (keys ?? []).Select(k => k?.Trim() ?? string.Empty).Distinct().Order(StringComparer.Ordinal).ToList();
        if (list.Count > MaxItems)
        {
            throw new WantedDomainException("wanted.lifestyle_too_many", $"Choose at most {MaxItems} lifestyle items in each list.");
        }

        return list.All(k => KeyPattern().IsMatch(k)) ? list : throw new WantedDomainException("wanted.lifestyle_invalid", "Unknown lifestyle item.");
    }

    [GeneratedRegex(@"\A[a-z][a-z0-9_]{1,39}\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}

/// <summary>Everything the owner writes in an ad. Which parts are required depends on the kind.</summary>
public sealed record WantedContent(
    WantedCriteria? Criteria,
    Guid? LinkedListingId,
    Lifestyle Lifestyle,
    WantedText Text,
    IReadOnlyList<ContactChannel> ContactChannels);
