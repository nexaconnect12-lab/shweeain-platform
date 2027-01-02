using Microsoft.EntityFrameworkCore;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.Admin.Infrastructure.Persistence;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;

namespace ShweEain.Admin.Infrastructure;

/// <summary>
/// Cases, reports and suspensions cannot be deleted by the runtime role; the functions of migration
/// <c>AdminRetention</c> (owner rights) erase only closed ones dated a year ago or more. That guards against mistakes and
/// bad configuration, not against a compromised Core.Api, which can also change those dates (K-161, T-98).
/// </summary>
internal sealed class AdminRetentionStore(AdminDbContext db) : IAdminRetention
{
    public async Task<IReadOnlySet<Guid>> SubjectsWithCasesAsync(ReportSubjectKind kind, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken)
    {
        if (subjectIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var reported = await db.Cases.AsNoTracking().Where(c => c.SubjectKind == kind && subjectIds.Contains(c.SubjectId))
            .Select(c => c.SubjectId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var about = await db.Cases.AsNoTracking().Where(c => c.AboutKind == kind && c.AboutId != null && subjectIds.Contains(c.AboutId.Value))
            .Select(c => c.AboutId!.Value).ToListAsync(cancellationToken).ConfigureAwait(false);
        return reported.Concat(about).ToHashSet();
    }

    public Task<bool> HasOpenUrgentCaseAsync(Guid reportedUserId, CancellationToken cancellationToken) =>
        db.Cases.AnyAsync(c => c.ReportedUserId == reportedUserId && c.Status == CaseStatus.Open && c.Priority == 0, cancellationToken);

    public async Task<IReadOnlyList<ExpiredCase>> CasesClosedBeforeAsync(DateTimeOffset before, int limit, CancellationToken cancellationToken)
    {
        var ids = await db.Cases.AsNoTracking().Where(c => c.Status != CaseStatus.Open && c.ClosedAt < before)
            .OrderBy(c => c.ClosedAt).ThenBy(c => c.Id).Select(c => c.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        var sources = await db.Reports.AsNoTracking().Where(r => ids.Contains(r.CaseId) && r.SourceReportId != null)
            .Select(r => new { r.CaseId, SourceReportId = r.SourceReportId!.Value }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var byCase = sources.ToLookup(s => s.CaseId, s => s.SourceReportId);
        return [.. ids.Select(id => new ExpiredCase(id, [.. byCase[id]]))];
    }

    public async Task<int> EraseCasesAsync(IReadOnlyCollection<Guid> caseIds, DateTimeOffset closedBefore, CancellationToken cancellationToken)
    {
        var ids = caseIds.ToArray();
        return (await db.Database.SqlQuery<int>($"SELECT admin.erase_closed_cases({ids}, {closedBefore}) AS \"Value\"").ToListAsync(cancellationToken).ConfigureAwait(false))[0];
    }

    public async Task<int> EraseSuspensionsAsync(DateTimeOffset endedBefore, CancellationToken cancellationToken) =>
        (await db.Database.SqlQuery<int>($"SELECT admin.erase_ended_suspensions({endedBefore}) AS \"Value\"").ToListAsync(cancellationToken).ConfigureAwait(false))[0];

    public async Task<int> EraseAppealsAsync(DateTimeOffset closedBefore, CancellationToken cancellationToken) =>
        (await db.Database.SqlQuery<int>($"SELECT admin.erase_closed_appeals({closedBefore}) AS \"Value\"").ToListAsync(cancellationToken).ConfigureAwait(false))[0];

    public Task<int> EraseBlockedIdentitiesAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.BlockedIdentities.Where(b => b.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

    /// <summary>The screenshot goes with it (foreign key).</summary>
    public Task<int> EraseFeedbackAsync(DateTimeOffset writtenBefore, CancellationToken cancellationToken) =>
        db.Feedback.Where(f => f.CreatedAt < writtenBefore).ExecuteDeleteAsync(cancellationToken);

    public Task<int> EraseAppErrorsAsync(DateTimeOffset lastSeenBefore, CancellationToken cancellationToken) =>
        db.AppErrors.Where(e => e.LastSeen < lastSeenBefore).ExecuteDeleteAsync(cancellationToken);

    public Task BlockIdentityAsync(BlockedIdentity identity, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"""
            INSERT INTO admin.blocked_identity (email_hash, reason, created_at, expires_at)
            VALUES ({identity.EmailHash}, {EnumText.ToText(identity.Reason)}, {identity.CreatedAt}, {identity.ExpiresAt})
            ON CONFLICT (email_hash) DO UPDATE SET reason = EXCLUDED.reason, created_at = EXCLUDED.created_at, expires_at = EXCLUDED.expires_at
            """, cancellationToken);

    public async Task<SuspensionReason?> FindBlockedIdentityAsync(string emailHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        (await db.BlockedIdentities.AsNoTracking().SingleOrDefaultAsync(b => b.EmailHash == emailHash && b.ExpiresAt > now, cancellationToken).ConfigureAwait(false))?.Reason;

    public Task ForgetIdentityAsync(string emailHash, CancellationToken cancellationToken) =>
        db.BlockedIdentities.Where(b => b.EmailHash == emailHash).ExecuteDeleteAsync(cancellationToken);

    public Task<bool> IsScreenedAsync(Guid userId, CancellationToken cancellationToken) =>
        db.ScreenedAccounts.AnyAsync(s => s.UserId == userId, cancellationToken);

    public Task MarkScreenedAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"INSERT INTO admin.screened_account (user_id, screened_at) VALUES ({userId}, {now}) ON CONFLICT DO NOTHING", cancellationToken);

    public async Task CloseAccountAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await db.Suspensions.Where(s => s.UserId == userId && s.LiftedAt == null && s.AccountDeletedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.AccountDeletedAt, now), cancellationToken).ConfigureAwait(false);
        await db.Appeals.Where(a => a.UserId == userId && a.Status == AppealStatus.Open)
            .ExecuteUpdateAsync(u => u.SetProperty(a => a.Status, AppealStatus.Closed).SetProperty(a => a.ClosedAt, now).SetProperty(a => a.ClosedBy, SystemActor.Id), cancellationToken).ConfigureAwait(false);
        await db.Appeals.Where(a => a.UserId == userId)
            .ExecuteUpdateAsync(u => u.SetProperty(a => a.Explanation, (string?)null), cancellationToken).ConfigureAwait(false);
        await db.ScreenedAccounts.Where(s => s.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }
}
