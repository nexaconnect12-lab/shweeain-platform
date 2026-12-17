namespace ShweEain.Location.Domain;

/// <summary>
/// Postal code → address and point (DOMAIN_MODEL.md §2 <c>PostalLookup</c>). The real source needs a licence (D-08);
/// development uses synthetic codes only.
/// </summary>
public sealed class PostalAddress
{
    public const int MaxPartLength = 120;

    private PostalAddress()
    {
        CountryCode = string.Empty;
        PostalCode = string.Empty;
        Street = string.Empty;
    }

    public string CountryCode { get; private set; }

    public string PostalCode { get; private set; }

    /// <summary>Block or house number; unknown is <c>null</c>.</summary>
    public string? Block { get; private set; }

    public string Street { get; private set; }

    /// <summary>Building name; <c>null</c> when the address has none.</summary>
    public string? Building { get; private set; }

    public GeoPoint Location { get; private set; }

    /// <summary>Creates an address; the postal code must be valid for <paramref name="country"/>.</summary>
    public static PostalAddress Create(Country country, string postalCode, string? block, string street, string? building, GeoPoint location)
    {
        ArgumentNullException.ThrowIfNull(country);
        var code = country.NormalizePostalCode(postalCode)
            ?? throw new LocationDomainException("location.postal_code_invalid", "The postal code does not match the country's format.");

        var address = new PostalAddress { CountryCode = country.Code, PostalCode = code };
        address.Update(block, street, building, location);
        return address;
    }

    /// <summary>Applies new values. Returns <c>true</c> if anything changed.</summary>
    public bool Update(string? block, string street, string? building, GeoPoint location)
    {
        var normalizedStreet = Part(street) ?? throw new LocationDomainException("location.street_required", "A street is required.");
        var normalizedBlock = Part(block);
        var normalizedBuilding = Part(building);

        var changed = Block != normalizedBlock || Street != normalizedStreet || Building != normalizedBuilding || Location != location;
        Block = normalizedBlock;
        Street = normalizedStreet;
        Building = normalizedBuilding;
        Location = location;
        return changed;
    }

    private static string? Part(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim().Normalize(System.Text.NormalizationForm.FormC);
        return trimmed.Length <= MaxPartLength
            ? trimmed
            : throw new LocationDomainException("location.address_too_long", $"Address parts are limited to {MaxPartLength} characters.");
    }
}
