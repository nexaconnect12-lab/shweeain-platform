using Microsoft.EntityFrameworkCore;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.Admin.Infrastructure.Persistence;

namespace ShweEain.Admin.Infrastructure;

internal sealed class AdminRepository(AdminDbContext db) : IAdminRepository
{
    /// <summary>Advisory lock classes of this module (Messaging uses 1701).</summary>
    private const int KeyLockClass = 1801;
    private const int AuditLockClass = 1802;

    public async Task<ReportCase?> FindOpenCaseAsync(ReportSubjectKind kind, Guid subjectId, Guid reportedUserId, CancellationToken cancellationToken)
    {
        // FOR UPDATE re-checks status = 'open' after waiting for a concurrent close (READ COMMITTED).
        var open = await db.Cases
            .FromSql($"SELECT * FROM admin.report_case WHERE subject_id = {subjectId} AND reported_user_id = {reportedUserId} AND status = 'open' FOR UPDATE")
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return open.FirstOrDefault(c => c.SubjectKind == kind);
    }

    public Task<ReportCase?> FindCaseAsync(Guid caseId, bool lockForUpdate, CancellationToken cancellationToken) =>
        lockForUpdate
            ? db.Cases.FromSql($"SELECT * FROM admin.report_case WHERE id = {caseId} FOR UPDATE").FirstOrDefaultAsync(cancellationToken)
            : db.Cases.AsNoTracking().FirstOrDefaultAsync(c => c.Id == caseId, cancellationToken);

    public async Task<IReadOnlyList<UserReport>> ReportsOfCaseAsync(Guid caseId, CancellationToken cancellationToken) =>
        await db.Reports.AsNoTracking().Where(r => r.CaseId == caseId).OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> HasOpenReportAsync(Guid reporterId, ReportSubjectKind kind, Guid subjectId, CancellationToken cancellationToken) =>
        (from r in db.Reports
         join c in db.Cases on r.CaseId equals c.Id
         where r.ReporterId == reporterId && r.SubjectKind == kind && r.SubjectId == subjectId && c.Status == CaseStatus.Open
         select r.Id).AnyAsync(cancellationToken);

    public Task<bool> SourceReportExistsAsync(Guid sourceReportId, CancellationToken cancellationToken) =>
        db.Reports.AnyAsync(r => r.SourceReportId == sourceReportId, cancellationToken);

    public Task<int> CountContentReportsSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken) =>
        db.Reports.CountAsync(r => r.ReporterId == reporterId && r.SubjectKind != ReportSubjectKind.Conversation && r.CreatedAt > since, cancellationToken);

    public async Task<IReadOnlyList<ReportCase>> ListCasesAsync(CaseStatus status, ReportSubjectKind? kind, CaseCursor? after, int limit, CancellationToken cancellationToken)
    {
        var query = db.Cases.AsNoTracking().Where(c => c.Status == status);
        if (kind is { } k)
        {
            query = query.Where(c => c.SubjectKind == k);
        }

        if (after is not null)
        {
            query = query.Where(c => EF.Functions.GreaterThan(
                ValueTuple.Create(c.Priority, c.OpenedAt, c.Id),
                ValueTuple.Create(after.Priority, after.OpenedAt, after.Id)));
        }

        return await query.OrderBy(c => c.Priority).ThenBy(c => c.OpenedAt).ThenBy(c => c.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<(IReadOnlyDictionary<DateOnly, int> PerDay, IReadOnlyList<ReasonReports> ByReason)> CountReportsAsync(DateTimeOffset start, DateTimeOffset until, string timeZone, CancellationToken cancellationToken)
    {
        var perDay = await db.Database.SqlQuery<DayCount>($"""
            SELECT (created_at AT TIME ZONE {timeZone})::date AS "Day", count(*)::integer AS "Count"
            FROM admin.user_report WHERE created_at >= {start} AND created_at < {until} GROUP BY 1
            """).ToDictionaryAsync(d => d.Day, d => d.Count, cancellationToken).ConfigureAwait(false);
        var byReason = await db.Database.SqlQuery<ReasonReports>($"""
            SELECT reason AS "Reason", count(*)::integer AS "Count"
            FROM admin.user_report WHERE created_at >= {start} AND created_at < {until} GROUP BY reason
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return (perDay, [.. byReason.OrderByDescending(r => r.Count).ThenBy(r => r.Reason, StringComparer.Ordinal)]);
    }

    private sealed record DayCount(DateOnly Day, int Count);

    public async Task<CaseCounts> CountOpenCasesAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var open = db.Cases.Where(c => c.Status == CaseStatus.Open);
        return new CaseCounts(
            await open.CountAsync(cancellationToken).ConfigureAwait(false),
            await open.CountAsync(c => c.Priority == 0, cancellationToken).ConfigureAwait(false),
            await open.CountAsync(c => c.DueAt <= now, cancellationToken).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<ReportCase>> CasesAboutAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
        await db.Cases.AsNoTracking().Where(c => c.ReportedUserId == userId).OrderByDescending(c => c.OpenedAt).ThenByDescending(c => c.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Suspension?> FindActiveSuspensionAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Suspensions.FirstOrDefaultAsync(s => s.UserId == userId && s.LiftedAt == null, cancellationToken);

    public async Task<IReadOnlyList<Suspension>> SuspensionsOfAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Suspensions.AsNoTracking().Where(s => s.UserId == userId).OrderByDescending(s => s.SuspendedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<int> CountActiveSuspensionsAsync(CancellationToken cancellationToken) =>
        db.Suspensions.CountAsync(s => s.LiftedAt == null && s.AccountDeletedAt == null, cancellationToken);

    public async Task LockAsync(Guid key, CancellationToken cancellationToken)
    {
        // A 32-bit digest of the ID: two keys sharing one only wait for each other, which is harmless.
        var bytes = key.ToByteArray();
        var digest = BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({KeyLockClass}, {digest})", cancellationToken).ConfigureAwait(false);
    }

    public async Task LockAuditAsync(CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AuditLockClass}, 0)", cancellationToken).ConfigureAwait(false);

    public Task<AuditEntry?> LastAuditAsync(CancellationToken cancellationToken) =>
        db.Audit.AsNoTracking().OrderByDescending(a => a.Sequence).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<AuditEntry>> AuditPageAsync(long? beforeSequence, Guid? actorId, string? targetId, int limit, CancellationToken cancellationToken)
    {
        var query = db.Audit.AsNoTracking();
        if (beforeSequence is { } before)
        {
            query = query.Where(a => a.Sequence < before);
        }

        if (actorId is { } actor)
        {
            query = query.Where(a => a.ActorId == actor);
        }

        if (targetId is not null)
        {
            query = query.Where(a => a.TargetId == targetId);
        }

        return await query.OrderByDescending(a => a.Sequence).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AuditEntry>> AuditFromAsync(long afterSequence, int limit, CancellationToken cancellationToken) =>
        await db.Audit.AsNoTracking().Where(a => a.Sequence > afterSequence).OrderBy(a => a.Sequence).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<int> ForgetReporterAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Reports.Where(r => r.ReporterId == userId).ExecuteUpdateAsync(u => u.SetProperty(r => r.ReporterId, (Guid?)null), cancellationToken);

    public void Add(ReportCase reportCase) => db.Cases.Add(reportCase);

    public void Add(UserReport report) => db.Reports.Add(report);

    public void Add(Suspension suspension) => db.Suspensions.Add(suspension);

    public void Add(AuditEntry entry) => db.Audit.Add(entry);

    public Task<AdRulesVersion?> LatestAdRulesAsync(CancellationToken cancellationToken) =>
        db.AdRules.AsNoTracking().OrderByDescending(r => r.Id).FirstOrDefaultAsync(cancellationToken);

    public void Add(AdRulesVersion rules) => db.AdRules.Add(rules);

    public Task<AiSettingsVersion?> LatestAiSettingsAsync(CancellationToken cancellationToken) =>
        db.AiSettings.AsNoTracking().OrderByDescending(r => r.Id).FirstOrDefaultAsync(cancellationToken);

    public void Add(AiSettingsVersion settings) => db.AiSettings.Add(settings);
}

internal sealed class AppealRepository(AdminDbContext db) : IAppealRepository
{
    public void Add(Appeal appeal) => db.Appeals.Add(appeal);

    public Task<Appeal?> FindAsync(Guid id, bool lockForUpdate, CancellationToken cancellationToken) =>
        lockForUpdate
            ? db.Appeals.FromSql($"SELECT * FROM admin.appeal WHERE id = {id} FOR UPDATE").FirstOrDefaultAsync(cancellationToken)
            : db.Appeals.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<Appeal?> FindByDecisionAsync(AppealSubjectKind kind, Guid subjectId, DateTimeOffset decisionAt, CancellationToken cancellationToken) =>
        db.Appeals.FirstOrDefaultAsync(a => a.SubjectId == subjectId && a.SubjectKind == kind && a.DecisionAt == decisionAt, cancellationToken);

    public async Task<IReadOnlyList<Appeal>> ListAsync(AppealStatus status, AppealCursor? after, int limit, CancellationToken cancellationToken)
    {
        var query = db.Appeals.AsNoTracking().Where(a => a.Status == status);
        if (status == AppealStatus.Open)
        {
            if (after is { } a)
            {
                query = query.Where(x => x.CreatedAt > a.CreatedAt || (x.CreatedAt == a.CreatedAt && x.Id.CompareTo(a.Id) > 0));
            }

            query = query.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id);
        }
        else
        {
            if (after is { } b)
            {
                query = query.Where(x => x.CreatedAt < b.CreatedAt || (x.CreatedAt == b.CreatedAt && x.Id.CompareTo(b.Id) < 0));
            }

            query = query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id);
        }

        return await query.Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Appeal>> OfUserAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
        await db.Appeals.AsNoTracking().Where(a => a.UserId == userId).OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<AppealCounts> CountOpenAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Appeals.Where(a => a.Status == AppealStatus.Open).GroupBy(_ => 1)
            .Select(g => new AppealCounts(g.Count(), g.Count(a => a.DueAt <= now)))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? new AppealCounts(0, 0);

    public Task<AuditEntry?> LastAuditOfAsync(string action, string targetId, CancellationToken cancellationToken) =>
        db.Audit.AsNoTracking().Where(a => a.TargetId == targetId && a.Action == action).OrderByDescending(a => a.Sequence).FirstOrDefaultAsync(cancellationToken);
}

internal sealed class FeedbackRepository(AdminDbContext db) : IFeedbackRepository
{
    public void Add(Feedback feedback) => db.Feedback.Add(feedback);

    public void Add(FeedbackScreenshot screenshot) => db.FeedbackScreenshots.Add(screenshot);

    public void Remove(Feedback feedback) => db.Feedback.Remove(feedback); // the database deletes the screenshot with it

    public Task<Feedback?> FindAsync(Guid id, bool lockForUpdate, CancellationToken cancellationToken) =>
        lockForUpdate
            ? db.Feedback.FromSql($"SELECT * FROM admin.feedback WHERE id = {id} FOR UPDATE").FirstOrDefaultAsync(cancellationToken)
            : db.Feedback.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    public Task<byte[]?> FindScreenshotAsync(Guid id, CancellationToken cancellationToken) =>
        db.FeedbackScreenshots.Where(s => s.FeedbackId == id).Select(s => s.Jpeg).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Feedback>> ListAsync(FeedbackStatus status, AppealCursor? after, int limit, CancellationToken cancellationToken)
    {
        var query = db.Feedback.AsNoTracking().Where(f => f.Status == status);
        if (status == FeedbackStatus.New)
        {
            if (after is { } a)
            {
                query = query.Where(x => x.CreatedAt > a.CreatedAt || (x.CreatedAt == a.CreatedAt && x.Id.CompareTo(a.Id) > 0));
            }

            query = query.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id);
        }
        else
        {
            if (after is { } b)
            {
                query = query.Where(x => x.CreatedAt < b.CreatedAt || (x.CreatedAt == b.CreatedAt && x.Id.CompareTo(b.Id) < 0));
            }

            query = query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id);
        }

        return await query.Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<(int All, int Screenshots)> CountSinceAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        var counted = await db.Feedback.Where(f => f.CreatedAt > since).GroupBy(_ => 1)
            .Select(g => new { All = g.Count(), Screenshots = g.Count(f => f.HasScreenshot) }).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return (counted?.All ?? 0, counted?.Screenshots ?? 0);
    }

    public Task<int> CountNewAsync(CancellationToken cancellationToken) => db.Feedback.CountAsync(f => f.Status == FeedbackStatus.New, cancellationToken);
}

internal sealed class AppErrorRepository(AdminDbContext db) : IAppErrorRepository
{
    public async Task<bool> SeeAgainAsync(AppError seen, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlAsync($"UPDATE admin.app_error SET count = count + 1, last_seen = {seen.LastSeen} WHERE fingerprint = {seen.Fingerprint}", cancellationToken).ConfigureAwait(false) > 0;

    public Task AddAsync(AppError seen, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"""
            INSERT INTO admin.app_error (id, fingerprint, platform, build, kind, page, trace, count, first_seen, last_seen)
            VALUES ({seen.Id}, {seen.Fingerprint}, {EnumText.ToText(seen.Platform)}, {seen.Build}, {seen.Kind}, {seen.Page}, {seen.Trace}, {seen.Count}, {seen.FirstSeen}, {seen.LastSeen})
            ON CONFLICT (fingerprint) DO UPDATE SET count = app_error.count + 1, last_seen = EXCLUDED.last_seen
            """, cancellationToken);

    public Task<int> CountNewSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        db.AppErrors.CountAsync(e => e.FirstSeen > since, cancellationToken);

    public async Task<IReadOnlyList<AppError>> ListAsync(int limit, CancellationToken cancellationToken) =>
        await db.AppErrors.AsNoTracking().OrderByDescending(e => e.LastSeen).ThenByDescending(e => e.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class StaffNoticeRepository(AdminDbContext db) : IStaffNoticeRepository
{
    private const int TurnLockClass = 1803;

    public async Task TakeTurnAsync(CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({TurnLockClass}, 0)", cancellationToken).ConfigureAwait(false);

    public Task<List<StaffNotice>> AllAsync(CancellationToken cancellationToken) => db.StaffNotices.ToListAsync(cancellationToken);

    public void Add(StaffNotice notice) => db.StaffNotices.Add(notice);

    public void Remove(StaffNotice notice) => db.StaffNotices.Remove(notice);
}

internal sealed class AdminUnitOfWork(AdminDbContext db) : IAdminUnitOfWork
{
    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var strategy = db.Database.CreateExecutionStrategy();
        try
        {
            return await strategy.ExecuteAsync(
                work,
                static async (context, work, ct) =>
                {
                    var db = (AdminDbContext)context;
                    db.ChangeTracker.Clear();
                    await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
                    var result = await work(ct).ConfigureAwait(false);
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    await transaction.CommitAsync(ct).ConfigureAwait(false);
                    return result;
                },
                verifySucceeded: null,
                cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            throw new AdminDomainException("admin.conflict", "The record was changed at the same time; try again.");
        }
    }
}
