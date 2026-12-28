namespace ShweEain.Listing.Domain;

public enum PropertyType
{
    Hdb = 0,
    Condo = 1,
    Apartment = 2,
    Landed = 3,
    Shophouse = 4,
    Other = 5,
}

/// <summary>HDB flat types. Other property types use <see cref="NotApplicable"/>.</summary>
public enum FlatType
{
    Unknown = 0,
    OneRoom = 1,
    TwoRoom = 2,
    ThreeRoom = 3,
    FourRoom = 4,
    FiveRoom = 5,
    Executive = 6,
    Jumbo = 7,
    NotApplicable = 8,
}

public enum RoomType
{
    Master = 0,
    Common = 1,
    Junior = 2,
    Study = 3,
    Studio = 4,
    Utility = 5,
    Other = 6,
}

public enum BathroomType
{
    Unknown = 0,
    Attached = 1,
    Shared = 2,
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Bed sizes are the domain terms of DOMAIN_MODEL.md §1 (single bed).")]
public enum BedType
{
    Unknown = 0,
    Single = 1,
    SuperSingle = 2,
    Queen = 3,
    King = 4,
    Bunk = 5,
    None = 6,
}

public enum Furnishing
{
    Unknown = 0,
    Full = 1,
    Partial = 2,
    None = 3,
}

/// <summary>The address from the postal lookup. The unit number is not collected before Phase 13 (INV-10, K-30).</summary>
public sealed record PropertyAddress
{
    public const int MaxPartLength = 120;

    private PropertyAddress(string postalCode, string? block, string street, string? building)
    {
        PostalCode = postalCode;
        Block = block;
        Street = street;
        Building = building;
    }

    public string PostalCode { get; }

    public string? Block { get; }

    public string Street { get; }

    public string? Building { get; }

    public static PropertyAddress Create(string? postalCode, string? block, string? street, string? building)
    {
        var code = postalCode?.Trim();
        if (string.IsNullOrEmpty(code) || code.Length > 12)
        {
            throw new ListingDomainException("listing.postal_code_invalid", "A postal code is required.");
        }

        var streetName = Part(street) ?? throw new ListingDomainException("listing.street_required", "A street is required.");
        return new PropertyAddress(code, Part(block), streetName, Part(building));
    }

    private static string? Part(string? value)
    {
        var part = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        return part?.Length > MaxPartLength
            ? throw new ListingDomainException("listing.address_too_long", $"Address parts are limited to {MaxPartLength} characters.")
            : part;
    }
}

/// <summary>The editable facts of a property.</summary>
public sealed record PropertyDetails(
    PropertyType PropertyType,
    FlatType FlatType,
    Known<decimal> FloorAreaSqm,
    YesNoUnknown OwnerStaying,
    Known<int> OtherOccupants);

/// <summary>The editable facts of a room.</summary>
public sealed record RoomDetails(RoomType RoomType, BathroomType BathroomType, BedType BedType, Furnishing Furnishing, Known<int> MaxOccupancy);

/// <summary>
/// Aggregate root: a home and its rooms (DOMAIN_MODEL.md §1). Rooms cannot exist without their property, and
/// occupancy is checked per property (INV-06).
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Property is the ubiquitous-language name of the aggregate (DOMAIN_MODEL.md §1).")]
public sealed class Property : AggregateRoot
{
    public const int MaxRooms = 20;
    public const int MaxOccupantsValue = 50;

    private readonly List<Room> _rooms = [];

    private Property()
    {
        CountryCode = string.Empty;
        Address = null!;
    }

    public Guid Id { get; private set; }

    /// <summary>Keycloak <c>sub</c> of the advertiser (ID only, BOUNDED_CONTEXTS.md §4).</summary>
    public Guid AdvertiserId { get; private set; }

    public string CountryCode { get; private set; }

    public PropertyType PropertyType { get; private set; }

    /// <summary>
    /// The address may be one household's own home (landed house, shophouse), or it is not known to be a building of many
    /// homes (<see cref="PropertyType.Other"/>). Street and building name would then lead to that home (K-33, T-23).
    /// </summary>
    public bool MayBeSingleHome => PropertyType is not (PropertyType.Hdb or PropertyType.Condo or PropertyType.Apartment);

    public FlatType FlatType { get; private set; }

    public Known<decimal> FloorAreaSqm => Known.From(FloorAreaSqmValue);

    public PropertyAddress Address { get; private set; }

    /// <summary>Block or building point from the postal lookup (never the unit).</summary>
    public GeoPoint PublicPoint { get; private set; }

    public YesNoUnknown OwnerStaying { get; private set; }

    /// <summary>People living there who are not advertised, including the owner household (INV-06).</summary>
    public Known<int> OtherOccupants => Known.From(OtherOccupantsValue);

    public IReadOnlyList<Room> Rooms => _rooms;

    /// <summary>
    /// The unit number, encrypted by the application layer (INV-10, FR-LST-12). The domain never sees the plain text and
    /// it is never part of a public projection or event. Null when not given.
    /// </summary>
    public byte[]? UnitNumberProtected { get; private set; }

    internal decimal? FloorAreaSqmValue { get; private set; }

    internal int? OtherOccupantsValue { get; private set; }

    public static Property Create(Guid id, Guid advertiserId, string countryCode, PropertyDetails details, PropertyAddress address, GeoPoint publicPoint, DateTimeOffset now)
    {
        if (id == Guid.Empty || advertiserId == Guid.Empty)
        {
            throw new ListingDomainException("listing.id_required", "Property and advertiser IDs are required.");
        }

        var property = new Property { Id = id, AdvertiserId = advertiserId, CountryCode = ListingCodes.Country(countryCode) };
        property.Apply(details);
        property.Address = address ?? throw new ArgumentNullException(nameof(address));
        property.PublicPoint = publicPoint;
        property.Created(now);
        return property;
    }

    /// <summary>Sets or clears the encrypted unit number.</summary>
    public void SetUnitNumber(byte[]? protectedValue, DateTimeOffset now)
    {
        if (protectedValue is { Length: 0 or > 512 })
        {
            throw new ArgumentException("An encrypted unit number is 1 to 512 bytes.", nameof(protectedValue));
        }

        UnitNumberProtected = protectedValue;
        Touched(now);
    }

    /// <summary>Returns <c>true</c> if anything changed.</summary>
    public bool UpdateDetails(PropertyDetails details, DateTimeOffset now)
    {
        var before = (PropertyType, FlatType, FloorAreaSqmValue, OwnerStaying, OtherOccupantsValue);
        Apply(details);
        var changed = before != (PropertyType, FlatType, FloorAreaSqmValue, OwnerStaying, OtherOccupantsValue);
        if (changed)
        {
            Touched(now);
        }

        return changed;
    }

    /// <summary>A new address (new postal lookup). Returns <c>true</c> if anything changed.</summary>
    public bool Relocate(PropertyAddress address, GeoPoint publicPoint, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (Equals(Address, address) && PublicPoint == publicPoint)
        {
            return false;
        }

        Address = address;
        PublicPoint = publicPoint;
        Touched(now);
        return true;
    }

    public Room AddRoom(Guid roomId, RoomDetails details, DateTimeOffset now)
    {
        if (_rooms.Count >= MaxRooms)
        {
            throw new ListingDomainException("listing.too_many_rooms", $"A property has at most {MaxRooms} rooms.");
        }

        if (roomId == Guid.Empty || _rooms.Any(r => r.Id == roomId))
        {
            throw new ListingDomainException("listing.room_id_invalid", "Each room needs a new, unique ID.");
        }

        var room = Room.Create(roomId, Id, details);
        _rooms.Add(room);
        Touched(now);
        return room;
    }

    public bool UpdateRoom(Guid roomId, RoomDetails details, DateTimeOffset now)
    {
        var changed = RequireRoom(roomId).Apply(details);
        if (changed)
        {
            Touched(now);
        }

        return changed;
    }

    /// <summary>Removes a room. The caller ensures no listing still covers it.</summary>
    public void RemoveRoom(Guid roomId, DateTimeOffset now)
    {
        _rooms.Remove(RequireRoom(roomId));
        Touched(now);
    }

    public Room RequireRoom(Guid roomId) =>
        _rooms.FirstOrDefault(r => r.Id == roomId) ?? throw new ListingDomainException("listing.room_not_found", "The room does not belong to this property.");

    /// <summary>A change that listings of this property must reflect (search snapshots, DOMAIN_EVENTS.md property.updated).</summary>
    private void Touched(DateTimeOffset now)
    {
        Changed(now);

        // A property created in this unit of work has no listings yet, so nothing needs to hear about it.
        var isNew = Version == 1;
        if (!isNew && !DomainEvents.OfType<PropertyUpdated>().Any())
        {
            Raise(new PropertyUpdated(Id, now));
        }
    }

    private void Apply(PropertyDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (!Enum.IsDefined(details.PropertyType) || !Enum.IsDefined(details.FlatType) || !Enum.IsDefined(details.OwnerStaying))
        {
            throw new ListingDomainException("listing.property_value_invalid", "Unknown property type, flat type or owner-staying value.");
        }

        // Flat types describe HDB flats only.
        if ((details.PropertyType == PropertyType.Hdb) == (details.FlatType == FlatType.NotApplicable))
        {
            throw new ListingDomainException("listing.flat_type_invalid", "HDB flats have a flat type (or unknown); other properties use not_applicable.");
        }

        if (details.FloorAreaSqm.IsKnown && details.FloorAreaSqm.Value is <= 0 or > 100_000)
        {
            throw new ListingDomainException("listing.floor_area_invalid", "A known floor area must be positive.");
        }

        if (details.OtherOccupants.IsKnown && details.OtherOccupants.Value is < 0 or > MaxOccupantsValue)
        {
            throw new ListingDomainException("listing.other_occupants_invalid", $"Other occupants must be between 0 and {MaxOccupantsValue}.");
        }

        PropertyType = details.PropertyType;
        FlatType = details.FlatType;
        FloorAreaSqmValue = details.FloorAreaSqm.AsNullable() is { } area ? decimal.Round(area, 2) : null;
        OwnerStaying = details.OwnerStaying;
        OtherOccupantsValue = details.OtherOccupants.AsNullable();
    }
}

/// <summary>A room of a property.</summary>
public sealed class Room
{
    private Room()
    {
    }

    public Guid Id { get; private set; }

    public Guid PropertyId { get; private set; }

    public RoomType RoomType { get; private set; }

    public BathroomType BathroomType { get; private set; }

    public BedType BedType { get; private set; }

    public Furnishing Furnishing { get; private set; }

    public Known<int> MaxOccupancy => Known.From(MaxOccupancyValue);

    internal int? MaxOccupancyValue { get; private set; }

    internal static Room Create(Guid id, Guid propertyId, RoomDetails details)
    {
        var room = new Room { Id = id, PropertyId = propertyId };
        room.Apply(details);
        return room;
    }

    internal bool Apply(RoomDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (!Enum.IsDefined(details.RoomType) || !Enum.IsDefined(details.BathroomType) || !Enum.IsDefined(details.BedType) || !Enum.IsDefined(details.Furnishing))
        {
            throw new ListingDomainException("listing.room_value_invalid", "Unknown room, bathroom, bed or furnishing value.");
        }

        if (details.MaxOccupancy.IsKnown && details.MaxOccupancy.Value is < 1 or > Property.MaxOccupantsValue)
        {
            throw new ListingDomainException("listing.room_occupancy_invalid", $"A room's known maximum occupancy is between 1 and {Property.MaxOccupantsValue}.");
        }

        var before = (RoomType, BathroomType, BedType, Furnishing, MaxOccupancyValue);
        RoomType = details.RoomType;
        BathroomType = details.BathroomType;
        BedType = details.BedType;
        Furnishing = details.Furnishing;
        MaxOccupancyValue = details.MaxOccupancy.AsNullable();
        return before != (RoomType, BathroomType, BedType, Furnishing, MaxOccupancyValue);
    }
}
