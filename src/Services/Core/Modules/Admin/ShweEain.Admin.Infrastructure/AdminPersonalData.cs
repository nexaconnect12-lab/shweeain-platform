using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Admin.Infrastructure.Persistence;

namespace ShweEain.Admin.Infrastructure;

internal sealed class AdminPersonalData(AdminDbContext db) : IPersonalDataSource
{
    public async Task<IReadOnlyList<PersonalDataSection>> ReadAsync(PersonalDataRequest request, CancellationToken cancellationToken) =>
    [
        await db.ReadPersonalDataAsync("adReports", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('aboutKind', subject_kind, 'aboutId', subject_id, 'reason', reason, 'details', details, 'createdAt', created_at) ORDER BY created_at), '[]')::text AS "Value"
            FROM admin.user_report WHERE reporter_id = {request.UserId} AND subject_kind <> 'conversation'
            """, cancellationToken).ConfigureAwait(false),
        await db.ReadPersonalDataAsync("appeals", $"""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('aboutKind', subject_kind, 'aboutId', subject_id, 'decisionAt', decision_at, 'decisionReason', decision_reason, 'explanation', explanation, 'createdAt', created_at, 'status', status, 'closedAt', closed_at) ORDER BY created_at), '[]')::text AS "Value"
            FROM admin.appeal WHERE user_id = {request.UserId}
            """, cancellationToken).ConfigureAwait(false),
    ];
}
