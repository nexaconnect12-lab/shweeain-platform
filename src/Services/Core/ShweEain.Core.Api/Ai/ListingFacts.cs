using System.Globalization;
using System.Text.RegularExpressions;
using ShweEain.Ai.Application;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;
using ShweEain.Location.Application;
using ShweEain.Reference.Application;

namespace ShweEain.Core.Api.Ai;

/// <summary>
/// The allow-list of what the AI provider may see of a room ad (ADR-0027, T-13): answers in plain words. A new question of
/// the wizard is sent only after it is added here. The address, contact channels, photos and IDs are never read; an
/// answer that is missing or "unknown" is left out, never turned into "no" or 0.
/// </summary>
internal static partial class ListingFacts
{
    public static IReadOnlyList<AdFact> From(DraftDocument doc, NearbyStationDto? station, IReadOnlyDictionary<int, AmenityDto> amenities)
    {
        var facts = new List<AdFact>();
        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                facts.Add(new AdFact(name, value));
            }
        }

        var (home, offer) = (doc.Property, doc.Offer);
        Add("Type of home", home?.PropertyType switch
        {
            PropertyType.Hdb => "HDB flat",
            PropertyType.Condo => "condominium",
            PropertyType.Apartment => "apartment",
            PropertyType.Landed => "landed house",
            PropertyType.Shophouse => "shophouse",
            _ => null,
        });
        Add("Size of the HDB flat", home?.FlatType switch
        {
            FlatType.OneRoom => "1-room flat",
            FlatType.TwoRoom => "2-room flat",
            FlatType.ThreeRoom => "3-room flat",
            FlatType.FourRoom => "4-room flat",
            FlatType.FiveRoom => "5-room flat",
            FlatType.Executive => "executive flat",
            FlatType.Jumbo => "jumbo flat",
            _ => null,
        });
        Add("Floor area of the whole home", home?.FloorAreaSqm is { } area ? $"{Number(area)} square metres" : null);
        Add("The owner lives in the home", home?.OwnerStaying switch { YesNoUnknown.Yes => "yes", YesNoUnknown.No => "no", _ => null });
        Add("Other people living in the home", home?.OtherOccupants is { } others ? Number(others) : null);
        Add("What is offered", offer?.Arrangement switch
        {
            Arrangement.WholeRoom => "a whole room",
            Arrangement.SharedRoom => "a place in a shared room",
            Arrangement.BedSpace => "a bed space",
            Arrangement.EntireProperty => "the entire home",
            _ => null,
        });

        var rooms = doc.Rooms ?? [];
        var offered = offer?.RoomIndexes is { Count: > 0 } indexes ? [.. indexes.Where(i => i >= 0 && i < rooms.Count).Distinct().Select(i => rooms[i])] : rooms;
        foreach (var room in offered)
        {
            Add("Room", Room(room));
        }

        Add("Rent", offer is { PriceAmount: { } price, PriceBasis: { } basis } ? $"S${Number(price)} per {Basis(basis)} per month" : null);
        Add("Deposit", offer?.Deposit switch
        {
            { Status: TermsStatus.None } => "none",
            { Status: TermsStatus.Required, Months: { } months } => $"{Number(months)} month(s) of rent",
            { Status: TermsStatus.Required, Amount: { } amount } => $"S${Number(amount)}",
            { Status: TermsStatus.Required } => "required",
            _ => null,
        });
        Add("Agent fee", offer?.AgentFee switch
        {
            { Status: TermsStatus.None } => "none",
            { Status: TermsStatus.Required, Amount: { } amount } => $"S${Number(amount)}",
            { Status: TermsStatus.Required } => "required",
            _ => null,
        });
        Add("Utilities (water, electricity)", offer?.Utilities switch
        {
            { Status: UtilitiesStatus.Included } => "included in the rent",
            { Status: UtilitiesStatus.Separate, Amount: { } amount } => $"not included in the rent, S${Number(amount)} per month",
            { Status: UtilitiesStatus.Separate } => "not included in the rent",
            _ => null,
        });
        Add("Most people allowed", offer?.MaxOccupancy is { } most ? Number(most) : null);
        Add("People living there now", offer?.CurrentOccupants is { } current ? Number(current) : null);
        Add("Available from", offer?.AvailableFrom is { } from ? from.ToString("d MMMM yyyy (yyyy-MM-dd)", CultureInfo.InvariantCulture) : null);
        Add("Shortest lease", offer?.MinLeaseMonths is { } shortest ? $"{Number(shortest)} month(s)" : null);
        Add("Longest lease", offer?.MaxLeaseMonths is { } longest ? $"{Number(longest)} month(s)" : null);
        Add("Cooking", offer?.Cooking switch { CookingPolicy.Full => "allowed", CookingPolicy.Light => "light cooking only", CookingPolicy.None => "not allowed", _ => null });
        Add("Smoking", Rule(offer?.Smoking));
        Add("Visitors", Rule(offer?.Visitors));
        Add("Pets", Rule(offer?.Pets));
        var chosen = (offer?.AmenityIds ?? []).Distinct().Select(amenities.GetValueOrDefault).OfType<AmenityDto>().Select(a => Both(a.Name.En, a.Name.My)).ToList();
        Add("Amenities", string.Join("; ", chosen));
        Add("Nearest MRT or LRT station", station is null ? null : $"{Both(station.Name.En, station.Name.My)}, {string.Join(", ", station.Lines.Select(l => l.StationCode))}");
        return facts;
    }

    /// <summary>Every name of the amenities the advertiser did not choose; "ဝိုင်ဖိုင် (Wi-Fi)" counts as two names.</summary>
    public static IReadOnlyList<string> NotOffered(DraftDocument doc, IReadOnlyDictionary<int, AmenityDto> amenities)
    {
        var chosen = (doc.Offer?.AmenityIds ?? []).ToHashSet();
        static IEnumerable<string> Names(AmenityDto a) => new[] { a.Name.En, a.Name.My }.OfType<string>()
            .SelectMany(n => n.Split(['(', ')'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var allowed = amenities.Values.Where(a => chosen.Contains(a.Id)).SelectMany(Names).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. amenities.Values.Where(a => !chosen.Contains(a.Id)).SelectMany(Names).Where(n => !allowed.Contains(n)).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Whether the text gives the place away: a block or postal code of any ad, or this ad's street. Address books write
    /// "Ang Mo Kio Avenue 3" in several ways, so common short forms count as the same.
    /// </summary>
    public static bool HasAddress(string text, PostalAddressDto? address)
    {
        var plain = Plain(text);
        return AddressPattern().IsMatch(plain) || (address is not null && !string.IsNullOrWhiteSpace(address.Street) && $" {plain} ".Contains($" {Plain(address.Street)} ", StringComparison.Ordinal));
    }

    private static string Plain(string text)
    {
        var ascii = string.Concat(text.Select(c => c is >= '\u1040' and <= '\u1049' ? (char)('0' + (c - '\u1040')) : char.ToLowerInvariant(c)));
        var words = WordPattern().Matches(ascii).Select(m => m.Value switch
        {
            "avenue" => "ave",
            "street" => "st",
            "road" => "rd",
            "drive" => "dr",
            "crescent" => "cres",
            "close" => "cl",
            "place" => "pl",
            "central" => "ctrl",
            "north" => "nth",
            "south" => "sth",
            "jalan" => "jln",
            "lorong" => "lor",
            "bukit" => "bt",
            _ => m.Value,
        });
        return string.Join(' ', words);
    }

    [GeneratedRegex(@"[a-z]+|\d+[a-z]?|[^\sa-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex WordPattern();

    /// <summary>"blk 123", "block 123", "တိုက်အမှတ် 123", or six digits as in a Singapore postal code.</summary>
    [GeneratedRegex(@"(?:\bblk|\bblock|တိုက်(?:အမှတ်|နံပါတ်)|ဘလောက်)\W{0,3}\d{1,4}[a-z]?\b|\bsingapore \d{6}\b|(?<![$\d] ?)\b\d{6}\b", RegexOptions.CultureInvariant)]
    private static partial Regex AddressPattern();

    private static string? Room(DraftRoom room)
    {
        string?[] parts =
        [
            room.RoomType switch
            {
                RoomType.Master => "master bedroom",
                RoomType.Common => "common room",
                RoomType.Junior => "junior master bedroom",
                RoomType.Study => "study room",
                RoomType.Studio => "studio",
                RoomType.Utility => "utility room",
                _ => null,
            },
            room.BathroomType switch { BathroomType.Attached => "own attached bathroom", BathroomType.Shared => "shared bathroom", _ => null },
            room.BedType switch
            {
                BedType.Single => "single bed",
                BedType.SuperSingle => "super single bed",
                BedType.Queen => "queen bed",
                BedType.King => "king bed",
                BedType.Bunk => "bunk bed",
                BedType.None => "no bed",
                _ => null,
            },
            room.Furnishing switch { Furnishing.Full => "fully furnished", Furnishing.Partial => "partly furnished", Furnishing.None => "not furnished", _ => null },
            room.MaxOccupancy is { } most ? $"for at most {Number(most)} person(s)" : null,
        ];
        return string.Join(", ", parts.OfType<string>());
    }

    private static string Basis(PriceBasis basis) => basis switch { PriceBasis.PerPerson => "person", PriceBasis.PerBed => "bed", PriceBasis.PerRoom => "room", _ => "entire home" };

    private static string? Rule(HouseRulePolicy? rule) => rule switch
    {
        HouseRulePolicy.Allowed => "allowed",
        HouseRulePolicy.Restricted => "allowed with limits; ask the advertiser",
        HouseRulePolicy.NotAllowed => "not allowed",
        _ => null,
    };

    private static string Both(string en, string? my) => my is null ? en : $"{en} / {my}";

    private static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
