using System.Globalization;
using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Application;

/// <summary>Removed ads, owned by the Listing and Wanted contexts (adapter in Core.Api).</summary>
public interface IAppealSubjects
{
    /// <summary>Whose removed ad it is; null when it is not removed (any more) or its owner deleted it.</summary>
    Task<Guid?> FindRemovedOwnerAsync(AppealSubjectKind kind, Guid subjectId, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the removal back: the ad is hidden but its owner can show it again. True also when it is no longer removed (a
    /// repeated call); false when there is nothing to bring back.
    /// </summary>
    Task<bool> RestoreAsync(AppealSubjectKind kind, Guid subjectId, CancellationToken cancellationToken);
}

public interface IAppealRepository
{
    void Add(Appeal appeal);

    Task<Appeal?> FindAsync(Guid id, bool lockForUpdate, CancellationToken cancellationToken);

    /// <summary>The appeal against one decision, tracked.</summary>
    Task<Appeal?> FindByDecisionAsync(AppealSubjectKind kind, Guid subjectId, DateTimeOffset decisionAt, CancellationToken cancellationToken);

    /// <summary>Open ones oldest first, others newest first (keyset after <paramref name="after"/>).</summary>
    Task<IReadOnlyList<Appeal>> ListAsync(AppealStatus status, AppealCursor? after, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<Appeal>> OfUserAsync(Guid userId, int limit, CancellationToken cancellationToken);

    Task<AppealCounts> CountOpenAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The newest audit entry with this action about this target.</summary>
    Task<AuditEntry?> LastAuditOfAsync(string action, string targetId, CancellationToken cancellationToken);
}

public sealed record AppealCursor(DateTimeOffset CreatedAt, Guid Id);

public sealed record AppealPage(IReadOnlyList<Appeal> Items, string? NextCursor);

public sealed record AppealCounts(int Open, int Overdue);

/// <summary>A removal as its owner sees it: why, until when an appeal is possible, and the appeal if there is one.</summary>
public sealed record AppealState(string? Reason, DateTimeOffset? DecidedAt, DateTimeOffset? AppealUntil, bool CanAppeal, Appeal? Appeal);

/// <summary>
/// Appeals against removed ads and suspensions (ADR-0025, K-144). The removal itself is known from the audit log, which
/// names who decided and when; somebody else decides the appeal.
/// </summary>
public sealed class AppealService(
    IAppealRepository appeals,
    IAdminRepository repository,
    IAdminUnitOfWork unitOfWork,
    IAppealSubjects subjects,
    IAdminMembers members,
    AdminService admin,
    AdminOptions options,
    TimeProvider clock)
{
    /// <summary>The state of a person's own removed ad; null when it is not theirs or not removed.</summary>
    public async Task<AppealState?> GetStateAsync(Guid userId, AppealSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
    {
        if (await subjects.FindRemovedOwnerAsync(kind, subjectId, cancellationToken).ConfigureAwait(false) != userId)
        {
            return null;
        }

        return await unitOfWork.ExecuteAsync(async ct =>
        {
            if (await RemovalAsync(kind, subjectId, userId, ct).ConfigureAwait(false) is not { } removal)
            {
                return new AppealState(null, null, null, false, null);
            }

            var until = removal.DecidedAt + options.AppealWindow;
            var appeal = await appeals.FindByDecisionAsync(kind, subjectId, removal.DecidedAt, ct).ConfigureAwait(false);
            return new AppealState(removal.Reason, removal.DecidedAt, until, appeal is null && clock.GetUtcNow() < until, appeal);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A member appeals against the removal of their own ad.</summary>
    /// <exception cref="AdminDomainException"><c>appeal.account_restricted</c>, <c>appeal.subject_not_found</c>,
    /// <c>appeal.window_closed</c>, <c>appeal.already_made</c>, <c>appeal.explanation_*</c>.</exception>
    public async Task<AppealState> FileAsync(Guid userId, AppealSubjectKind kind, Guid subjectId, string? explanation, CancellationToken cancellationToken)
    {
        if (await members.IsRestrictedAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            throw new AdminDomainException("appeal.account_restricted", "This account cannot appeal here.");
        }

        if (await subjects.FindRemovedOwnerAsync(kind, subjectId, cancellationToken).ConfigureAwait(false) != userId)
        {
            throw NotFound();
        }

        return await unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockAsync(subjectId, ct).ConfigureAwait(false);
            var removal = await RemovalAsync(kind, subjectId, userId, ct).ConfigureAwait(false) ?? throw NotFound();
            var now = clock.GetUtcNow();
            var appeal = await AddAsync(removal, explanation, null, now, now, ct).ConfigureAwait(false);
            return new AppealState(removal.Reason, removal.DecidedAt, removal.DecidedAt + options.AppealWindow, false, appeal);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Staff record an appeal that a suspended person sent by e-mail, with the day it arrived (from
    /// <paramref name="dayStart"/> until <paramref name="dayEnd"/>). The time limit counts to that day, so an e-mail that
    /// waited in the mailbox is not too late.
    /// </summary>
    /// <exception cref="AdminDomainException"><c>admin.not_suspended</c>, <c>admin.self</c>, <c>appeal.received_invalid</c>,
    /// <c>appeal.window_closed</c>, <c>appeal.already_made</c>, <c>appeal.explanation_*</c>.</exception>
    public Task<Appeal> RecordForSuspensionAsync(AdminActor actor, Guid userId, string? explanation, DateTimeOffset dayStart, DateTimeOffset dayEnd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockAsync(userId, ct).ConfigureAwait(false);
            var suspension = await repository.FindActiveSuspensionAsync(userId, ct).ConfigureAwait(false)
                ?? throw new AdminDomainException("admin.not_suspended", "The account is not suspended.");
            var now = clock.GetUtcNow();
            if (dayStart > now || dayEnd <= suspension.SuspendedAt)
            {
                throw new AdminDomainException("appeal.received_invalid", "The e-mail arrived after the suspension and not in the future.");
            }

            var decision = new AppealedDecision(AppealSubjectKind.Suspension, suspension.Id, userId, suspension.SuspendedBy, suspension.SuspendedAt, AdminCodes.Of(suspension.Reason));
            var appeal = await AddAsync(decision, explanation, actor.Id, dayStart, now, ct).ConfigureAwait(false);
            await AppendAsync(actor, AuditActions.AppealRecorded, appeal, null, ct).ConfigureAwait(false);
            return appeal;
        }, cancellationToken);
    }

    public Task<AppealPage> ListAsync(AppealStatus status, string? cursor, CancellationToken cancellationToken)
    {
        AppealCursor? after = null;
        if (cursor is not null)
        {
            after = ReadCursor(cursor) ?? throw new AdminDomainException("admin.invalid_cursor", "The cursor is invalid.");
        }

        return unitOfWork.ExecuteAsync(async ct =>
        {
            var items = await appeals.ListAsync(status, after, options.QueuePageSize + 1, ct).ConfigureAwait(false);
            var more = items.Count > options.QueuePageSize;
            var page = more ? items.Take(options.QueuePageSize).ToList() : [.. items];
            return new AppealPage(page, more ? WriteCursor(page[^1].CreatedAt, page[^1].Id) : null);
        }, cancellationToken);
    }

    public Task<Appeal?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => appeals.FindAsync(id, false, ct), cancellationToken);

    public Task<IReadOnlyList<Appeal>> OfUserAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => appeals.OfUserAsync(userId, options.CasesAboutLimit, ct), cancellationToken);

    public Task<AppealCounts> CountOpenAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => appeals.CountOpenAsync(clock.GetUtcNow(), ct), cancellationToken);

    /// <summary>
    /// Decides an open appeal; null when it does not exist. Accepting brings the ad back or lifts the suspension. When
    /// nothing is left to decide (the ad was deleted, the suspension lifted) the appeal is closed instead: the caller looks
    /// at the returned status. The change goes first and the record after it, so a failure can simply be repeated.
    /// </summary>
    /// <param name="mayDecide">Whether the actor holds the permission for this kind of decision.</param>
    /// <exception cref="AdminDomainException"><c>appeal.not_permitted</c>, <c>appeal.closed</c>, <c>appeal.same_decider</c>,
    /// <c>admin.own_case</c>, <c>admin.target_protected</c>, <c>admin.note_*</c>.</exception>
    /// <exception cref="AdminEnforcementException">The account could not be turned back on; nothing was recorded.</exception>
    public async Task<Appeal?> DecideAsync(AdminActor actor, Guid id, bool accept, string? note, Func<AppealSubjectKind, bool> mayDecide, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(mayDecide);
        _ = FreeText.Clean(note, Appeal.MaxNoteLength, "admin.note"); // refuse a bad note before anything changes
        if (await GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } found)
        {
            return null;
        }

        if (!mayDecide(found.SubjectKind))
        {
            throw new AdminDomainException("appeal.not_permitted", "You do not have the permission to decide this appeal.");
        }

        found.EnsureDecidable(actor.Id);
        if (accept && found.SubjectKind == AppealSubjectKind.Suspension
            && await admin.LiftForAppealAsync(actor, found, note, cancellationToken).ConfigureAwait(false) is { } accepted)
        {
            return accepted;
        }

        return await unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockAsync(found.SubjectKind == AppealSubjectKind.Suspension ? found.UserId : found.SubjectId, ct).ConfigureAwait(false);
            var appeal = await appeals.FindAsync(id, true, ct).ConfigureAwait(false) ?? throw new AdminDomainException("admin.conflict", "The appeal is gone.");
            appeal.EnsureDecidable(actor.Id); // again: another member of staff may have been faster
            var now = clock.GetUtcNow();
            if (!await IsPendingAsync(appeal, accept, ct).ConfigureAwait(false))
            {
                appeal.Close(actor.Id, note, now);
            }
            else if (accept)
            {
                appeal.Accept(actor.Id, note, now);
            }
            else
            {
                appeal.Decline(actor.Id, note, now);
            }

            var action = appeal.Status switch
            {
                AppealStatus.Accepted => AuditActions.AppealAccepted,
                AppealStatus.Declined => AuditActions.AppealDeclined,
                _ => AuditActions.AppealClosed,
            };
            await AppendAsync(actor, action, appeal, appeal.Note, ct).ConfigureAwait(false);
            return appeal;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether there is still something to decide. For an accepted ad this brings it back (in its own context, before the
    /// record here). A suspension that is still active was handled before, except when it is declined.
    /// </summary>
    private async Task<bool> IsPendingAsync(Appeal appeal, bool accept, CancellationToken ct) =>
        appeal.SubjectKind == AppealSubjectKind.Suspension
            ? !accept && (await repository.FindActiveSuspensionAsync(appeal.UserId, ct).ConfigureAwait(false))?.Id == appeal.SubjectId
            : accept
                ? await subjects.RestoreAsync(appeal.SubjectKind, appeal.SubjectId, ct).ConfigureAwait(false)
                : await subjects.FindRemovedOwnerAsync(appeal.SubjectKind, appeal.SubjectId, ct).ConfigureAwait(false) is not null;

    private async Task<Appeal> AddAsync(AppealedDecision decision, string? explanation, Guid? recordedBy, DateTimeOffset receivedAt, DateTimeOffset now, CancellationToken ct)
    {
        if (await appeals.FindByDecisionAsync(decision.Kind, decision.SubjectId, decision.DecidedAt, ct).ConfigureAwait(false) is not null)
        {
            throw new AdminDomainException("appeal.already_made", "This decision was already appealed; it can be done once.");
        }

        if (receivedAt >= decision.DecidedAt + options.AppealWindow)
        {
            throw new AdminDomainException("appeal.window_closed", $"A decision can be appealed for {options.AppealDays} days.");
        }

        var appeal = Appeal.File(Guid.CreateVersion7(now), decision, explanation, recordedBy, now, options.AppealResponse);
        appeals.Add(appeal);
        return appeal;
    }

    /// <summary>The newest removal of the ad in the audit log. Null when it is missing (K-136): nobody can say who decided.</summary>
    private async Task<AppealedDecision?> RemovalAsync(AppealSubjectKind kind, Guid subjectId, Guid ownerId, CancellationToken ct)
    {
        var action = kind == AppealSubjectKind.Listing ? AuditActions.ListingRemoved : AuditActions.WantedRemoved;
        return await appeals.LastAuditOfAsync(action, subjectId.ToString(), ct).ConfigureAwait(false) is { } entry
            ? new AppealedDecision(kind, subjectId, ownerId, entry.ActorId, entry.OccurredAt, entry.Reason)
            : null;
    }

    private async Task AppendAsync(AdminActor actor, string action, Appeal appeal, string? note, CancellationToken ct) =>
        await AuditLog.AppendAsync(repository, AuditOf(actor, action, appeal, note), clock.GetUtcNow(), ct).ConfigureAwait(false);

    /// <summary>The entry is about the ad or the account, so its own history shows it; the details name the appeal.</summary>
    internal static AuditRecord AuditOf(AdminActor actor, string action, Appeal appeal, string? note)
    {
        var (kind, target) = appeal.SubjectKind == AppealSubjectKind.Suspension ? ("account", appeal.UserId) : (AdminCodes.Of(appeal.SubjectKind), appeal.SubjectId);
        return new AuditRecord(actor.Id, actor.Roles, action, kind, target.ToString(), null, note is null ? $"appeal={appeal.Id}" : $"appeal={appeal.Id}; {note}", actor.CorrelationId);
    }

    private static AdminDomainException NotFound() => new("appeal.subject_not_found", "This ad was not removed.");

    internal static string WriteCursor(DateTimeOffset createdAt, Guid id) => string.Create(CultureInfo.InvariantCulture, $"{createdAt.UtcTicks}-{id:N}");

    internal static AppealCursor? ReadCursor(string cursor)
    {
        var parts = cursor.Length > 60 ? [] : cursor.Split('-');
        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) && ticks <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(parts[1], "N", out var id)
            ? new AppealCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id)
            : null;
    }
}
