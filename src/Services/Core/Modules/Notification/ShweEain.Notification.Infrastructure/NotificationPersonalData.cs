using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Notification.Infrastructure.Persistence;

namespace ShweEain.Notification.Infrastructure;

internal sealed class NotificationPersonalData(NotificationDbContext db) : IPersonalDataSource
{
    public async Task<IReadOnlyList<PersonalDataSection>> ReadAsync(PersonalDataRequest request, CancellationToken cancellationToken) =>
    [
        await db.ReadPersonalDataAsync("notifications", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('kind', kind, 'data', data::jsonb, 'createdAt', created_at, 'readAt', read_at) ORDER BY created_at), '[]')::text AS "Value"
            FROM notification.notification WHERE user_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
        await db.ReadPersonalDataAsync("notificationSettings", $"""
            SELECT jsonb_build_object('pushEnabled', p.push_enabled, 'savedSearchAlerts', p.saved_search_alerts, 'wantedAlerts', p.wanted_alerts, 'expiryReminders', p.expiry_reminders, 'messages', p.messages, 'messageText', p.message_text, 'updatedAt', p.updated_at)::text AS "Value"
            FROM notification.preference p WHERE p.user_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
        await db.ReadPersonalDataAsync("devices", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('platform', platform, 'language', language, 'registeredAt', created_at, 'lastSeenAt', last_seen_at) ORDER BY created_at), '[]')::text AS "Value"
            FROM notification.device WHERE user_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
    ];
}
