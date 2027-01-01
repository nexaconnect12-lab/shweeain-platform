using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ShweEain.Listing.Domain;
using ListingAggregate = ShweEain.Listing.Domain.Listing;

namespace ShweEain.Listing.Application;

// The wizard draft document (FR-LST-01, FR-LST-02; API_DESIGN.md §6.1). Every member is optional while the advertiser
// works: null means "not answered yet". An answer of "unknown" is an explicit enum value, never a missing one, so a
// published listing never turns an unanswered question into zero or false. Completeness is checked only on publish.

public sealed record DraftDocument
{
    public string? CountryCode { get; init; }

    public string? PostalCode { get; init; }

    /// <summary>Only in requests and in the owner's responses; stored encrypted outside the document (INV-10).</summary>
    public string? UnitNumber { get; init; }

    public DraftProperty? Property { get; init; }

    public IReadOnlyList<DraftRoom>? Rooms { get; init; }

    public DraftOffer? Offer { get; init; }

    public DraftText? Text { get; init; }

    public IReadOnlyList<ContactChannel>? ContactChannels { get; init; }

    /// <summary>Photo IDs (Media) in display order; the first is the cover.</summary>
    public IReadOnlyList<Guid>? PhotoIds { get; init; }

    /// <summary>Where the wizard was, so it can resume there.</summary>
    public int? Step { get; init; }
}

public sealed record DraftProperty
{
    public PropertyType? PropertyType { get; init; }

    public FlatType? FlatType { get; init; }

    public decimal? FloorAreaSqm { get; init; }

    public YesNoUnknown? OwnerStaying { get; init; }

    public int? OtherOccupants { get; init; }
}

public sealed record DraftRoom
{
    public RoomType? RoomType { get; init; }

    public BathroomType? BathroomType { get; init; }

    public BedType? BedType { get; init; }

    public Furnishing? Furnishing { get; init; }

    public int? MaxOccupancy { get; init; }
}

public sealed record DraftDeposit
{
    public TermsStatus? Status { get; init; }

    public decimal? Amount { get; init; }

    public decimal? Months { get; init; }
}

public sealed record DraftAmount
{
    public TermsStatus? Status { get; init; }

    public decimal? Amount { get; init; }
}

public sealed record DraftUtilities
{
    public UtilitiesStatus? Status { get; init; }

    public decimal? Amount { get; init; }
}

public sealed record DraftOffer
{
    public Arrangement? Arrangement { get; init; }

    /// <summary>Positions in <see cref="DraftDocument.Rooms"/> that this offer covers.</summary>
    public IReadOnlyList<int>? RoomIndexes { get; init; }

    public decimal? PriceAmount { get; init; }

    public PriceBasis? PriceBasis { get; init; }

    public DraftDeposit? Deposit { get; init; }

    public DraftAmount? AgentFee { get; init; }

    public DraftUtilities? Utilities { get; init; }

    public int? MaxOccupancy { get; init; }

    public int? CurrentOccupants { get; init; }

    public DateOnly? AvailableFrom { get; init; }

    public int? MinLeaseMonths { get; init; }

    public int? MaxLeaseMonths { get; init; }

    public CookingPolicy? Cooking { get; init; }

    public HouseRulePolicy? Smoking { get; init; }

    public HouseRulePolicy? Visitors { get; init; }

    public HouseRulePolicy? Pets { get; init; }

    public OfferGender? ForGender { get; init; }

    public YesNoUnknown? Couples { get; init; }

    public AirconUse? Aircon { get; init; }

    public FloorLevel? Floor { get; init; }

    public HouseRules ToHouseRules() => new(
        Cooking ?? CookingPolicy.Unknown,
        Smoking ?? HouseRulePolicy.Unknown,
        Visitors ?? HouseRulePolicy.Unknown,
        Pets ?? HouseRulePolicy.Unknown,
        ForGender ?? OfferGender.Unknown,
        Couples ?? YesNoUnknown.Unknown,
        Aircon ?? AirconUse.Unknown);

    public IReadOnlyList<int>? AmenityIds { get; init; }
}

public sealed record DraftText
{
    public string? TitleMy { get; init; }

    public string? TitleEn { get; init; }

    public string? DescriptionMy { get; init; }

    public string? DescriptionEn { get; init; }
}

/// <summary>Reads and checks the shape of draft documents (types, sizes, ranges). Completeness is not checked here.</summary>
public static partial class DraftDocuments
{
    /// <summary>A full draft with long descriptions in both languages stays far below this.</summary>
    public const int MaxBytes = 32 * 1024;

    public const int MaxUnitNumberLength = 12;

    public static readonly JsonSerializerOptions Json = CreateOptions();

    /// <summary>Unit numbers like <c>#05-123</c>, <c>05-123A</c> or <c>B1-02</c>; normalised to <c>#05-123</c>.</summary>
    [GeneratedRegex(@"\A#?([0-9A-Z]{1,3})-([0-9A-Z]{1,5})\z", RegexOptions.CultureInvariant)]
    private static partial Regex UnitNumberPattern();

    /// <summary>Parses a document; null with errors keyed by JSON path when it is not valid.</summary>
    public static DraftDocument? Parse(string json, int maxPhotos, out Dictionary<string, string[]> errors)
    {
        errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        DraftDocument? doc;
        try
        {
            doc = JsonSerializer.Deserialize<DraftDocument>(json, Json);
        }
        catch (JsonException ex)
        {
            errors[string.IsNullOrEmpty(ex.Path) ? "data" : "data" + ex.Path.TrimStart('$')] = ["Not valid here: unknown member, wrong type or unknown value."];
            return null;
        }

        if (doc is null)
        {
            errors["data"] = ["A JSON object is required."];
            return null;
        }

        Check(doc, maxPhotos, errors);
        return errors.Count == 0 ? doc with { UnitNumber = NormaliseUnitNumber(doc.UnitNumber) } : null;
    }

    public static string Serialize(DraftDocument doc) => JsonSerializer.Serialize(doc with { UnitNumber = null }, Json);

    /// <summary>Stored documents were checked when saved; a stored document that no longer parses is a bug.</summary>
    public static DraftDocument Restore(string json) =>
        JsonSerializer.Deserialize<DraftDocument>(json, Json) ?? throw new InvalidOperationException("A stored draft is empty.");

    public static string? NormaliseUnitNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var match = UnitNumberPattern().Match(value.Trim().ToUpperInvariant());
        return match.Success ? $"#{match.Groups[1].Value}-{match.Groups[2].Value}" : null;
    }

    private static void Check(DraftDocument d, int maxPhotos, Dictionary<string, string[]> errors)
    {
        void Error(string path, string message) => errors[path] = [message];

        if (d.CountryCode is { } country && (country.Length != 2 || !country.All(char.IsAsciiLetterUpper)))
        {
            Error("data.countryCode", "Two upper-case letters.");
        }

        if (d.PostalCode is { } postal && (postal.Length is 0 or > 12 || !postal.All(char.IsAsciiLetterOrDigit)))
        {
            Error("data.postalCode", "Up to 12 letters or digits.");
        }

        if (!string.IsNullOrWhiteSpace(d.UnitNumber) && (d.UnitNumber.Length > MaxUnitNumberLength || NormaliseUnitNumber(d.UnitNumber) is null))
        {
            Error("data.unitNumber", "A unit number like #05-123.");
        }

        if (d.Property is { } p)
        {
            if (p.FloorAreaSqm is { } area && area is <= 0 or > 100_000)
            {
                Error("data.property.floorAreaSqm", "Greater than 0 and at most 100000.");
            }

            if (p.OtherOccupants is { } others && others is < 0 or > Domain.Property.MaxOccupantsValue)
            {
                Error("data.property.otherOccupants", $"0 to {Domain.Property.MaxOccupantsValue}.");
            }
        }

        var roomCount = d.Rooms?.Count ?? 0;
        if (roomCount > Domain.Property.MaxRooms)
        {
            Error("data.rooms", $"Up to {Domain.Property.MaxRooms} rooms.");
        }

        for (var i = 0; i < roomCount; i++)
        {
            if (d.Rooms![i] is null)
            {
                Error($"data.rooms[{i}]", "A room object is required.");
            }
            else if (d.Rooms[i].MaxOccupancy is { } max && max is < 1 or > Domain.Property.MaxOccupantsValue)
            {
                Error($"data.rooms[{i}].maxOccupancy", $"1 to {Domain.Property.MaxOccupantsValue}.");
            }
        }

        if (d.Offer is { } o)
        {
            CheckOffer(o, roomCount, Error);
        }

        if (d.Text is { } t)
        {
            CheckLength(t.TitleMy, ListingAggregate.MaxTitleLength, "data.text.titleMy", Error);
            CheckLength(t.TitleEn, ListingAggregate.MaxTitleLength, "data.text.titleEn", Error);
            CheckLength(t.DescriptionMy, ListingAggregate.MaxDescriptionLength, "data.text.descriptionMy", Error);
            CheckLength(t.DescriptionEn, ListingAggregate.MaxDescriptionLength, "data.text.descriptionEn", Error);
        }

        if (d.ContactChannels is { } channels && channels.Distinct().Count() != channels.Count)
        {
            Error("data.contactChannels", "Each channel once.");
        }

        if (d.PhotoIds is { } photos && (photos.Count > maxPhotos || photos.Distinct().Count() != photos.Count || photos.Contains(Guid.Empty)))
        {
            Error("data.photoIds", $"Up to {maxPhotos} distinct photo IDs.");
        }

        if (d.Step is { } step && step is < 0 or > 100)
        {
            Error("data.step", "0 to 100.");
        }
    }

    private static void CheckOffer(DraftOffer o, int roomCount, Action<string, string> error)
    {
        if (o.RoomIndexes is { } indexes && (indexes.Count > Domain.Property.MaxRooms || indexes.Distinct().Count() != indexes.Count || indexes.Any(i => i < 0 || i >= roomCount)))
        {
            error("data.offer.roomIndexes", "Distinct positions of rooms in data.rooms.");
        }

        CheckMoney(o.PriceAmount, "data.offer.priceAmount", error, allowZero: false);
        CheckMoney(o.Deposit?.Amount, "data.offer.deposit.amount", error);
        CheckMoney(o.AgentFee?.Amount, "data.offer.agentFee.amount", error);
        CheckMoney(o.Utilities?.Amount, "data.offer.utilities.amount", error);
        if (o.Deposit?.Months is { } months && months is <= 0 or > 24)
        {
            error("data.offer.deposit.months", "Greater than 0 and at most 24.");
        }

        if (o.MaxOccupancy is { } max && max is < 1 or > Domain.Property.MaxOccupantsValue)
        {
            error("data.offer.maxOccupancy", $"1 to {Domain.Property.MaxOccupantsValue}.");
        }

        if (o.CurrentOccupants is { } current && current is < 0 or > Domain.Property.MaxOccupantsValue)
        {
            error("data.offer.currentOccupants", $"0 to {Domain.Property.MaxOccupantsValue}.");
        }

        foreach (var (value, path) in new[] { (o.MinLeaseMonths, "data.offer.minLeaseMonths"), (o.MaxLeaseMonths, "data.offer.maxLeaseMonths") })
        {
            if (value is { } m && m is < 1 or > LeaseTerms.MaxLeaseMonths)
            {
                error(path, $"1 to {LeaseTerms.MaxLeaseMonths} months.");
            }
        }

        if (o.AmenityIds is { } amenities && (amenities.Count > OfferTerms.MaxAmenities || amenities.Distinct().Count() != amenities.Count))
        {
            error("data.offer.amenityIds", $"Up to {OfferTerms.MaxAmenities} distinct amenity IDs.");
        }
    }

    private static void CheckMoney(decimal? amount, string path, Action<string, string> error, bool allowZero = true)
    {
        if (amount is { } a && (a < 0 || (!allowZero && a == 0) || a > Money.MaxAmount || decimal.Round(a, 2) != a))
        {
            error(path, allowZero ? "0 or more, at most 2 decimals." : "Greater than 0, at most 2 decimals.");
        }
    }

    private static void CheckLength(string? value, int max, string path, Action<string, string> error)
    {
        if (value is { Length: var length } && length > max)
        {
            error(path, $"At most {max} characters.");
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            MaxDepth = 8,
            NumberHandling = JsonNumberHandling.Strict,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false));
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}

/// <summary>
/// Looks for contact details, links and unit numbers in listing text (Phase 13 review flags, K-89, INV-10). A screen
/// for review, not a filter: it errs on the side of flagging, and a moderator decides.
/// </summary>
public static partial class ListingContentScreen
{
    // Eight or more digits (Singapore numbers have 8, Myanmar mobile numbers 9 to 11), allowing spaces, dashes and
    // brackets between them. Dots are not separators, and dates and money amounts are removed first (NotNumbers), so
    // "2027-01-15", "15-01-2027" and "1500000 ကျပ်" are not read as phone numbers. Every pattern runs without
    // backtracking, so its time grows linearly with the text (T-22).
    [GeneratedRegex(@"(?:\+?\d[\s()\-]?){8,}", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"\b\d{4}[-/.]\d{1,2}[-/.]\d{1,2}\b|\b\d{1,2}[-/.]\d{1,2}[-/.]\d{2,4}\b|(?:S?\$|SGD|MMK|Ks\.?|USD)\s*\d[\d,. ]*|\d[\d,.]*\s*(?:ကျပ်|သိန်း|kyats?|MMK|Ks\b|SGD|USD|dollars?|\$)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex NotNumbers();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+\s*(?:@|\(at\)|\[at\])\s*[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex EmailPattern();

    // Messaging handles and app names next to something that looks like a handle or number.
    [GeneratedRegex(@"(?:^|\s)@[A-Za-z0-9_]{4,}|\b(?:t\.me|wa\.me|viber\.click)\b|\b(?:whatsapp|telegram|viber|wechat|line\s?id|tele)\b\s*[:\-]?\s*[@+\d]", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex HandlePattern();

    [GeneratedRegex(@"\b(?:https?://|www\.)\S+|\b[A-Za-z0-9\-]{2,}\.(?:com|net|org|sg|mm|io|me|co|info|biz|xyz|link|ly)(?:/\S*)?\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex LinkPattern();

    // #05-123, # 05 - 123, unit 05-123 (a bare "05-123" is not flagged: it is also how lease ranges are written).
    [GeneratedRegex(@"#\s?\d{1,3}\s?-\s?\d{1,5}\b|\bunit\s*(?:no\.?\s*)?\d{1,3}\s?-\s?\d{1,5}\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex UnitPattern();

    /// <summary>Myanmar digits (၀–၉) are read as ASCII digits first, so numbers written in Myanmar script are found too.</summary>
    public static IReadOnlySet<ReviewReason> Scan(params string?[] texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var found = new HashSet<ReviewReason>();
        foreach (var raw in texts)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var text = ToAsciiDigits(raw);
            if (PhonePattern().IsMatch(NotNumbers().Replace(text, " ")) || EmailPattern().IsMatch(text) || HandlePattern().IsMatch(text))
            {
                found.Add(ReviewReason.ContactDetailsInText);
            }

            if (LinkPattern().IsMatch(text))
            {
                found.Add(ReviewReason.LinkInText);
            }

            if (UnitPattern().IsMatch(text))
            {
                found.Add(ReviewReason.UnitNumberInText);
            }
        }

        return found;
    }

    private static string ToAsciiDigits(string text) =>
        string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var c = source[i];
                span[i] = c is >= '\u1040' and <= '\u1049' ? (char)('0' + (c - '\u1040')) : c;
            }
        });
}
