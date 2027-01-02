using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;
using ShweEain.Listing.Infrastructure.Persistence;

namespace ShweEain.Listing.Infrastructure;

internal sealed class ListingPersonalData(ListingDbContext db, IUnitNumberProtector units) : IPersonalDataSource
{
    public async Task<IReadOnlyList<PersonalDataSection>> ReadAsync(PersonalDataRequest request, CancellationToken cancellationToken) =>
    [
        await db.ReadPersonalDataAsync("listings", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('id', l.id, 'state', l.state, 'titleEn', l.title_en, 'titleMy', l.title_my,
              'descriptionEn', l.description_en, 'descriptionMy', l.description_my, 'contactChannels', l.contact_channels, 'photoIds', l.photo_ids,
              'createdAt', l.created_at, 'updatedAt', l.updated_at, 'publishedAt', l.published_at, 'expiresAt', l.expires_at, 'repostedAt', l.reposted_at,
              'availabilityConfirmedAt', l.availability_confirmed_at, 'availabilityAskedAt', l.availability_asked_at, 'removalReason', l.removal_reason,
              'offer', (SELECT jsonb_build_object('arrangement', o.arrangement, 'priceAmount', o.price_amount, 'currency', o.currency, 'priceBasis', o.price_basis, 'pricePeriod', o.price_period, 'depositStatus', o.deposit_status, 'depositAmount', o.deposit_amount, 'depositMonths', o.deposit_months, 'agentFeeStatus', o.agent_fee_status, 'agentFeeAmount', o.agent_fee_amount, 'utilitiesStatus', o.utilities_status, 'utilitiesAmount', o.utilities_amount, 'maxOccupancy', o.max_occupancy, 'currentOccupants', o.current_occupants, 'availableFrom', o.available_from, 'minLeaseMonths', o.min_lease_months, 'maxLeaseMonths', o.max_lease_months, 'cookingPolicy', o.cooking_policy, 'visitorPolicy', o.visitor_policy, 'smokingPolicy', o.smoking_policy, 'petPolicy', o.pet_policy, 'forGender', o.for_gender, 'couples', o.couples, 'aircon', o.aircon, 'floor', o.floor_level, 'roomIds', o.room_ids, 'amenityIds', o.amenity_ids) FROM listing.rental_offer o WHERE o.listing_id = l.id),
              'property', (SELECT jsonb_build_object('id', p.id, 'countryCode', p.country_code, 'propertyType', p.property_type, 'flatType', p.flat_type,
                  'floorAreaSqm', p.floor_area_sqm, 'ownerStaying', p.owner_staying, 'otherOccupants', p.other_occupants, 'postalCode', p.postal_code,
                  'block', p.block, 'street', p.street, 'building', p.building,
                  'rooms', (SELECT COALESCE(jsonb_agg(jsonb_build_object('id', r.id, 'roomType', r.room_type, 'bathroomType', r.bathroom_type, 'bedType', r.bed_type, 'furnishing', r.furnishing, 'maxOccupancy', r.max_occupancy) ORDER BY r.id), '[]') FROM listing.room r WHERE r.property_id = p.id))
                FROM listing.property p WHERE p.id = l.property_id),
              'history', (SELECT COALESCE(jsonb_agg(jsonb_build_object('at', h.at, 'action', h.action, 'stateAfter', h.state_after, 'changes', h.changes) ORDER BY h.seq), '[]') FROM listing.listing_history h WHERE h.listing_id = l.id),
              'reposts', (SELECT COALESCE(jsonb_agg(jsonb_build_object('at', x.reposted_at, 'priceAmount', x.price_amount, 'currency', x.currency, 'priceBasis', x.price_basis, 'availableFrom', x.available_from) ORDER BY x.reposted_at), '[]') FROM listing.listing_repost x WHERE x.listing_id = l.id),
              'publications', (SELECT COALESCE(jsonb_agg(jsonb_build_object('at', b.at, 'kind', b.kind, 'expiresAt', b.expires_at) ORDER BY b.at), '[]') FROM listing.listing_publication b WHERE b.listing_id = l.id)
              ) ORDER BY l.created_at), '[]')::text AS "Value"
            FROM listing.listing l WHERE l.advertiser_id = {request.UserId} AND l.deleted_at IS NULL
              AND NOT (l.state IN ('rented', 'expired', 'archived', 'rejected', 'removed') AND l.updated_at <= {request.EndedAdsSince})
            """, cancellationToken).ConfigureAwait(false),
        await db.ReadPersonalDataAsync("listingDrafts", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('id', id, 'data', data::jsonb, 'photoIds', photo_ids, 'createdAt', created_at, 'updatedAt', updated_at) ORDER BY created_at), '[]')::text AS "Value"
            FROM listing.listing_draft WHERE advertiser_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
        await UnitNumbersAsync(request, cancellationToken).ConfigureAwait(false),
    ];

    private static readonly ListingState[] Ended = [ListingState.Rented, ListingState.Expired, ListingState.Archived, ListingState.Rejected, ListingState.Removed];

    /// <summary>Unit numbers are encrypted in the database (INV-10); only their owner's export shows them.</summary>
    private async Task<PersonalDataSection> UnitNumbersAsync(PersonalDataRequest request, CancellationToken cancellationToken)
    {
        var (userId, endedSince) = request;
        var homes = await db.Properties.AsNoTracking().Where(p => p.AdvertiserId == userId && p.UnitNumberProtected != null
                && db.Listings.Any(l => l.PropertyId == p.Id && l.DeletedAt == null && !(Ended.Contains(l.State) && l.UpdatedAt <= endedSince)))
            .Select(p => new { p.Id, p.UnitNumberProtected }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var drafts = await db.Drafts.AsNoTracking().Where(d => d.AdvertiserId == userId && d.UnitNumberProtected != null)
            .Select(d => new { d.Id, d.UnitNumberProtected }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PersonalDataSection("unitNumbers", JsonSerializer.Serialize(new
        {
            properties = homes.Select(p => new { propertyId = p.Id, unitNumber = units.Unprotect(p.UnitNumberProtected!) }),
            drafts = drafts.Select(d => new { draftId = d.Id, unitNumber = units.Unprotect(d.UnitNumberProtected!) }),
        }));
    }
}
