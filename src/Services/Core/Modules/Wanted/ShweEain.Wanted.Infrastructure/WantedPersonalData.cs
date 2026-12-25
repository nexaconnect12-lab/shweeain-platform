using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Wanted.Infrastructure.Persistence;

namespace ShweEain.Wanted.Infrastructure;

internal sealed class WantedPersonalData(WantedDbContext db) : IPersonalDataSource
{
    public async Task<IReadOnlyList<PersonalDataSection>> ReadAsync(PersonalDataRequest request, CancellationToken cancellationToken) =>
    [
        await db.ReadPersonalDataAsync("roomRequests", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('id', w.id, 'kind', w.kind, 'state', w.state, 'linkedListingId', w.linked_listing_id, 'countryCode', w.country_code, 'descriptionMy', w.description_my, 'descriptionEn', w.description_en, 'createdAt', w.created_at, 'updatedAt', w.updated_at, 'publishedAt', w.published_at, 'expiresAt', w.expires_at, 'repostedAt', w.reposted_at, 'foundAt', w.found_at, 'removedAt', w.removed_at, 'stationIds', w.station_ids, 'lineCodes', w.line_codes, 'areaIds', w.area_ids, 'maxDistanceM', w.max_distance_m, 'budgetMax', w.budget_max, 'budgetCurrency', w.budget_currency, 'budgetBasis', w.budget_basis, 'maxDeposit', w.max_deposit, 'roomTypes', w.room_types, 'arrangements', w.arrangements, 'propertyTypes', w.property_types, 'cooking', w.cooking, 'groupSize', w.group_size, 'maxSharing', w.max_sharing, 'moveIn', w.move_in, 'flexibleDays', w.flexible_days, 'leaseMonths', w.lease_months, 'preferredAmenityIds', w.preferred_amenity_ids, 'aboutMe', w.about_me, 'lookingFor', w.looking_for, 'contactChannels', w.contact_channels) ORDER BY w.created_at), '[]')::text AS "Value"
            FROM wanted.wanted_ad w WHERE w.owner_id = {request.UserId} AND w.deleted_at IS NULL
              AND NOT (w.state IN ('found', 'expired', 'archived', 'rejected', 'removed') AND w.updated_at <= {request.EndedAdsSince})
            """, cancellationToken).ConfigureAwait(false),
    ];
}
