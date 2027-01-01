using System.Security.Cryptography;
using System.Text;

namespace ShweEain.Listing.Domain;

public enum Arrangement
{
    WholeRoom = 0,
    SharedRoom = 1,
    BedSpace = 2,
    EntireProperty = 3,
}

public enum PriceBasis
{
    PerPerson = 0,
    PerBed = 1,
    PerRoom = 2,
    PerProperty = 3,
}

/// <summary>Only <see cref="Monthly"/> in the MVP; the field exists so data and API are explicit (DOMAIN_MODEL.md, Price).</summary>
public enum PricePeriod
{
    Monthly = 0,
}

public enum TermsStatus
{
    Unknown = 0,
    Required = 1,
    None = 2,
}

public enum UtilitiesStatus
{
    Unknown = 0,
    Included = 1,
    Separate = 2,
}

/// <summary>Values from SEARCH_FILTER_SPECIFICATION.md §3.5.</summary>
public enum CookingPolicy
{
    Unknown = 0,
    Full = 1,
    Light = 2,
    None = 3,
}

/// <summary>Smoking, visitor and pet rules (SEARCH_FILTER_SPECIFICATION.md §3.5).</summary>
public enum HouseRulePolicy
{
    Unknown = 0,
    Allowed = 1,
    Restricted = 2,
    NotAllowed = 3,
}

/// <summary>Whom the offer is for, as the advertiser states it; <see cref="Unknown"/> is shown as nothing, never as "both".</summary>
public enum OfferGender
{
    Unknown = 0,
    Male = 1,
    Female = 2,
    Both = 3,
}

/// <summary>When the air-con may be used. A room without one leaves it open and has no "aircon" amenity.</summary>
public enum AirconUse
{
    Unknown = 0,
    AnyTime = 1,
    LimitedHours = 2,
}

/// <summary>Roughly how high the home is. The exact floor is part of the unit number, which is not public.</summary>
public enum FloorLevel
{
    Unknown = 0,
    Low = 1,
    Middle = 2,
    High = 3,
}

/// <summary>A monthly price with its basis (never a bare number).</summary>
public sealed record Price
{
    private Price(Money money, PriceBasis basis, PricePeriod period)
    {
        Money = money;
        Basis = basis;
        Period = period;
    }

    public Money Money { get; }

    public PriceBasis Basis { get; }

    public PricePeriod Period { get; }

    public static Price Create(Money money, PriceBasis basis, PricePeriod period)
    {
        if (!Enum.IsDefined(basis) || !Enum.IsDefined(period))
        {
            throw new ListingDomainException("listing.price_basis_invalid", "Unknown price basis or period.");
        }

        if (money.Amount <= 0)
        {
            throw new ListingDomainException("listing.price_invalid", "The price must be more than zero.");
        }

        return new Price(money, basis, period);
    }
}

/// <summary>Deposit: required (amount and/or months), none, or unknown.</summary>
public sealed record DepositTerms(TermsStatus Status, decimal? Amount, decimal? Months)
{
    public static readonly DepositTerms Unknown = new(TermsStatus.Unknown, null, null);

    public static readonly DepositTerms NoDeposit = new(TermsStatus.None, null, null);

    public static DepositTerms Required(decimal? amount, decimal? months) => new(TermsStatus.Required, amount, months);

    internal void Validate()
    {
        if (!Enum.IsDefined(Status))
        {
            throw new ListingDomainException("listing.deposit_invalid", "Unknown deposit status.");
        }

        var valid = Status switch
        {
            TermsStatus.Required => (Amount is not null || Months is not null)
                && Amount is null or (> 0 and <= Money.MaxAmount) && (Amount is null || decimal.Round(Amount.Value, 2) == Amount)
                && Months is null or (>= 0.5m and <= 24m) && (Months is null || Months.Value * 2 == decimal.Truncate(Months.Value * 2)),
            _ => Amount is null && Months is null,
        };

        if (!valid)
        {
            throw new ListingDomainException("listing.deposit_invalid", "A required deposit has an amount (2 decimals) and/or 0.5–24 months in half-month steps; otherwise neither.");
        }
    }
}

/// <summary>Agent fee: required with an amount, none, or unknown.</summary>
public sealed record AgentFeeTerms(TermsStatus Status, decimal? Amount)
{
    public static readonly AgentFeeTerms Unknown = new(TermsStatus.Unknown, null);

    public static readonly AgentFeeTerms NoFee = new(TermsStatus.None, null);

    internal void Validate()
    {
        var valid = Enum.IsDefined(Status) && Status switch
        {
            TermsStatus.Required => Amount is > 0 and <= Money.MaxAmount && decimal.Round(Amount.Value, 2) == Amount,
            _ => Amount is null,
        };

        if (!valid)
        {
            throw new ListingDomainException("listing.agent_fee_invalid", "A required agent fee has a positive amount (2 decimals); otherwise no amount.");
        }
    }
}

/// <summary>Utilities: included, separate (optional estimated monthly amount), or unknown.</summary>
public sealed record UtilitiesTerms(UtilitiesStatus Status, decimal? Amount)
{
    public static readonly UtilitiesTerms Unknown = new(UtilitiesStatus.Unknown, null);

    internal void Validate()
    {
        var valid = Enum.IsDefined(Status) && Status switch
        {
            UtilitiesStatus.Separate => Amount is null or (>= 0 and <= Money.MaxAmount) && (Amount is null || decimal.Round(Amount.Value, 2) == Amount),
            _ => Amount is null,
        };

        if (!valid)
        {
            throw new ListingDomainException("listing.utilities_invalid", "Only separate utilities may carry an amount (2 decimals).");
        }
    }
}

/// <summary>Occupancy of the offer (DOMAIN_MODEL.md, Occupancy). For bed spaces: beds in total and beds taken.</summary>
public sealed record Occupancy(Known<int> Max, Known<int> Current)
{
    /// <summary>Unknown unless both values are known.</summary>
    public Known<int> Available => Max.IsKnown && Current.IsKnown ? Known.Of(Max.Value - Current.Value) : default;

    internal void Validate()
    {
        if ((Max.IsKnown && Max.Value is < 1 or > Property.MaxOccupantsValue)
            || (Current.IsKnown && Current.Value is < 0 or > Property.MaxOccupantsValue)
            || (Max.IsKnown && Current.IsKnown && Current.Value > Max.Value))
        {
            throw new ListingDomainException("listing.occupancy_invalid", $"Occupancy: maximum 1–{Property.MaxOccupantsValue}, current from 0 up to the maximum.");
        }
    }
}

/// <summary>Availability date and lease length in months (unknown lengths are allowed, SEARCH_FILTER_SPECIFICATION §3.6).</summary>
public sealed record LeaseTerms(DateOnly AvailableFrom, Known<int> MinMonths, Known<int> MaxMonths)
{
    public const int MaxLeaseMonths = 120;

    internal void Validate()
    {
        if ((MinMonths.IsKnown && MinMonths.Value is < 1 or > MaxLeaseMonths)
            || (MaxMonths.IsKnown && MaxMonths.Value is < 1 or > MaxLeaseMonths)
            || (MinMonths.IsKnown && MaxMonths.IsKnown && MinMonths.Value > MaxMonths.Value))
        {
            throw new ListingDomainException("listing.lease_invalid", $"Lease months are 1–{MaxLeaseMonths}, with the minimum not above the maximum.");
        }
    }
}

/// <param name="Couples">Whether a couple may take the offer.</param>
public sealed record HouseRules(
    CookingPolicy Cooking,
    HouseRulePolicy Smoking,
    HouseRulePolicy Visitors,
    HouseRulePolicy Pets,
    OfferGender ForGender = OfferGender.Unknown,
    YesNoUnknown Couples = YesNoUnknown.Unknown,
    AirconUse Aircon = AirconUse.Unknown)
{
    public static readonly HouseRules Unknown = new(CookingPolicy.Unknown, HouseRulePolicy.Unknown, HouseRulePolicy.Unknown, HouseRulePolicy.Unknown);

    internal void Validate()
    {
        if (!Enum.IsDefined(Cooking) || !Enum.IsDefined(Smoking) || !Enum.IsDefined(Visitors) || !Enum.IsDefined(Pets) || !Enum.IsDefined(ForGender)
            || !Enum.IsDefined(Couples) || !Enum.IsDefined(Aircon))
        {
            throw new ListingDomainException("listing.house_rules_invalid", "Unknown house rule value.");
        }
    }
}

/// <summary>Everything an advertiser states about the offer, validated together.</summary>
public sealed record OfferTerms(
    Arrangement Arrangement,
    IReadOnlyList<Guid> RoomIds,
    Price Price,
    DepositTerms Deposit,
    AgentFeeTerms AgentFee,
    UtilitiesTerms Utilities,
    Occupancy Occupancy,
    LeaseTerms Lease,
    HouseRules Rules,
    IReadOnlyList<int> AmenityIds,
    FloorLevel Floor = FloorLevel.Unknown)
{
    public const int MaxAmenities = 50;

    /// <summary>Checks the terms against the property they are offered in.</summary>
    internal void Validate(Property property)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(Price);
        if (!Enum.IsDefined(Arrangement))
        {
            throw new ListingDomainException("listing.arrangement_invalid", "Unknown arrangement.");
        }

        Deposit.Validate();
        AgentFee.Validate();
        Utilities.Validate();
        Occupancy.Validate();
        Lease.Validate();
        Rules.Validate();
        if (!Enum.IsDefined(Floor))
        {
            throw new ListingDomainException("listing.floor_level_invalid", "Unknown floor level.");
        }

        // DOMAIN_MODEL.md, Price: per_bed only with bed spaces; per_property only for an entire property.
        if (Price.Basis == PriceBasis.PerBed && Arrangement != Arrangement.BedSpace)
        {
            throw new ListingDomainException("listing.price_basis_invalid", "A per-bed price is only for bed spaces.");
        }

        if (Price.Basis == PriceBasis.PerProperty && Arrangement != Arrangement.EntireProperty)
        {
            throw new ListingDomainException("listing.price_basis_invalid", "A per-property price is only for an entire property.");
        }

        var rooms = RoomIds.Distinct().ToList();
        if (rooms.Count != RoomIds.Count || rooms.Count == 0)
        {
            throw new ListingDomainException("listing.rooms_required", "An offer covers at least one room, each once.");
        }

        foreach (var roomId in rooms)
        {
            property.RequireRoom(roomId);
        }

        if (Arrangement == Arrangement.EntireProperty ? rooms.Count != property.Rooms.Count : rooms.Count != 1)
        {
            throw new ListingDomainException("listing.rooms_arrangement_mismatch", "A room, shared-room or bed-space offer covers exactly one room; an entire-property offer covers every room.");
        }

        // The offer cannot promise more places than its rooms hold, when both are known.
        var coveredRooms = property.Rooms.Where(r => rooms.Contains(r.Id)).ToList();
        if (Occupancy.Max.IsKnown && coveredRooms.All(r => r.MaxOccupancy.IsKnown)
            && Occupancy.Max.Value > coveredRooms.Sum(r => r.MaxOccupancy.Value))
        {
            throw new ListingDomainException("listing.occupancy_exceeds_rooms", "The offer's maximum occupancy is more than its rooms hold.");
        }

        if (AmenityIds.Count > MaxAmenities || AmenityIds.Distinct().Count() != AmenityIds.Count || AmenityIds.Any(id => id <= 0))
        {
            throw new ListingDomainException("listing.amenities_invalid", $"Up to {MaxAmenities} distinct amenity IDs.");
        }
    }

    /// <summary>
    /// INV-02 offer identity: <c>hash(property_id, sorted room_ids, arrangement)</c>, as lower-case SHA-256 hex. Bed
    /// spaces in one room are one offer.
    /// </summary>
    public static string OfferKey(Guid propertyId, IEnumerable<Guid> roomIds, Arrangement arrangement)
    {
        var rooms = string.Join(",", roomIds.Select(r => r.ToString("N")).Order(StringComparer.Ordinal));
        var text = $"{propertyId:N}|{rooms}|{WireText.Of(arrangement)}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}

/// <summary>The rental offer of a listing (an entity inside the Listing aggregate).</summary>
public sealed class RentalOffer
{
    private List<Guid> _roomIds = [];
    private List<int> _amenityIds = [];

    private RentalOffer()
    {
        Currency = string.Empty;
    }

    public Guid ListingId { get; private set; }

    public Arrangement Arrangement { get; private set; }

    public IReadOnlyList<Guid> RoomIds => _roomIds;

    public Price Price => Domain.Price.Create(Money.Create(PriceAmount, Currency), PriceBasis, PricePeriod);

    public DepositTerms Deposit => new(DepositStatus, DepositAmount, DepositMonths);

    public AgentFeeTerms AgentFee => new(AgentFeeStatus, AgentFeeAmount);

    public UtilitiesTerms Utilities => new(UtilitiesStatus, UtilitiesAmount);

    public Occupancy Occupancy => new(Known.From(MaxOccupancy), Known.From(CurrentOccupants));

    public LeaseTerms Lease => new(AvailableFrom, Known.From(MinLeaseMonths), Known.From(MaxLeaseMonths));

    public HouseRules Rules => new(CookingPolicy, SmokingPolicy, VisitorPolicy, PetPolicy, ForGender, Couples, Aircon);

    public IReadOnlyList<int> AmenityIds => _amenityIds;

    public FloorLevel Floor { get; private set; }

    // Stored values (one column each); the properties above rebuild the value objects.
    internal decimal PriceAmount { get; private set; }

    internal string Currency { get; private set; }

    internal PriceBasis PriceBasis { get; private set; }

    internal PricePeriod PricePeriod { get; private set; }

    internal TermsStatus DepositStatus { get; private set; }

    internal decimal? DepositAmount { get; private set; }

    internal decimal? DepositMonths { get; private set; }

    internal TermsStatus AgentFeeStatus { get; private set; }

    internal decimal? AgentFeeAmount { get; private set; }

    internal UtilitiesStatus UtilitiesStatus { get; private set; }

    internal decimal? UtilitiesAmount { get; private set; }

    internal int? MaxOccupancy { get; private set; }

    internal int? CurrentOccupants { get; private set; }

    internal DateOnly AvailableFrom { get; private set; }

    internal int? MinLeaseMonths { get; private set; }

    internal int? MaxLeaseMonths { get; private set; }

    internal CookingPolicy CookingPolicy { get; private set; }

    internal HouseRulePolicy SmokingPolicy { get; private set; }

    internal HouseRulePolicy VisitorPolicy { get; private set; }

    internal HouseRulePolicy PetPolicy { get; private set; }

    internal OfferGender ForGender { get; private set; }

    internal YesNoUnknown Couples { get; private set; }

    internal AirconUse Aircon { get; private set; }

    internal static RentalOffer Create(Guid listingId, OfferTerms terms)
    {
        var offer = new RentalOffer { ListingId = listingId };
        offer.Apply(terms);
        return offer;
    }

    internal void Apply(OfferTerms terms)
    {
        Arrangement = terms.Arrangement;
        _roomIds = [.. terms.RoomIds.Order()];
        PriceAmount = terms.Price.Money.Amount;
        Currency = terms.Price.Money.Currency;
        PriceBasis = terms.Price.Basis;
        PricePeriod = terms.Price.Period;
        (DepositStatus, DepositAmount, DepositMonths) = (terms.Deposit.Status, terms.Deposit.Amount, terms.Deposit.Months);
        (AgentFeeStatus, AgentFeeAmount) = (terms.AgentFee.Status, terms.AgentFee.Amount);
        (UtilitiesStatus, UtilitiesAmount) = (terms.Utilities.Status, terms.Utilities.Amount);
        (MaxOccupancy, CurrentOccupants) = (terms.Occupancy.Max.AsNullable(), terms.Occupancy.Current.AsNullable());
        (AvailableFrom, MinLeaseMonths, MaxLeaseMonths) = (terms.Lease.AvailableFrom, terms.Lease.MinMonths.AsNullable(), terms.Lease.MaxMonths.AsNullable());
        (CookingPolicy, SmokingPolicy, VisitorPolicy, PetPolicy) = (terms.Rules.Cooking, terms.Rules.Smoking, terms.Rules.Visitors, terms.Rules.Pets);
        (ForGender, Couples, Aircon) = (terms.Rules.ForGender, terms.Rules.Couples, terms.Rules.Aircon);
        Floor = terms.Floor;
        _amenityIds = [.. terms.AmenityIds.Order()];
    }

    public OfferTerms ToTerms() =>
        new(Arrangement, RoomIds, Price, Deposit, AgentFee, Utilities, Occupancy, Lease, Rules, AmenityIds, Floor);
}

/// <summary>snake_case wire values of enums (the same text as the database and the API).</summary>
public static class WireText
{
    public static string Of<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        var name = value.ToString();
        var builder = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsUpper(name[i]) && i > 0)
            {
                builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(name[i]));
        }

        return builder.ToString();
    }
}
