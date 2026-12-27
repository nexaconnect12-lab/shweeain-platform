using System.Buffers.Text;
using System.Globalization;
using System.Text;
using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Application;

/// <summary>
/// Report intake and queue, case decisions, suspensions and the audit log (Phase 20, FR-ADM-01, FR-ADM-04, ADR-0018).
/// Every administrative change made here is audited in the same transaction; actions on other contexts (approve,
/// remove) are audited by the host right after they succeed, through <see cref="AuditAsync"/>.
/// </summary>
public sealed class AdminService(
    IAdminRepository repository,
    IAdminUnitOfWork unitOfWork,
    IAdminSubjects subjects,
    IAdminMembers members,
    IAdminAccountActions accounts,
    IAppealRepository appeals,
    AdminOptions options,
    TimeProvider clock)
{
    private const string SuperAdmin = "super_admin";
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);
    private static readonly HashSet<string> AdministrativeRoles = new(StringComparer.Ordinal) { "moderator", "support", "admin", SuperAdmin };

    /// <summary>Appends one entry to the audit log in its own transaction.</summary>
    public Task<AuditEntry> AuditAsync(AuditRecord record, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => AppendAsync(record, ct), cancellationToken);

    /// <summary>
    /// A member reports a listing or a request they can see, or one hidden since (paused, rented, deleted) whose contact
    /// details they opened or about which they wrote: hiding an ad does not protect against a report (K-162). To
    /// everyone else a hidden ad looks like one that does not exist. One report per person and subject while its case is open
    /// (repeating returns false and stores nothing); <see cref="AdminOptions.ReportsPerDay"/> a day.
    /// </summary>
    /// <exception cref="AdminDomainException"><c>report.subject_not_found</c>, <c>report.own_content</c>,
    /// <c>report.reason_invalid</c>, <c>report.daily_limit</c>, <c>report.account_restricted</c>, <c>report.details_*</c>.</exception>
    public async Task<bool> FileReportAsync(Guid reporterId, ReportSubjectKind kind, Guid subjectId, ReportReason reason, string? details, CancellationToken cancellationToken)
    {
        if (kind == ReportSubjectKind.Conversation)
        {
            throw new AdminDomainException("report.source_invalid", "Report conversations from the conversation.");
        }

        if (await members.IsRestrictedAsync(reporterId, cancellationToken).ConfigureAwait(false))
        {
            throw new AdminDomainException("report.account_restricted", "This account cannot make reports.");
        }

        var subject = (kind == ReportSubjectKind.Listing
            ? await subjects.FindListingAsync(subjectId, cancellationToken).ConfigureAwait(false)
            : await subjects.FindRequestAsync(subjectId, cancellationToken).ConfigureAwait(false))
            ?? throw new AdminDomainException("report.subject_not_found", "This ad is not available.");
        if (subject.OwnerId == reporterId)
        {
            throw new AdminDomainException("report.own_content", "You cannot report your own ad.");
        }

        if (!subject.Visible && !await subjects.HasContactedAsync(reporterId, kind, subjectId, cancellationToken).ConfigureAwait(false))
        {
            throw new AdminDomainException("report.subject_not_found", "This ad is not available.");
        }

        return await unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockAsync(reporterId, ct).ConfigureAwait(false);
            if (await repository.HasOpenReportAsync(reporterId, kind, subjectId, ct).ConfigureAwait(false))
            {
                return false;
            }

            var now = clock.GetUtcNow();
            if (await repository.CountContentReportsSinceAsync(reporterId, now - Day, ct).ConfigureAwait(false) >= options.ReportsPerDay)
            {
                throw new AdminDomainException("report.daily_limit", $"You can make at most {options.ReportsPerDay} reports a day.");
            }

            await AddToCaseAsync(kind, subjectId, subject.OwnerId, reporterId, reason, details, null, now, ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Opens or adds to a case for a conversation report from Messaging. Idempotent by Messaging's report ID.</summary>
    public Task<bool> IngestMessageReportAsync(MessageReportFiled report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockAsync(report.ConversationId, ct).ConfigureAwait(false);
            if (await repository.SourceReportExistsAsync(report.ReportId, ct).ConfigureAwait(false))
            {
                return false;
            }

            await AddToCaseAsync(ReportSubjectKind.Conversation, report.ConversationId, report.ReportedUserId, report.ReporterId, report.Reason, null, report.ReportId, report.CreatedAt, ct, report.About).ConfigureAwait(false);
            return true;
        }, cancellationToken);
    }

    public Task<CasePage> ListCasesAsync(CaseStatus status, ReportSubjectKind? kind, string? cursor, CancellationToken cancellationToken)
    {
        CaseCursor? after = null;
        if (cursor is not null)
        {
            after = ReadCursor(cursor) ?? throw new AdminDomainException("admin.invalid_cursor", "The cursor is invalid.");
        }

        return unitOfWork.ExecuteAsync(async ct =>
        {
            var items = await repository.ListCasesAsync(status, kind, after, options.QueuePageSize + 1, ct).ConfigureAwait(false);
            var more = items.Count > options.QueuePageSize;
            var page = more ? items.Take(options.QueuePageSize).ToList() : [.. items];
            return new CasePage(page, more ? WriteCursor(page[^1]) : null);
        }, cancellationToken);
    }

    /// <summary>A case with its reports. Opening one is audited (it can show the evidence of private messages).</summary>
    public Task<CaseDetail?> GetCaseAsync(AdminActor actor, Guid caseId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            if (await repository.FindCaseAsync(caseId, false, ct).ConfigureAwait(false) is not { } found)
            {
                return null;
            }

            await AppendAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.CaseViewed, "case", caseId.ToString(), CorrelationId: actor.CorrelationId), ct).ConfigureAwait(false);
            return new CaseDetail(found, await repository.ReportsOfCaseAsync(caseId, ct).ConfigureAwait(false));
        }, cancellationToken);
    }

    /// <summary>Closes an open case with what was done. Null when the case does not exist.</summary>
    public Task<ReportCase?> ResolveCaseAsync(AdminActor actor, Guid caseId, CaseOutcome outcome, string? note, CancellationToken cancellationToken) =>
        CloseCaseAsync(actor, caseId, AuditActions.CaseResolved, AdminCodes.Of(outcome), (c, now) => c.Resolve(actor.Id, outcome, note, now), cancellationToken);

    /// <summary>Closes an open case without action. Null when the case does not exist.</summary>
    public Task<ReportCase?> DismissCaseAsync(AdminActor actor, Guid caseId, string? note, CancellationToken cancellationToken) =>
        CloseCaseAsync(actor, caseId, AuditActions.CaseDismissed, null, (c, now) => c.Dismiss(actor.Id, note, now), cancellationToken);

    public Task<(IReadOnlyDictionary<DateOnly, int> PerDay, IReadOnlyList<ReasonReports> ByReason)> CountReportsAsync(DateTimeOffset start, DateTimeOffset until, string timeZone, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.CountReportsAsync(start, until, timeZone, ct), cancellationToken);

    public Task<CaseCounts> CountOpenCasesAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.CountOpenCasesAsync(clock.GetUtcNow(), ct), cancellationToken);

    public Task<int> CountActiveSuspensionsAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(repository.CountActiveSuspensionsAsync, cancellationToken);

    /// <summary>The account's suspensions (newest first) and the latest cases about it; the look-up is audited.</summary>
    public Task<(IReadOnlyList<Suspension> Suspensions, IReadOnlyList<ReportCase> Cases)> AccountRecordAsync(AdminActor actor, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return unitOfWork.ExecuteAsync<(IReadOnlyList<Suspension>, IReadOnlyList<ReportCase>)>(async ct =>
        {
            await AppendAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.AccountViewed, "account", userId.ToString(), CorrelationId: actor.CorrelationId), ct).ConfigureAwait(false);
            var suspensions = await repository.SuspensionsOfAsync(userId, ct).ConfigureAwait(false);
            var cases = await repository.CasesAboutAsync(userId, options.CasesAboutLimit, ct).ConfigureAwait(false);
            return (suspensions, cases);
        }, cancellationToken);
    }

    /// <summary>
    /// Suspends an account: the decision and its audit entry are committed first, then applied through
    /// <see cref="IAdminAccountActions"/>. Suspending an account that is already suspended applies it again (to repeat
    /// a failed run) and records nothing new.
    /// </summary>
    /// <exception cref="AdminEnforcementException">Recorded, but applying it failed; repeat the command.</exception>
    public async Task<SuspensionResult> SuspendAsync(AdminActor actor, Guid userId, SuspensionReason reason, string? note, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (userId == actor.Id)
        {
            throw new AdminDomainException("admin.self", "You cannot suspend your own account.");
        }

        await RequireRankAsync(actor, userId, cancellationToken).ConfigureAwait(false);
        var result = await unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockAsync(userId, ct).ConfigureAwait(false);
            if (await repository.FindActiveSuspensionAsync(userId, ct).ConfigureAwait(false) is { } active)
            {
                return new SuspensionResult(active, false);
            }

            var now = clock.GetUtcNow();
            var suspension = Suspension.Create(Guid.CreateVersion7(now), userId, reason, note, actor.Id, now);
            repository.Add(suspension);
            await AppendAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.AccountSuspended, "account", userId.ToString(), AdminCodes.Of(reason), suspension.Note, actor.CorrelationId), ct).ConfigureAwait(false);
            return new SuspensionResult(suspension, true);
        }, cancellationToken).ConfigureAwait(false);

        await ApplyAsync(() => accounts.SuspendAsync(userId, cancellationToken), "The suspension was recorded but could not be applied; suspend again to retry.", cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>
    /// Suspends an account whose e-mail address belongs to an account deleted while suspended (K-142); staff can lift it.
    /// Returns false for staff accounts, which are never suspended automatically.
    /// </summary>
    /// <exception cref="AdminEnforcementException">Recorded but not applied; the caller tries again.</exception>
    public async Task<bool> SuspendReturningAsync(Guid userId, SuspensionReason reason, CancellationToken cancellationToken)
    {
        IReadOnlyList<string>? roles = null;
        await ApplyAsync(async () => roles = await accounts.RealmRolesAsync(userId, cancellationToken).ConfigureAwait(false),
            "The account could not be checked at the identity provider; try again.", cancellationToken).ConfigureAwait(false);
        if (roles is null || roles.Any(r => AdministrativeRoles.Contains(r)))
        {
            return false;
        }

        await unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockAsync(userId, ct).ConfigureAwait(false);
            if (await repository.FindActiveSuspensionAsync(userId, ct).ConfigureAwait(false) is null)
            {
                var now = clock.GetUtcNow();
                const string note = "Automatic: this e-mail address belonged to an account that was deleted while suspended.";
                repository.Add(Suspension.Create(Guid.CreateVersion7(now), userId, reason, note, SystemActor.Id, now));
                await AppendAsync(new AuditRecord(SystemActor.Id, [SystemActor.Role], AuditActions.AccountSuspended, "account", userId.ToString(), AdminCodes.Of(reason), note), ct).ConfigureAwait(false);
            }

            return true;
        }, cancellationToken).ConfigureAwait(false);
        await ApplyAsync(() => accounts.SuspendAsync(userId, cancellationToken), "The suspension was recorded but could not be applied.", cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Lifts the active suspension. The account is turned back on first and the record changed after, so a failure
    /// leaves the suspension recorded and the command can simply be repeated. Null when it is not suspended.
    /// </summary>
    /// <exception cref="AdminEnforcementException">The account could not be turned back on; nothing was recorded.</exception>
    public async Task<Suspension?> LiftAsync(AdminActor actor, Guid userId, string? note, CancellationToken cancellationToken) =>
        (await LiftAsync(actor, userId, note, null, cancellationToken).ConfigureAwait(false))?.Lifted;

    /// <summary>
    /// Lifts the suspension an appeal is against and accepts the appeal in the same transaction. Null when that suspension
    /// is no longer active.
    /// </summary>
    internal async Task<Appeal?> LiftForAppealAsync(AdminActor actor, Appeal appeal, string? note, CancellationToken cancellationToken) =>
        (await LiftAsync(actor, appeal.UserId, note, appeal, cancellationToken).ConfigureAwait(false))?.Appeal;

    /// <summary>An open appeal against the suspension ends with it: accepted when it is the reason, otherwise closed.</summary>
    private async Task<(Suspension Lifted, Appeal? Appeal)?> LiftAsync(AdminActor actor, Guid userId, string? note, Appeal? toAccept, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        _ = FreeText.Clean(note, Suspension.MaxNoteLength, "admin.note"); // refuse a bad note before anything changes
        if (await unitOfWork.ExecuteAsync(ct => repository.FindActiveSuspensionAsync(userId, ct), cancellationToken).ConfigureAwait(false) is not { } current
            || (toAccept is not null && toAccept.SubjectId != current.Id)) // suspended again since: another decision
        {
            return null;
        }

        if (current.UserId == actor.Id)
        {
            throw new AdminDomainException("admin.self", "You cannot lift your own suspension.");
        }

        await RequireRankAsync(actor, userId, cancellationToken).ConfigureAwait(false);
        await ApplyAsync(() => accounts.LiftAsync(userId, cancellationToken), "The account could not be turned back on; try again.", cancellationToken).ConfigureAwait(false);
        var lifted = await unitOfWork.ExecuteAsync<(Suspension Lifted, Appeal? Appeal)?>(async ct =>
        {
            await repository.LockAsync(userId, ct).ConfigureAwait(false);
            if (await repository.FindActiveSuspensionAsync(userId, ct).ConfigureAwait(false) is not { } active)
            {
                return null;
            }

            var now = clock.GetUtcNow();
            var appeal = await appeals.FindByDecisionAsync(AppealSubjectKind.Suspension, active.Id, active.SuspendedAt, ct).ConfigureAwait(false);
            if (toAccept is not null)
            {
                if (appeal?.Id != toAccept.Id)
                {
                    throw new AdminDomainException("admin.conflict", "The suspension was changed at the same time; look at the account again.");
                }

                appeal.Accept(actor.Id, note, now);
            }
            else if (appeal?.Status == AppealStatus.Open)
            {
                appeal.Close(actor.Id, null, now);
            }

            active.Lift(actor.Id, note, now);
            var record = new AuditRecord(actor.Id, actor.Roles, AuditActions.AccountUnsuspended, "account", userId.ToString(), null, active.LiftNote, actor.CorrelationId);
            await AppendAsync(toAccept is null ? record : AppealService.AuditOf(actor, AuditActions.AccountUnsuspended, appeal!, active.LiftNote) with { Reason = AuditActions.AppealAccepted }, ct).ConfigureAwait(false);
            return ((Suspension, Appeal?)?)(active, appeal);
        }, cancellationToken).ConfigureAwait(false);

        // A suspension re-applied by another administrator between the first lift and the record would leave the
        // account off while the record says lifted; lifting again (idempotent) closes that window.
        if (lifted is not null)
        {
            await ApplyAsync(() => accounts.LiftAsync(userId, cancellationToken), "The suspension was lifted but the account could not be turned back on; suspend and lift again.", cancellationToken).ConfigureAwait(false);
        }

        return lifted;
    }

    /// <summary>
    /// Staff accounts are protected: only a super admin may suspend or lift an account with an administrative role,
    /// and nobody suspends a super admin here (that needs the identity provider's own console).
    /// </summary>
    private async Task RequireRankAsync(AdminActor actor, Guid userId, CancellationToken cancellationToken)
    {
        IReadOnlyList<string>? roles = null;
        await ApplyAsync(async () => roles = await accounts.RealmRolesAsync(userId, cancellationToken).ConfigureAwait(false),
            "The account could not be checked at the identity provider; try again.", cancellationToken).ConfigureAwait(false);
        if (roles is null)
        {
            throw new AdminDomainException("admin.account_not_found", "No such account.");
        }

        var staff = roles.Any(r => AdministrativeRoles.Contains(r));
        if (roles.Contains(SuperAdmin, StringComparer.Ordinal) || (staff && !actor.Roles.Contains(SuperAdmin, StringComparer.Ordinal)))
        {
            throw new AdminDomainException("admin.target_protected", "Only a super admin can suspend a staff account, and super admins cannot be suspended here.");
        }
    }

    public Task<bool> IsSuspendedAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct => await repository.FindActiveSuspensionAsync(userId, ct).ConfigureAwait(false) is not null, cancellationToken);

    public Task<AuditPage> ListAuditAsync(long? beforeSequence, Guid? actorId, string? targetId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var items = await repository.AuditPageAsync(beforeSequence, actorId, targetId, options.AuditPageSize + 1, ct).ConfigureAwait(false);
            var more = items.Count > options.AuditPageSize;
            var page = more ? items.Take(options.AuditPageSize).ToList() : [.. items];
            return new AuditPage(page, more ? page[^1].Sequence : null);
        }, cancellationToken);

    /// <summary>Checks the whole chain in batches, then records that it was checked (and the result) in the log itself.</summary>
    public async Task<AuditVerification> VerifyAuditAsync(AdminActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        AuditEntry? previous = null;
        long checkedCount = 0;
        long? broken = null;
        while (broken is null)
        {
            var after = previous?.Sequence ?? 0;
            var batch = await unitOfWork.ExecuteAsync(ct => repository.AuditFromAsync(after, options.AuditVerifyBatchSize, ct), cancellationToken).ConfigureAwait(false);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var entry in batch)
            {
                checkedCount++;
                if (!entry.Follows(previous))
                {
                    broken = entry.Sequence;
                    break;
                }

                previous = entry;
            }
        }

        var result = new AuditVerification(checkedCount, previous?.Sequence ?? 0, broken is null, broken);
        await AuditAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.AuditVerified, "audit_log", "chain",
            result.Valid ? "valid" : "broken",
            string.Create(CultureInfo.InvariantCulture, $"checked={result.Checked}; last={result.LastSequence}; first_invalid={result.FirstInvalidSequence?.ToString(CultureInfo.InvariantCulture) ?? "none"}"),
            actor.CorrelationId), cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Account deletion: the person's reports stay, without them as the reporter.</summary>
    public Task<int> ForgetReporterAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.ForgetReporterAsync(userId, ct), cancellationToken);

    private async Task AddToCaseAsync(ReportSubjectKind kind, Guid subjectId, Guid reportedUserId, Guid reporterId, ReportReason reason, string? details, Guid? sourceReportId, DateTimeOffset reportedAt, CancellationToken ct, (ReportSubjectKind Kind, Guid Id)? about = null)
    {
        // Serialise every report about the subject (and the open case row against a close), so concurrent reports
        // neither open two cases nor land in a case that was just closed.
        await repository.LockAsync(subjectId, ct).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var reportCase = await repository.FindOpenCaseAsync(kind, subjectId, reportedUserId, ct).ConfigureAwait(false);
        if (reportCase is null)
        {
            reportCase = ReportCase.Open(Guid.CreateVersion7(now), kind, subjectId, reportedUserId, now, options.NormalResponse);
            repository.Add(reportCase);
        }

        if (about is { } ad)
        {
            reportCase.SetAbout(ad.Kind, ad.Id);
        }

        var report = UserReport.Create(Guid.CreateVersion7(now), reportCase, reporterId, reason, details, sourceReportId, reportedAt);
        reportCase.Add(reason, reportedAt, options.UrgentResponse, options.NormalResponse);
        repository.Add(report);
    }

    private Task<ReportCase?> CloseCaseAsync(AdminActor actor, Guid caseId, string action, string? reason, Action<ReportCase, DateTimeOffset> close, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return unitOfWork.ExecuteAsync<ReportCase?>(async ct =>
        {
            if (await repository.FindCaseAsync(caseId, true, ct).ConfigureAwait(false) is not { } found)
            {
                return null;
            }

            // A moderator who reported the subject themselves (as a member) does not decide the case.
            if ((await repository.ReportsOfCaseAsync(caseId, ct).ConfigureAwait(false)).Any(r => r.ReporterId == actor.Id))
            {
                throw new AdminDomainException("admin.own_case", "You cannot decide a case you reported.");
            }

            close(found, clock.GetUtcNow());
            await AppendAsync(new AuditRecord(actor.Id, actor.Roles, action, "case", caseId.ToString(), reason, found.Note, actor.CorrelationId), ct).ConfigureAwait(false);
            return found;
        }, cancellationToken);
    }

    /// <summary>The newest saved ad rules (ADR-0023); null when none were ever saved.</summary>
    public Task<AdRulesVersion?> CurrentAdRulesAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(repository.LatestAdRulesAsync, cancellationToken);

    /// <summary>
    /// Saves new ad rules and their audit entry in one transaction. <paramref name="revision"/> is the version the change
    /// was based on (0: none saved, then <paramref name="defaults"/> applied). Without a change nothing is stored.
    /// </summary>
    /// <exception cref="AdminDomainException"><c>settings.changed</c>, and those of <see cref="AdRules.Validate"/>.</exception>
    public Task<(AdRulesVersion? Saved, string? Summary)> SaveAdRulesAsync(AdminActor actor, AdRules defaults, long revision, AdRules rules, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        return unitOfWork.ExecuteAsync<(AdRulesVersion?, string?)>(async ct =>
        {
            await repository.LockAuditAsync(ct).ConfigureAwait(false); // the entry below needs it; it also keeps two saves apart
            var current = await repository.LatestAdRulesAsync(ct).ConfigureAwait(false);
            if ((current?.Id ?? 0) != revision)
            {
                throw new AdminDomainException("settings.changed", "Someone else changed the rules; reload them.");
            }

            if (rules.ChangesFrom(current?.Rules ?? defaults) is not { } summary)
            {
                return (current, null);
            }

            var saved = AdRulesVersion.Create(rules, actor.Id, clock.GetUtcNow());
            repository.Add(saved);
            await AppendAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.AdRulesChanged, "settings", "ad_rules", Details: summary, CorrelationId: actor.CorrelationId), ct).ConfigureAwait(false);
            return (saved, summary);
        }, cancellationToken);
    }

    /// <summary>The newest saved AI settings (ADR-0027); null when none were ever saved.</summary>
    public Task<AiSettingsVersion?> CurrentAiSettingsAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(repository.LatestAiSettingsAsync, cancellationToken);

    /// <summary>Saves new AI settings and their audit entry in one transaction, as <see cref="SaveAdRulesAsync"/> does.</summary>
    /// <exception cref="AdminDomainException"><c>settings.changed</c>, <c>settings.out_of_range</c>.</exception>
    public Task<string?> SaveAiSettingsAsync(AdminActor actor, AiSettings defaults, long revision, AiSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        return unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockAuditAsync(ct).ConfigureAwait(false);
            var current = await repository.LatestAiSettingsAsync(ct).ConfigureAwait(false);
            if ((current?.Id ?? 0) != revision)
            {
                throw new AdminDomainException("settings.changed", "Someone else changed the settings; reload them.");
            }

            if (settings.ChangesFrom(current?.Settings ?? defaults) is not { } summary)
            {
                return null;
            }

            repository.Add(AiSettingsVersion.Create(settings, actor.Id, clock.GetUtcNow()));
            await AppendAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.AiSettingsChanged, "settings", "ai", Details: summary, CorrelationId: actor.CorrelationId), ct).ConfigureAwait(false);
            return (string?)summary;
        }, cancellationToken);
    }

    private Task<AuditEntry> AppendAsync(AuditRecord record, CancellationToken ct) => AuditLog.AppendAsync(repository, record, clock.GetUtcNow(), ct);

    private static async Task ApplyAsync(Func<Task> apply, string message, CancellationToken cancellationToken)
    {
        try
        {
            await apply().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            throw new AdminEnforcementException(message, ex);
        }
    }

    private static string WriteCursor(ReportCase last) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{last.Priority}|{last.OpenedAt.UtcTicks}|{last.Id:N}")))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static CaseCursor? ReadCursor(string cursor)
    {
        if (cursor.Length is 0 or > 120)
        {
            return null;
        }

        var padded = cursor.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - (padded.Length % 4)) % 4);
        if (!Base64.IsValid(padded))
        {
            return null;
        }

        var parts = Encoding.UTF8.GetString(Convert.FromBase64String(padded)).Split('|');
        return parts.Length == 3
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var priority) && priority is 0 or 1
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) && ticks >= DateTimeOffset.MinValue.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(parts[2], "N", out var id)
            ? new CaseCursor(priority, new DateTimeOffset(ticks, TimeSpan.Zero), id)
            : null;
    }
}
