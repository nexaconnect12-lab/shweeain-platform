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

        if (filter.Location is not null)
        {
            Add("location", "Location filters (stations, lines, areas, postal code, point, viewport) are not available yet (Phase 08).");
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
        else if (sort == SearchValues.NearestMrt)
        {
            Add("sort", "nearest_mrt needs stations or lines, which are not available yet (Phase 08).");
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
            HasPhotos = filter.HasPhotos == true ? true : null,
            ExcludeViewed = null,
            Keywords = string.IsNullOrEmpty(keywords) ? null : keywords,
            Availability = filter.Availability is { MoveIn: null, LeaseMonths: null } ? null : filter.Availability,
            Sort = filter.Sort ?? SearchValues.BestMatch,
        };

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
