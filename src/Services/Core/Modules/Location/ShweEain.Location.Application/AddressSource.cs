using ShweEain.Location.Domain;

namespace ShweEain.Location.Application;

public enum AddressSourceStatus
{
    Found,
    NotFound,

    /// <summary>The source did not answer or refused. The postal code may still exist, so this is never reported as unknown.</summary>
    Unavailable,
}

/// <summary>Who needs the address. People searching may use only a part of the day's limit, so posting ads always goes on (K-156).</summary>
public enum AddressPurpose
{
    Posting,
    Searching,
}

public sealed record AddressSourceResult(AddressSourceStatus Status, PostalAddress? Address = null);

/// <summary>
/// Looks up a postal code outside the master data and keeps the address, so each is asked for once
/// (docs/compliance/LOCATION_DATA_SOURCES.md). Only called for a code that is valid for the country and not stored yet.
/// </summary>
public interface IAddressSource
{
    Task<AddressSourceResult> FindAsync(Country country, string postalCode, AddressPurpose purpose, CancellationToken cancellationToken);
}
