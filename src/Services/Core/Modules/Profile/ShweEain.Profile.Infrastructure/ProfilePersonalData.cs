using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Profile.Infrastructure.Persistence;

namespace ShweEain.Profile.Infrastructure;

internal sealed class ProfilePersonalData(ProfileDbContext db) : IPersonalDataSource
{
    public async Task<IReadOnlyList<PersonalDataSection>> ReadAsync(PersonalDataRequest request, CancellationToken cancellationToken) =>
    [
        await db.ReadPersonalDataAsync("profile", $"""
            SELECT jsonb_build_object('displayName', display_name, 'language', language, 'appearance', appearance,
              'notifySavedSearchAlerts', notify_saved_search_alerts, 'notifyMessages', notify_messages, 'notifyListingReminders', notify_listing_reminders,
              'marketingConsentAt', marketing_consent_at, 'termsVersion', terms_version, 'termsAcceptedAt', terms_accepted_at, 'deletionRequestedAt', deletion_requested_at, 'deletionScheduledFor', deletion_scheduled_for,
              'createdAt', created_at, 'updatedAt', updated_at)::text AS "Value"
            FROM profile.user_profile WHERE user_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
        await db.ReadPersonalDataAsync("advertiser", $"""
            SELECT jsonb_build_object('type', a.advertiser_type, 'ceaNumber', a.cea_number, 'declarationsVersion', a.declarations_version,
              'declarationsAcceptedAt', a.declarations_accepted_at, 'emailVerifiedAt', a.email_verified_at, 'createdAt', a.created_at, 'updatedAt', a.updated_at,
              'acceptedDeclarations', (SELECT COALESCE(jsonb_agg(jsonb_build_object('version', d.version, 'acceptedAt', d.accepted_at) ORDER BY d.accepted_at), '[]') FROM profile.declaration_acceptance d WHERE d.user_id = a.user_id))::text AS "Value"
            FROM profile.advertiser_profile a WHERE a.user_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
        await db.ReadPersonalDataAsync("contacts", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('kind', kind, 'value', value, 'showOnListings', show_on_listings, 'verifiedAt', verified_at, 'createdAt', created_at) ORDER BY created_at), '[]')::text AS "Value"
            FROM profile.contact_channel WHERE user_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
        await db.ReadPersonalDataAsync("blocks", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('fromListingId', source_listing_id, 'blockedAt', created_at) ORDER BY created_at), '[]')::text AS "Value"
            FROM profile.user_block WHERE user_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
    ];
}
