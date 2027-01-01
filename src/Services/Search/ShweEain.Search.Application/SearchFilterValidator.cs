using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ShweEain.Search.Application;

/// <summary>Validation rules of SEARCH_FILTER_SPECIFICATION.md §4, plus the inputs not served yet in Phase 07.</summary>
public static class SearchFilterValidator
{
    public const int SupportedFilterVersion = 1;
    public const decimal MaxAmount = 9_999_999_999.99m;

    public static IReadOnlyDictionary<string, string[]> Validate(SearchFilter filter, SearchOptions options)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(options);
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(string field, string message)
        {
            if (!errors.TryGetValue(field, out var list))
            {
                errors[field] = list = [];
            }

            list.Add(message);
        }

        if (filter.FilterVersion is { } version && version != SupportedFilterVersion)
        {
            Add("filterVersion", $"Unsupported filter version. Supported versions: {SupportedFilterVersion}.");
        }

        if (filter.Country is { } country && (country.Length != 2 || !country.All(char.IsAsciiLetterUpper)))
        {
            Add("country", "Must be an ISO 3166-1 alpha-2 code in upper case.");
        }

        if (filter.Location is { } location)
        {
            ValidateLocation(location, options.Location, Add);
        }

        if (filter.Price is { } price)
        {
            if (price.Basis is null)
            {
                Add("price.basis", "A price filter needs a pricing basis: prices on different bases cannot be compared.");
            }
            else if (!SearchValues.PriceBases.Contains(price.Basis))
            {
                Add("price.basis", "Unknown pricing basis.");
            }

            Amount(price.Min, "price.min");
            Amount(price.Max, "price.max");
            if (price.Min > price.Max)
            {
                Add("price", "min must not be greater than max.");
            }
        }

        Amount(filter.MaxDeposit, "maxDeposit");
        Amount(filter.MaxMoveInTotal, "maxMoveInTotal");
        Values(filter.RoomTypes, SearchValues.RoomTypes, "roomTypes");
        Values(filter.Arrangements, SearchValues.Arrangements, "arrangements");
        Values(filter.PropertyTypes, SearchValues.PropertyTypes, "propertyTypes");
        Values(filter.BathroomTypes, SearchValues.BathroomTypes, "bathroomTypes");
        Values(filter.Furnishing, SearchValues.Furnishings, "furnishing");
        Values(filter.BedTypes, SearchValues.BedTypes, "bedTypes");
        Values(filter.Cooking, SearchValues.CookingPolicies, "cooking");
        Values(filter.Smoking, SearchValues.HouseRulePolicies, "smoking");
        Values(filter.Visitors, SearchValues.HouseRulePolicies, "visitors");
        Values(filter.Pets, SearchValues.HouseRulePolicies, "pets");
        Values(filter.AdvertiserTypes, SearchValues.AdvertiserTypes, "advertiserTypes");
        Range(filter.GroupSize, 1, 8, "groupSize");
        Range(filter.MaxSharing, 1, 8, "maxSharing");
        if (filter.OwnerStaying is { } staying && !SearchValues.YesNo.Contains(staying))
        {
            Add("ownerStaying", "Must be yes or no.");
        }

        if (filter.ForGender is { } gender && !SearchValues.SearcherGenders.Contains(gender))
        {
            Add("forGender", "Must be male or female.");
        }

        if (filter.Availability is { } availability)
        {
            if (availability.MoveIn is null && availability.FlexibleDays is not null)
            {
                Add("availability.flexibleDays", "Needs availability.moveIn.");
            }

            if (availability.MoveIn is { } moveIn && (moveIn.Year < 2000 || moveIn.Year > 2100))
            {
                Add("availability.moveIn", "Out of range.");
            }

            Range(availability.FlexibleDays, 0, 90, "availability.flexibleDays");
            Range(availability.LeaseMonths, 1, 60, "availability.leaseMonths");
        }

        Range(filter.RecentlyConfirmedDays, 1, 90, "recentlyConfirmedDays");
        if (filter.RequiredAmenities is { } amenities)
        {
            if (amenities.Any(a => a <= 0))
            {
                Add("requiredAmenities", "Amenity IDs are positive integers.");
            }

            if (amenities.Distinct().Count() > options.MaxRequiredAmenities)
            {
                Add("requiredAmenities", $"At most {options.MaxRequiredAmenities} amenities.");
            }
        }

        if (filter.Keywords is { } keywords)
        {
            if (keywords.Trim().Length > options.MaxKeywordLength)
            {
                Add("keywords", $"At most {options.MaxKeywordLength} characters.");
            }

            if (keywords.Any(char.IsControl))
            {
                Add("keywords", "Control characters are not allowed.");
            }
        }

        if (filter.ExcludeViewed == true)
        {
            Add("excludeViewed", "Needs sign-in, which is not available yet (Phase 11).");
        }

        var sort = filter.Sort ?? SearchValues.BestMatch;
        if (!SearchValues.Sorts.Contains(sort))
        {
            Add("sort", "Unknown sort.");
        }
        else if (sort == SearchValues.NearestMrt && filter.Location is not { Stations.Count: > 0 } and not { Lines.Count: > 0 })
        {
            Add("sort", "nearest_mrt needs stations or lines.");
        }
        else if (sort == SearchValues.NearestPoint && filter.Location?.Point is null)
        {
            Add("sort", "nearest_point needs a point.");
        }
        else if (sort is SearchValues.PriceAsc or SearchValues.PriceDesc && filter.Price?.Basis is null)
        {
            Add("sort", "Sorting by price needs price.basis.");
        }

        return errors.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.Ordinal);

        void Amount(decimal? value, string field)
        {
            if (value is < 0 or > MaxAmount)
            {
                Add(field, "Out of range.");
            }
        }

        void Range(int? value, int min, int max, string field)
        {
            if (value < min || value > max)
            {
                Add(field, $"Must be between {min} and {max}.");
            }
        }

        void Values(IReadOnlyList<string>? values, IReadOnlySet<string> allowed, string field)
        {
            if (values is null)
            {
                return;
            }

            foreach (var value in values.Distinct(StringComparer.Ordinal))
            {
                if (value is null || !allowed.Contains(value))
                {
                    Add(field, "Contains a value outside the allowed list.");
                    break;
                }
            }
        }
    }

    private static void ValidateLocation(LocationFilter l, LocationSearchOptions o, Action<string, string> add)
    {
        var hasStations = l.Stations is { Count: > 0 } || l.Lines is { Count: > 0 };
        if (!hasStations && l.Areas is not { Count: > 0 } && l.PostalCode is null && l.Point is null && l.Viewport is null)
        {
            add("location", "Give at least one of stations, lines, areas, postalCode, point or viewport.");
        }

        if (l.Stations is { } stations && (stations.Count > o.MaxStations || stations.Any(s => s <= 0)))
        {
            add("location.stations", $"At most {o.MaxStations} station IDs, each positive.");
        }

        if (l.Lines is { } lines && (lines.Count > o.MaxLines || lines.Any(c => c is null || c.Length is < 2 or > 4 || !c.All(char.IsAsciiLetter))))
        {
            add("location.lines", $"At most {o.MaxLines} line codes of 2–4 letters.");
        }

        if (l.Areas is { } areas && (areas.Count > o.MaxAreas || areas.Any(a => a <= 0)))
        {
            add("location.areas", $"At most {o.MaxAreas} area IDs, each positive.");
        }

        if (l.MaxDistanceM is { } distance)
        {
            if (!hasStations)
            {
                add("location.maxDistanceM", "Only valid with stations or lines.");
            }
            else if (!o.DistanceOptions.Contains(distance) || distance > o.MaxStationDistanceMeters)
            {
                add("location.maxDistanceM", $"Must be one of {string.Join(", ", o.DistanceOptions.Where(d => d <= o.MaxStationDistanceMeters))}.");
            }
        }

        if (l.PostalCode is { } postal && !IsPostalCode(postal))
        {
            add("location.postalCode", "Must be 3–12 letters or digits.");
        }

        if (l.Point is { } point)
        {
            if (point.Lat is not (>= -90 and <= 90) || point.Lng is not (>= -180 and <= 180))
            {
                add("location.point", "lat and lng are required and must be valid coordinates.");
            }

            if (point.RadiusM is not { } radius || radius < o.MinPointRadiusMeters || radius > o.MaxPointRadiusMeters)
            {
                add("location.point.radiusM", $"Required, between {o.MinPointRadiusMeters} and {o.MaxPointRadiusMeters}.");
            }

            if (point.PostalCode is { } name && !IsPostalCode(name))
            {
                add("location.point.postalCode", "Must be 3–12 letters or digits.");
            }
        }

        if (l.Viewport is { } v)
        {
            if (v.South is not (>= -90 and <= 90) || v.North is not (>= -90 and <= 90) || v.West is not (>= -180 and <= 180) || v.East is not (>= -180 and <= 180))
            {
                add("location.viewport", "south, west, north and east are required and must be valid coordinates.");
            }
            else if (v.South >= v.North || v.West >= v.East)
            {
                add("location.viewport", "south must be below north and west left of east.");
            }
            else if (v.North - v.South > o.MaxViewportSpanDegrees || v.East - v.West > o.MaxViewportSpanDegrees)
            {
                add("location.viewport", $"At most {o.MaxViewportSpanDegrees} degrees across: zoom in.");
            }
            else if (v.North - v.South < o.MinViewportSpanDegrees || v.East - v.West < o.MinViewportSpanDegrees)
            {
                add("location.viewport", $"At least {o.MinViewportSpanDegrees} degrees across: zoom out.");
            }
        }
    }

    private static bool IsPostalCode(string value) =>
        NormalizePostalCode(value).Length is >= 3 and <= 12 && value.All(c => char.IsAsciiLetterOrDigit(c) || c == ' ');

    /// <summary>The stored form of a postal code: no spaces, upper case.</summary>
    public static string NormalizePostalCode(string postalCode) =>
        string.Concat((postalCode ?? string.Empty).Where(c => c != ' ')).ToUpperInvariant();

    /// <summary>
    /// The canonical form used for querying and for the cursor's filter hash: defaults applied, lists de-duplicated and
    /// sorted, empty lists and blank keywords removed (G-1). Call only on a valid filter.
    /// </summary>
    public static SearchFilter Normalize(SearchFilter filter, SearchOptions options)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(options);
        var keywords = filter.Keywords?.Trim();
        return filter with
        {
            // Scale is not meaning: 700 and 700.00 must give the same cursor hash.
            Price = filter.Price is { } price ? price with { Min = Scale(price.Min), Max = Scale(price.Max) } : null,
            MaxDeposit = Scale(filter.MaxDeposit),
            MaxMoveInTotal = Scale(filter.MaxMoveInTotal),
            FilterVersion = SupportedFilterVersion,
            Country = filter.Country ?? options.DefaultCountryCode,
            RoomTypes = Strings(filter.RoomTypes),
            Arrangements = Strings(filter.Arrangements),
            PropertyTypes = Strings(filter.PropertyTypes),
            BathroomTypes = Strings(filter.BathroomTypes),
            Furnishing = Strings(filter.Furnishing),
            BedTypes = Strings(filter.BedTypes),
            Cooking = Strings(filter.Cooking),
            Smoking = Strings(filter.Smoking),
            Visitors = Strings(filter.Visitors),
            Pets = Strings(filter.Pets),
            AdvertiserTypes = Strings(filter.AdvertiserTypes),
            RequiredAmenities = filter.RequiredAmenities is { Count: > 0 } ids ? ids.Distinct().Order().ToArray() : null,
            NoDeposit = filter.NoDeposit == true ? true : null,
            NoAgentFee = filter.NoAgentFee == true ? true : null,
            UtilitiesIncluded = filter.UtilitiesIncluded == true ? true : null,
            ContactVerified = filter.ContactVerified == true ? true : null,
            CouplesWelcome = filter.CouplesWelcome == true ? true : null,
            HasPhotos = filter.HasPhotos == true ? true : null,
            ExcludeViewed = null,
            Keywords = string.IsNullOrEmpty(keywords) ? null : keywords,
            Availability = filter.Availability is { MoveIn: null, LeaseMonths: null } ? null : filter.Availability,
            Sort = filter.Sort ?? SearchValues.BestMatch,
            Location = filter.Location is { } l ? NormalizeLocation(l, options.Location) : null,
        };

        static LocationFilter NormalizeLocation(LocationFilter l, LocationSearchOptions o)
        {
            var stations = l.Stations is { Count: > 0 } s ? s.Distinct().Order().ToArray() : null;
            var lines = l.Lines is { Count: > 0 } codes ? codes.Select(c => c.ToUpperInvariant()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() : null;
            return l with
            {
                Stations = stations,
                Lines = lines,
                MaxDistanceM = stations is null && lines is null ? null : l.MaxDistanceM ?? o.DefaultStationDistanceMeters,
                Areas = l.Areas is { Count: > 0 } a ? a.Distinct().Order().ToArray() : null,
                PostalCode = l.PostalCode is { } p ? NormalizePostalCode(p) : null,
                Point = l.Point is { PostalCode: { } name } point ? point with { PostalCode = NormalizePostalCode(name) } : l.Point,
            };
        }

        static decimal? Scale(decimal? value) => value is { } v ? v / 1.000000000000000000000000000000000m : null;

        static string[]? Strings(IReadOnlyList<string>? values) =>
            values is { Count: > 0 } ? values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() : null;
    }

    /// <summary>Hash of a normalised filter; a cursor is valid only with the filter it was issued for (§6).</summary>
    public static string Hash(SearchFilter normalized)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(normalized, SearchJson.Options);
        return Convert.ToBase64String(SHA256.HashData(json).AsSpan(0, 16));
    }

}
