using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using ShweEain.Location.Application;
using ShweEain.Location.Domain;
using ShweEain.Location.Infrastructure.Persistence;

namespace ShweEain.Location.Infrastructure;

/// <summary>
/// Asks OneMap for a postal code and stores the address with its town, together with the event that tells search about
/// it. Two members asking at once store it once.
/// </summary>
internal sealed partial class OneMapAddressSource(
    OneMapClient client, LocationDbContext db, OneMapOptions options, TimeProvider clock, ILogger<OneMapAddressSource> logger) : IAddressSource
{
    /// <summary>The boundaries are simplified by about 10 metres, so a point just outside belongs to the nearest town.</summary>
    private const double BoundaryToleranceMeters = 100;

    public async Task<AddressSourceResult> FindAsync(Country country, string postalCode, AddressPurpose purpose, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(country);
        if (!options.IsEnabled || country.Code != options.CountryCode)
        {
            return new AddressSourceResult(AddressSourceStatus.NotFound);
        }

        if (!await CountAsync(country, purpose, cancellationToken).ConfigureAwait(false))
        {
            return new AddressSourceResult(AddressSourceStatus.Unavailable);
        }

        var answer = await client.SearchAsync(postalCode, cancellationToken).ConfigureAwait(false);
        if (answer.Address is not { } found)
        {
            return new AddressSourceResult(answer.Status);
        }

        db.ChangeTracker.Clear();
        var areaId = await db.Database.SqlQuery<int?>($"""
            SELECT (SELECT a.id
                    FROM location.area a, (SELECT ST_SetSRID(ST_MakePoint({found.Location.Longitude}, {found.Location.Latitude}), 4326)::geography AS pt) p
                    WHERE a.country_code = {country.Code} AND a.type = 'planning_area' AND ST_DWithin(a.boundary, p.pt, {BoundaryToleranceMeters})
                    ORDER BY ST_Distance(a.boundary, p.pt), a.id
                    LIMIT 1) AS "Value"
            """).SingleAsync(cancellationToken).ConfigureAwait(false);
        var area = areaId is { } id ? await db.Areas.SingleAsync(a => a.Id == id, cancellationToken).ConfigureAwait(false) : null;

        // Imports and portal edits after this one have a higher version, so their data wins in search.
        var version = await db.ImportRuns.MaxAsync(r => (int?)r.Id, cancellationToken).ConfigureAwait(false) ?? 1;
        try
        {
            var address = PostalAddress.Create(country, postalCode, found.Block, found.Street, found.Building, found.Location, area);
            db.PostalAddresses.Add(address);
            db.Outbox.Add(LocationEvents.PostalAddressChanged(address, version, clock.GetUtcNow()));
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new AddressSourceResult(AddressSourceStatus.Found, address);
        }
        catch (LocationDomainException)
        {
            // Not an address we can store, for example a name that is too long.
            return new AddressSourceResult(AddressSourceStatus.NotFound);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            var stored = await db.PostalAddresses.AsNoTracking()
                .SingleAsync(p => p.CountryCode == country.Code && p.PostalCode == postalCode, cancellationToken).ConfigureAwait(false);
            return new AddressSourceResult(AddressSourceStatus.Found, stored);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// Counts one more address asked for today, or false when the day's limit, or the searchers' part of it, is reached.
    /// In the database, so that it holds for every instance and after a restart; check and count are one statement.
    /// </summary>
    private async Task<bool> CountAsync(Country country, AddressPurpose purpose, CancellationToken cancellationToken)
    {
        var searching = purpose == AddressPurpose.Searching ? 1 : 0;
        if (searching == 1 && options.SearchersPerDay == 0)
        {
            return false;
        }

        var today = country.Today(clock);
        var counted = await db.Database.SqlQuery<LookupCount>($"""
            INSERT INTO location.address_lookup_day AS d (country_code, day, asked, day_limit, asked_by_searchers)
            VALUES ({country.Code}, {today}, 1, {options.SearchesPerDay}, {searching})
            ON CONFLICT (country_code, day) DO UPDATE
            SET asked = d.asked + 1, day_limit = EXCLUDED.day_limit, asked_by_searchers = d.asked_by_searchers + EXCLUDED.asked_by_searchers
            WHERE d.asked < EXCLUDED.day_limit AND ({searching} = 0 OR d.asked_by_searchers < {options.SearchersPerDay})
            RETURNING asked AS "Asked", asked_by_searchers AS "BySearchers"
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (counted is [var count])
        {
            if (count.Asked == options.SearchesPerDay)
            {
                LogLimitReached(options.SearchesPerDay);
            }
            else if (searching == 1 && count.BySearchers == options.SearchersPerDay)
            {
                LogSearchersLimitReached(options.SearchersPerDay);
            }
        }

        return counted.Count > 0;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The limit of {Limit} new addresses a day is reached; only stored postal codes are known until tomorrow")]
    private partial void LogLimitReached(int limit);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Searches used their {Limit} new addresses for today; until tomorrow they know only stored postal codes. Posting ads goes on")]
    private partial void LogSearchersLimitReached(int limit);

    private sealed record LookupCount(int Asked, int BySearchers);
}
