using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;
using ShweEain.Location.Application;
using ShweEain.Reference.Application;

namespace ShweEain.Listing.Infrastructure;

/// <summary>Adapter over the Location module API (BOUNDED_CONTEXTS.md §4: module API, no table access).</summary>
internal sealed class LocationDirectory(LocationService location) : ILocationDirectory
{
    public async Task<CountryInfo?> FindCountryAsync(string countryCode, CancellationToken cancellationToken)
    {
        var country = await location.GetCountryAsync(countryCode, cancellationToken).ConfigureAwait(false);
        return country is null ? null : new CountryInfo(country.Code, country.CurrencyCode, country.TimeZoneId);
    }

    public async Task<PostalAddressInfo?> FindPostalAddressAsync(string countryCode, string postalCode, CancellationToken cancellationToken)
    {
        var result = await location.LookupPostalCodeAsync(countryCode, postalCode, cancellationToken).ConfigureAwait(false);
        if (result.Outcome == PostalLookupOutcome.Unavailable)
        {
            throw new ListingDomainException("listing.address_service_unavailable", "The address search is not available at the moment. Try again later.");
        }

        return result is { Outcome: PostalLookupOutcome.Found, Address: { } a }
            ? new PostalAddressInfo(a.PostalCode, a.Block, a.Street, a.Building, a.Location.Latitude, a.Location.Longitude)
            : null;
    }

    public async Task<TownName?> FindTownAsync(string countryCode, string postalCode, CancellationToken cancellationToken) =>
        await location.FindTownAsync(countryCode, postalCode, cancellationToken).ConfigureAwait(false) is { } town ? new TownName(town.Name.My, town.Name.En, town.AreaId) : null;
}

/// <summary>Adapter over the Reference module API (cached in-process by that module).</summary>
internal sealed class ListingReferenceData(IReferenceData reference) : IListingReferenceData
{
    public async Task<ApplicableRules> FindRulesAsync(Property home, DateOnly onDate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(home);

        // An unknown flat type only matches rules that apply to every flat type.
        var flatType = home.FlatType is Domain.FlatType.Unknown or Domain.FlatType.NotApplicable ? null : WireText.Of(home.FlatType);
        var propertyType = WireText.Of(home.PropertyType);
        var area = home.FloorAreaSqm.AsNullable();

        var occupancy = await reference.FindRuleAsync(new RuleQuery(home.CountryCode, RegulatoryRuleKind.MaxOccupancy, propertyType, flatType, area, onDate), cancellationToken).ConfigureAwait(false);
        var lease = await reference.FindRuleAsync(new RuleQuery(home.CountryCode, RegulatoryRuleKind.MinLeaseMonths, propertyType, flatType, area, onDate), cancellationToken).ConfigureAwait(false);
        return new ApplicableRules(Known.From(occupancy?.Value), Known.From(lease?.Value));
    }

    public async Task<IReadOnlySet<int>> ActiveAmenityIdsAsync(CancellationToken cancellationToken)
    {
        var amenities = await reference.GetAmenitiesAsync(cancellationToken).ConfigureAwait(false);
        return amenities.Values.Where(a => a.IsActive).Select(a => a.Id).ToHashSet();
    }
}
