using System.Text;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Tests;

/// <summary>Cases, reports, suspensions, the audit chain and the report event (Phase 20, FR-ADM-01, FR-ADM-04, ADR-0018).</summary>
public sealed class AdminDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Urgent = TimeSpan.FromHours(24);
    private static readonly TimeSpan Normal = TimeSpan.FromHours(48);
    private static readonly Guid Owner = Guid.CreateVersion7();
    private static readonly Guid Reporter = Guid.CreateVersion7();
    private static readonly Guid Moderator = Guid.CreateVersion7();

    [Fact]
    public void A_scam_report_makes_the_case_urgent_and_brings_its_due_time_forward()
    {
        var c = ReportCase.Open(Guid.CreateVersion7(), ReportSubjectKind.Listing, Guid.CreateVersion7(), Owner, Now, Normal);
        c.Add(ReportReason.WrongInformation, Now, Urgent, Normal);
        Assert.False(c.IsUrgent);
        Assert.Equal(Now + Normal, c.DueAt);

        c.Add(ReportReason.Scam, Now.AddHours(1), Urgent, Normal);
        Assert.True(c.IsUrgent);
        Assert.Equal(Now.AddHours(25), c.DueAt);
        Assert.Equal(2, c.ReportCount);
        Assert.Equal(Now.AddHours(1), c.LastReportAt);

        Assert.False(c.IsOverdue(Now.AddHours(24)));
        Assert.True(c.IsOverdue(Now.AddHours(25)));
    }

    [Theory]
    [InlineData(ReportReason.Scam, true)]
    [InlineData(ReportReason.Danger, true)]
    [InlineData(ReportReason.Harassment, true)]
    [InlineData(ReportReason.Offensive, true)]
    [InlineData(ReportReason.Discriminatory, false)]
    [InlineData(ReportReason.Spam, false)]
    [InlineData(ReportReason.AlreadyRented, false)]
    [InlineData(ReportReason.Other, false)]
    public void Money_threats_insults_and_sexual_content_are_urgent(ReportReason reason, bool urgent)
    {
        var c = ReportCase.Open(Guid.CreateVersion7(), ReportSubjectKind.Conversation, Guid.CreateVersion7(), Owner, Now, Normal);
        c.Add(reason, Now, Urgent, Normal);
        Assert.Equal(urgent, c.IsUrgent);
        Assert.Equal(Now + (urgent ? Urgent : Normal), c.DueAt);
    }

    [Fact]
    public void Closed_cases_cannot_change_and_nobody_decides_a_case_about_themselves()
    {
        var c = ReportCase.Open(Guid.CreateVersion7(), ReportSubjectKind.Listing, Guid.CreateVersion7(), Owner, Now, Normal);
        c.Add(ReportReason.Offensive, Now, Urgent, Normal);
        Assert.Equal("admin.own_case", Assert.Throws<AdminDomainException>(() => c.Dismiss(Owner, null, Now)).Code);

        c.Resolve(Moderator, CaseOutcome.ContentRemoved, "  Removed the ad. ", Now);
        Assert.Equal(CaseStatus.Resolved, c.Status);
        Assert.Equal("Removed the ad.", c.Note);
        Assert.False(c.IsOverdue(Now.AddDays(10)));
        Assert.Equal("admin.case_closed", Assert.Throws<AdminDomainException>(() => c.Dismiss(Moderator, null, Now)).Code);
        Assert.Equal("admin.case_closed", Assert.Throws<AdminDomainException>(() => c.Add(ReportReason.Scam, Now, Urgent, Normal)).Code);
    }

    [Theory]
    [InlineData(ReportSubjectKind.Listing, ReportReason.Harassment, false)]
    [InlineData(ReportSubjectKind.Listing, ReportReason.AlreadyRented, true)]
    [InlineData(ReportSubjectKind.WantedRequest, ReportReason.Discriminatory, true)]
    [InlineData(ReportSubjectKind.Conversation, ReportReason.WrongInformation, false)]
    [InlineData(ReportSubjectKind.Conversation, ReportReason.Harassment, true)]
    [InlineData(ReportSubjectKind.Conversation, ReportReason.Danger, true)]
    [InlineData(ReportSubjectKind.Listing, ReportReason.Danger, true)]
    public void Each_subject_has_its_own_reasons(ReportSubjectKind kind, ReportReason reason, bool allowed)
    {
        var c = ReportCase.Open(Guid.CreateVersion7(), kind, Guid.CreateVersion7(), Owner, Now, Normal);
        Guid? source = kind == ReportSubjectKind.Conversation ? Guid.CreateVersion7() : null;
        if (allowed)
        {
            Assert.Equal(reason, UserReport.Create(Guid.CreateVersion7(), c, Reporter, reason, null, source, Now).Reason);
        }
        else
        {
            Assert.Equal("report.reason_invalid", Assert.Throws<AdminDomainException>(() => UserReport.Create(Guid.CreateVersion7(), c, Reporter, reason, null, source, Now)).Code);
        }
    }

    [Fact]
    public void Reports_refuse_the_owner_bad_text_and_a_missing_source_and_can_forget_the_reporter()
    {
        var c = ReportCase.Open(Guid.CreateVersion7(), ReportSubjectKind.Listing, Guid.CreateVersion7(), Owner, Now, Normal);
        Assert.Equal("report.own_content", Assert.Throws<AdminDomainException>(() => UserReport.Create(Guid.CreateVersion7(), c, Owner, ReportReason.Scam, null, null, Now)).Code);
        Assert.Equal("report.source_invalid", Assert.Throws<AdminDomainException>(() => UserReport.Create(Guid.CreateVersion7(), c, Reporter, ReportReason.Scam, null, Guid.CreateVersion7(), Now)).Code);
        Assert.Equal("report.details_too_long", Assert.Throws<AdminDomainException>(() => UserReport.Create(Guid.CreateVersion7(), c, Reporter, ReportReason.Scam, new string('a', 501), null, Now)).Code);
        Assert.Equal("report.details_invalid_characters", Assert.Throws<AdminDomainException>(() => UserReport.Create(Guid.CreateVersion7(), c, Reporter, ReportReason.Scam, "bad\u202Etext", null, Now)).Code);

        var report = UserReport.Create(Guid.CreateVersion7(), c, Reporter, ReportReason.Scam, "ကြော်ငြာ အတု — asks for a deposit first", null, Now);
        Assert.Equal(Reporter, report.ReporterId);
        report.ForgetReporter();
        Assert.Null(report.ReporterId);
    }

    [Fact]
    public void Suspensions_need_another_administrator_and_lift_once()
    {
        Assert.Equal("admin.self", Assert.Throws<AdminDomainException>(() => Suspension.Create(Guid.CreateVersion7(), Moderator, SuspensionReason.Scam, null, Moderator, Now)).Code);
        var s = Suspension.Create(Guid.CreateVersion7(), Owner, SuspensionReason.FakeListings, "Three fake ads.", Moderator, Now);
        Assert.True(s.IsActive);
        Assert.Equal("admin.self", Assert.Throws<AdminDomainException>(() => s.Lift(Owner, null, Now)).Code);
        s.Lift(Moderator, "Appeal accepted.", Now.AddDays(1));
        Assert.False(s.IsActive);
        Assert.Equal("admin.not_suspended", Assert.Throws<AdminDomainException>(() => s.Lift(Moderator, null, Now)).Code);
    }

    [Theory]
    [InlineData(CaseOutcome.ContentRemoved, "content_removed")]
    [InlineData(ReportReason.WrongInformation, "wrong_information")]
    [InlineData(ReportReason.Danger, "danger")]
    [InlineData(SuspensionReason.FakeListings, "fake_listings")]
    public void Codes_are_snake_case_both_ways(object value, string code)
    {
        var text = value switch
        {
            CaseOutcome o => AdminCodes.Of(o),
            ReportReason r => AdminCodes.Of(r),
            SuspensionReason s => AdminCodes.Of(s),
            _ => throw new ArgumentOutOfRangeException(nameof(value)),
        };
        Assert.Equal(code, text);
        Assert.Equal(value, value switch
        {
            CaseOutcome => (object?)AdminCodes.Parse<CaseOutcome>(code),
            ReportReason => AdminCodes.Parse<ReportReason>(code),
            _ => AdminCodes.Parse<SuspensionReason>(code),
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Scam")]
    [InlineData("0")]
    [InlineData("scam ")]
    [InlineData("not_a_reason")]
    public void Unknown_codes_parse_to_null(string? code) => Assert.Null(AdminCodes.Parse<ReportReason>(code));

    [Fact]
    public void The_audit_chain_links_every_entry_and_detects_any_change()
    {
        var first = AuditEntry.Append(null, Record("listing.approved", "listing"), Now.AddTicks(7));
        var second = AuditEntry.Append(first, Record("account.suspended", "account", "scam", "Asked for deposits."), Now.AddMinutes(1));
        var third = AuditEntry.Append(second, Record("case.dismissed", "case"), Now.AddMinutes(2));

        Assert.Equal(1, first.Sequence);
        Assert.Equal(AuditEntry.GenesisHash, first.PreviousHash);
        Assert.Equal(first.Hash, second.PreviousHash);
        Assert.Equal(0, first.OccurredAt.UtcTicks % 10); // kept to the microsecond, as PostgreSQL stores it
        Assert.Equal("admin,moderator", first.ActorRoles);
        Assert.Matches("^[0-9a-f]{64}$", third.Hash);
        Assert.True(first.Follows(null) && second.Follows(first) && third.Follows(second));
        Assert.False(third.Follows(first)); // a removed entry
        Assert.False(second.Follows(null)); // reordered

        // A changed field no longer matches its hash.
        typeof(AuditEntry).GetProperty(nameof(AuditEntry.Reason))!.SetValue(second, "spam");
        Assert.False(second.Follows(first));
    }

    [Theory]
    [InlineData("Listing.Approved", "listing", "1")]
    [InlineData("listing.approved", "Listing", "1")]
    [InlineData("listing.approved", "listing", "a b")]
    [InlineData("listing.approved", "listing", "")]
    public void Malformed_audit_records_are_refused(string action, string kind, string target) =>
        Assert.StartsWith("audit.", Assert.Throws<AdminDomainException>(() => AuditEntry.Append(null, new AuditRecord(Moderator, ["admin"], action, kind, target), Now)).Code);

    [Fact]
    public void The_report_event_is_parsed_strictly()
    {
        var reportId = Guid.CreateVersion7();
        var parsed = AdminEvents.Parse(Event("harassment", Reporter, Owner, reportId));
        Assert.NotNull(parsed);
        Assert.Equal(reportId, parsed.ReportId);
        Assert.Equal(ReportReason.Harassment, parsed.Reason);

        Assert.Null(AdminEvents.Parse(Encoding.UTF8.GetBytes("""{"eventType":"messaging.message_sent","eventVersion":1}""")));
        Assert.Throws<InvalidAdminEventException>(() => AdminEvents.Parse(Event("wrong_information", Reporter, Owner, reportId)));
        Assert.Throws<InvalidAdminEventException>(() => AdminEvents.Parse(Event("spam", Owner, Owner, reportId)));
        Assert.Throws<InvalidAdminEventException>(() => AdminEvents.Parse(Encoding.UTF8.GetBytes("not json")));
        Assert.Throws<InvalidAdminEventException>(() => AdminEvents.Parse(Encoding.UTF8.GetBytes("""{"eventType":"messaging.report_filed","eventVersion":1,"data":{}}""")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("***")]
    [InlineData("MnwxfGFi")] // "2|1|ab": priority out of range
    public void Bad_cursors_are_refused(string cursor) => Assert.Null(AdminService.ReadCursor(cursor));

    internal static AuditRecord Record(string action, string kind, string? reason = null, string? details = null) =>
        new(Moderator, ["moderator", "admin", "moderator", "Bad Role"], action, kind, Guid.CreateVersion7().ToString(), reason, details, "corr-1");

    internal static byte[] Event(string reason, Guid reporter, Guid reported, Guid reportId) => Encoding.UTF8.GetBytes($$"""
        {"eventId":"{{Guid.CreateVersion7()}}","eventType":"messaging.report_filed","eventVersion":1,"data":{
          "reportId":"{{reportId}}","conversationId":"{{Guid.CreateVersion7()}}","reporterId":"{{reporter}}","reportedUserId":"{{reported}}",
          "reason":"{{reason}}","createdAt":"2026-12-21T09:00:00Z"
        }
        }
        """);
}

/// <summary>The service against in-memory ports.</summary>
public sealed partial class AdminServiceTests
{
    private static readonly AdminActor Admin = new(Guid.CreateVersion7(), ["admin"], "corr-1");
    private readonly FakeRepository _repository = new();
    private readonly FakeSubjects _subjects = new();
    private readonly FakeMembers _members = new();
    private readonly FakeAccounts _accounts = new();
    private readonly TestClock _clock = new(new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero));
    private readonly AdminOptions _options = new() { ReportsPerDay = 3, QueuePageSize = 10 };

    private readonly FakeAppealRepository _appeals;

    public AdminServiceTests() => _appeals = new FakeAppealRepository(_repository);

    private AdminService Service => new(_repository, new FakeUnitOfWork(), _subjects, _members, _accounts, _appeals, _options, _clock);

    [Fact]
    public async Task Reports_join_one_open_case_per_subject_and_repeating_changes_nothing()
    {
        var owner = Guid.CreateVersion7();
        var listing = _subjects.AddListing(owner);
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();

        Assert.True(await Service.FileReportAsync(first, ReportSubjectKind.Listing, listing, ReportReason.WrongInformation, null, default));
        Assert.False(await Service.FileReportAsync(first, ReportSubjectKind.Listing, listing, ReportReason.Scam, null, default));
        Assert.True(await Service.FileReportAsync(second, ReportSubjectKind.Listing, listing, ReportReason.Scam, "Asked for a deposit by bank transfer.", default));

        var c = Assert.Single(_repository.Cases);
        Assert.Equal(2, c.ReportCount);
        Assert.True(c.IsUrgent);
        Assert.Equal(2, _repository.Reports.Count);

        // Once the case is closed, a new report opens a new case.
        await Service.DismissCaseAsync(Admin, c.Id, null, default);
        Assert.True(await Service.FileReportAsync(first, ReportSubjectKind.Listing, listing, ReportReason.Offensive, null, default));
        Assert.Equal(2, _repository.Cases.Count);
    }

    [Fact]
    public async Task Reports_are_refused_for_own_hidden_or_conversation_subjects_restricted_members_and_past_the_daily_limit()
    {
        var reporter = Guid.CreateVersion7();
        var own = _subjects.AddListing(reporter);
        Assert.Equal("report.own_content", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.FileReportAsync(reporter, ReportSubjectKind.Listing, own, ReportReason.Scam, null, default))).Code);
        Assert.Equal("report.subject_not_found", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.FileReportAsync(reporter, ReportSubjectKind.WantedRequest, own, ReportReason.Scam, null, default))).Code);
        Assert.Equal("report.source_invalid", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.FileReportAsync(reporter, ReportSubjectKind.Conversation, own, ReportReason.Scam, null, default))).Code);

        for (var i = 0; i < _options.ReportsPerDay; i++)
        {
            Assert.True(await Service.FileReportAsync(reporter, ReportSubjectKind.Listing, _subjects.AddListing(Guid.CreateVersion7()), ReportReason.Other, null, default));
        }

        Assert.Equal("report.daily_limit", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.FileReportAsync(reporter, ReportSubjectKind.Listing, _subjects.AddListing(Guid.CreateVersion7()), ReportReason.Other, null, default))).Code);
        _clock.Advance(TimeSpan.FromDays(1));
        Assert.True(await Service.FileReportAsync(reporter, ReportSubjectKind.Listing, _subjects.AddListing(Guid.CreateVersion7()), ReportReason.Other, null, default));

        _members.Restricted.Add(reporter);
        Assert.Equal("report.account_restricted", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.FileReportAsync(reporter, ReportSubjectKind.Listing, _subjects.AddListing(Guid.CreateVersion7()), ReportReason.Other, null, default))).Code);
    }

    [Fact]
    public async Task A_hidden_ad_can_be_reported_only_by_people_who_had_contact_about_it()
    {
        var owner = Guid.CreateVersion7();
        var listing = _subjects.AddListing(owner, visible: false);
        var contacted = Guid.CreateVersion7();
        _subjects.Contacted.Add((contacted, listing));

        Assert.True(await Service.FileReportAsync(contacted, ReportSubjectKind.Listing, listing, ReportReason.Scam, null, default));
        Assert.Equal(owner, Assert.Single(_repository.Cases).ReportedUserId);
        Assert.Equal("report.subject_not_found", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.FileReportAsync(Guid.CreateVersion7(), ReportSubjectKind.Listing, listing, ReportReason.Scam, null, default))).Code);
        Assert.Equal("report.own_content", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.FileReportAsync(owner, ReportSubjectKind.Listing, listing, ReportReason.Scam, null, default))).Code);
    }

    [Fact]
    public async Task Message_reports_are_ingested_once_by_their_source_id()
    {
        var report = new MessageReportFiled(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), ReportReason.Harassment, _clock.GetUtcNow());
        Assert.True(await Service.IngestMessageReportAsync(report, default));
        Assert.False(await Service.IngestMessageReportAsync(report, default));
        var stored = Assert.Single(_repository.Reports);
        Assert.Equal(report.ReportId, stored.SourceReportId);
        Assert.Equal(ReportSubjectKind.Conversation, Assert.Single(_repository.Cases).SubjectKind);
    }

    [Fact]
    public async Task Case_decisions_are_audited_and_the_queue_pages_by_priority()
    {
        for (var i = 0; i < 12; i++)
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            await Service.FileReportAsync(Guid.CreateVersion7(), ReportSubjectKind.Listing, _subjects.AddListing(Guid.CreateVersion7()), i == 11 ? ReportReason.Scam : ReportReason.Other, null, default);
        }

        var page = await Service.ListCasesAsync(CaseStatus.Open, null, null, default);
        Assert.Equal(10, page.Items.Count);
        Assert.True(page.Items[0].IsUrgent);
        Assert.NotNull(page.NextCursor);
        var rest = await Service.ListCasesAsync(CaseStatus.Open, null, page.NextCursor, default);
        Assert.Equal(2, rest.Items.Count);
        Assert.Null(rest.NextCursor);
        Assert.Empty(page.Items.Select(c => c.Id).Intersect(rest.Items.Select(c => c.Id)));
        Assert.Equal("admin.invalid_cursor", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.ListCasesAsync(CaseStatus.Open, null, "@@", default))).Code);

        var resolved = await Service.ResolveCaseAsync(Admin, page.Items[0].Id, CaseOutcome.ContentRemoved, "Removed.", default);
        Assert.Equal(CaseStatus.Resolved, resolved!.Status);
        Assert.Null(await Service.ResolveCaseAsync(Admin, Guid.CreateVersion7(), CaseOutcome.OtherAction, null, default));
        var entry = Assert.Single(_repository.Audit);
        Assert.Equal(("case.resolved", "case", "content_removed", "Removed.", "corr-1"), (entry.Action, entry.TargetKind, entry.Reason, entry.Details, entry.CorrelationId));
        Assert.Equal(new CaseCounts(11, 0, 0), await Service.CountOpenCasesAsync(default));
    }

    [Fact]
    public async Task A_suspension_is_recorded_and_audited_before_it_is_applied_and_retried_without_a_second_record()
    {
        var user = Guid.CreateVersion7();
        _accounts.Fail = true;
        await Assert.ThrowsAsync<AdminEnforcementException>(() => Service.SuspendAsync(Admin, user, SuspensionReason.Scam, "Deposits.", default));
        Assert.Single(_repository.Suspensions);
        Assert.Equal("account.suspended", Assert.Single(_repository.Audit).Action);

        _accounts.Fail = false;
        var again = await Service.SuspendAsync(Admin, user, SuspensionReason.Spam, null, default);
        Assert.False(again.Created);
        Assert.Equal(SuspensionReason.Scam, again.Suspension.Reason);
        Assert.Single(_repository.Suspensions);
        Assert.Equal([user], _accounts.Suspended);
        Assert.True(await Service.IsSuspendedAsync(user, default));
        Assert.Equal(1, await Service.CountActiveSuspensionsAsync(default));
    }

    [Fact]
    public async Task Lifting_turns_the_account_on_first_and_changes_the_record_only_when_that_worked()
    {
        var user = Guid.CreateVersion7();
        Assert.Null(await Service.LiftAsync(Admin, user, null, default));
        await Service.SuspendAsync(Admin, user, SuspensionReason.Harassment, null, default);

        _accounts.Fail = true;
        await Assert.ThrowsAsync<AdminEnforcementException>(() => Service.LiftAsync(Admin, user, "Appeal accepted.", default));
        Assert.True(await Service.IsSuspendedAsync(user, default));

        _accounts.Fail = false;
        var lifted = await Service.LiftAsync(Admin, user, "Appeal accepted.", default);
        Assert.False(lifted!.IsActive);
        Assert.Equal([user, user], _accounts.Lifted); // lifted again after the record, in case a suspend was re-applied meanwhile
        Assert.Equal(["account.suspended", "account.unsuspended"], _repository.Audit.Select(a => a.Action));
        Assert.Equal("admin.self", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.SuspendAsync(Admin, Admin.Id, SuspensionReason.Other, null, default))).Code);
    }

    [Fact]
    public async Task Only_a_super_admin_suspends_staff_nobody_suspends_a_super_admin_and_unknown_accounts_are_refused()
    {
        var moderator = Guid.CreateVersion7();
        var superAdmin = Guid.CreateVersion7();
        _accounts.Roles[moderator] = ["user", "moderator"];
        _accounts.Roles[superAdmin] = ["super_admin"];
        var missing = Guid.CreateVersion7();
        _accounts.Missing.Add(missing);

        Assert.Equal("admin.target_protected", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.SuspendAsync(Admin, moderator, SuspensionReason.Other, null, default))).Code);
        Assert.Equal("admin.target_protected", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.SuspendAsync(new AdminActor(Guid.CreateVersion7(), ["super_admin"], null), superAdmin, SuspensionReason.Other, null, default))).Code);
        Assert.Equal("admin.account_not_found", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.SuspendAsync(Admin, missing, SuspensionReason.Other, null, default))).Code);
        Assert.Empty(_repository.Suspensions);

        var root = new AdminActor(Guid.CreateVersion7(), ["super_admin"], null);
        Assert.True((await Service.SuspendAsync(root, moderator, SuspensionReason.Harassment, null, default)).Created);
        Assert.Equal("admin.target_protected", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.LiftAsync(Admin, moderator, null, default))).Code);
        Assert.NotNull(await Service.LiftAsync(root, moderator, null, default));
    }

    [Fact]
    public async Task A_moderator_does_not_decide_a_case_they_reported_and_opening_a_case_is_audited()
    {
        var moderatorAsMember = Guid.CreateVersion7();
        await Service.FileReportAsync(moderatorAsMember, ReportSubjectKind.Listing, _subjects.AddListing(Guid.CreateVersion7()), ReportReason.Scam, null, default);
        var caseId = Assert.Single(_repository.Cases).Id;
        var actor = new AdminActor(moderatorAsMember, ["moderator"], null);
        Assert.Equal("admin.own_case", (await Assert.ThrowsAsync<AdminDomainException>(() => Service.DismissCaseAsync(actor, caseId, null, default))).Code);

        Assert.NotNull(await Service.GetCaseAsync(Admin, caseId, default));
        Assert.Equal(("case.viewed", caseId.ToString()), (_repository.Audit[^1].Action, _repository.Audit[^1].TargetId));
        Assert.Null(await Service.GetCaseAsync(Admin, Guid.CreateVersion7(), default));
    }

    [Fact]
    public async Task Verification_walks_the_chain_in_batches_reports_the_first_broken_entry_and_is_itself_audited()
    {
        _options.AuditVerifyBatchSize = 100;
        for (var i = 0; i < 250; i++)
        {
            await Service.AuditAsync(AdminDomainTests.Record("listing.approved", "listing"), default);
        }

        var valid = await Service.VerifyAuditAsync(Admin, default);
        Assert.Equal(new AuditVerification(250, 250, true, null), valid);
        Assert.Equal(("audit.verified", "valid"), (_repository.Audit[^1].Action, _repository.Audit[^1].Reason));

        typeof(AuditEntry).GetProperty(nameof(AuditEntry.Details))!.SetValue(_repository.Audit[149], "edited");
        var broken = await Service.VerifyAuditAsync(Admin, default);
        Assert.False(broken.Valid);
        Assert.Equal(150, broken.FirstInvalidSequence);
        Assert.Equal(149, broken.LastSequence);
        Assert.Equal("broken", _repository.Audit[^1].Reason);

        var page = await Service.ListAuditAsync(null, null, null, default);
        Assert.Equal(_options.AuditPageSize, page.Items.Count);
        Assert.Equal(252, page.Items[0].Sequence);
        Assert.Equal(page.Items[^1].Sequence, page.NextBefore);
    }

    [Fact]
    public async Task Viewing_an_account_is_audited_and_deleting_one_forgets_it_as_a_reporter()
    {
        var reporter = Guid.CreateVersion7();
        await Service.FileReportAsync(reporter, ReportSubjectKind.Listing, _subjects.AddListing(Guid.CreateVersion7()), ReportReason.Other, null, default);
        var (suspensions, cases) = await Service.AccountRecordAsync(Admin, reporter, default);
        Assert.Empty(suspensions);
        Assert.Empty(cases);
        Assert.Equal(("account.viewed", reporter.ToString()), (_repository.Audit[0].Action, _repository.Audit[0].TargetId));

        Assert.Equal(1, await Service.ForgetReporterAsync(reporter, default));
        Assert.Null(Assert.Single(_repository.Reports).ReporterId);
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class FakeUnitOfWork : IAdminUnitOfWork
    {
        public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) => work(cancellationToken);
    }

    private sealed class FakeSubjects : IAdminSubjects
    {
        private readonly Dictionary<Guid, ReportSubject> _listings = [];

        public HashSet<(Guid User, Guid Subject)> Contacted { get; } = [];

        public Guid AddListing(Guid owner, bool visible = true)
        {
            var id = Guid.CreateVersion7();
            _listings[id] = new ReportSubject(owner, visible);
            return id;
        }

        public Task<ReportSubject?> FindListingAsync(Guid listingId, CancellationToken cancellationToken) =>
            Task.FromResult(_listings.GetValueOrDefault(listingId));

        public Task<bool> HasContactedAsync(Guid userId, ReportSubjectKind kind, Guid subjectId, CancellationToken cancellationToken) =>
            Task.FromResult(Contacted.Contains((userId, subjectId)));

        public Task<ReportSubject?> FindRequestAsync(Guid requestId, CancellationToken cancellationToken) => Task.FromResult<ReportSubject?>(null);
    }

    private sealed class FakeMembers : IAdminMembers
    {
        public HashSet<Guid> Restricted { get; } = [];

        public Task<bool> IsRestrictedAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Restricted.Contains(userId));
    }

    private sealed class FakeAccounts : IAdminAccountActions
    {
        public bool Fail { get; set; }

        public List<Guid> Suspended { get; } = [];

        public List<Guid> Lifted { get; } = [];

        public Dictionary<Guid, string[]> Roles { get; } = [];

        public HashSet<Guid> Missing { get; } = [];

        public Task<IReadOnlyList<string>?> RealmRolesAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>?>(Missing.Contains(userId) ? null : Roles.GetValueOrDefault(userId, ["user"]));

        public Task SuspendAsync(Guid userId, CancellationToken cancellationToken) => Run(Suspended, userId);

        public Task LiftAsync(Guid userId, CancellationToken cancellationToken) => Run(Lifted, userId);

        private Task Run(List<Guid> log, Guid userId)
        {
            if (Fail)
            {
                throw new HttpRequestException("Keycloak is unavailable.");
            }

            log.Add(userId);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeRepository : IAdminRepository
    {
        public List<ReportCase> Cases { get; } = [];

        public List<UserReport> Reports { get; } = [];

        public List<Suspension> Suspensions { get; } = [];

        public List<AuditEntry> Audit { get; } = [];

        public Task<ReportCase?> FindOpenCaseAsync(ReportSubjectKind kind, Guid subjectId, Guid reportedUserId, CancellationToken cancellationToken) =>
            Task.FromResult(Cases.SingleOrDefault(c => c.Status == CaseStatus.Open && c.SubjectKind == kind && c.SubjectId == subjectId && c.ReportedUserId == reportedUserId));

        public Task<ReportCase?> FindCaseAsync(Guid caseId, bool lockForUpdate, CancellationToken cancellationToken) => Task.FromResult(Cases.SingleOrDefault(c => c.Id == caseId));

        public Task<IReadOnlyList<UserReport>> ReportsOfCaseAsync(Guid caseId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UserReport>>([.. Reports.Where(r => r.CaseId == caseId)]);

        public Task<bool> HasOpenReportAsync(Guid reporterId, ReportSubjectKind kind, Guid subjectId, CancellationToken cancellationToken) =>
            Task.FromResult(Reports.Any(r => r.ReporterId == reporterId && r.SubjectKind == kind && r.SubjectId == subjectId && Cases.Single(c => c.Id == r.CaseId).Status == CaseStatus.Open));

        public Task<bool> SourceReportExistsAsync(Guid sourceReportId, CancellationToken cancellationToken) => Task.FromResult(Reports.Any(r => r.SourceReportId == sourceReportId));

        public Task<int> CountContentReportsSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult(Reports.Count(r => r.ReporterId == reporterId && r.SubjectKind != ReportSubjectKind.Conversation && r.CreatedAt > since));

        public Task<IReadOnlyList<ReportCase>> ListCasesAsync(CaseStatus status, ReportSubjectKind? kind, CaseCursor? after, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ReportCase>>([.. Cases
                .Where(c => c.Status == status && (kind is null || c.SubjectKind == kind))
                .OrderBy(c => c.Priority).ThenBy(c => c.OpenedAt).ThenBy(c => c.Id)
                .Where(c => after is null || (c.Priority, c.OpenedAt, c.Id).CompareTo((after.Priority, after.OpenedAt, after.Id)) > 0)
                .Take(limit)]);

        public Task<CaseCounts> CountOpenCasesAsync(DateTimeOffset now, CancellationToken cancellationToken)
        {
            var open = Cases.Where(c => c.Status == CaseStatus.Open).ToList();
            return Task.FromResult(new CaseCounts(open.Count, open.Count(c => c.IsUrgent), open.Count(c => c.IsOverdue(now))));
        }

        public Task<IReadOnlyList<ReportCase>> CasesAboutAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ReportCase>>([.. Cases.Where(c => c.ReportedUserId == userId).Take(limit)]);

        public Task<Suspension?> FindActiveSuspensionAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Suspensions.SingleOrDefault(s => s.UserId == userId && s.IsActive));

        public Task<IReadOnlyList<Suspension>> SuspensionsOfAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Suspension>>([.. Suspensions.Where(s => s.UserId == userId)]);

        public Task<int> CountActiveSuspensionsAsync(CancellationToken cancellationToken) => Task.FromResult(Suspensions.Count(s => s.IsActive));

        public Task LockAsync(Guid key, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task LockAuditAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<AuditEntry?> LastAuditAsync(CancellationToken cancellationToken) => Task.FromResult(Audit.LastOrDefault());

        public Task<IReadOnlyList<AuditEntry>> AuditPageAsync(long? beforeSequence, Guid? actorId, string? targetId, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>([.. Audit.Where(a => (beforeSequence is null || a.Sequence < beforeSequence) && (actorId is null || a.ActorId == actorId) && (targetId is null || a.TargetId == targetId))
                .OrderByDescending(a => a.Sequence).Take(limit)]);

        public Task<IReadOnlyList<AuditEntry>> AuditFromAsync(long afterSequence, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>([.. Audit.Where(a => a.Sequence > afterSequence).OrderBy(a => a.Sequence).Take(limit)]);

        public Task<(IReadOnlyDictionary<DateOnly, int> PerDay, IReadOnlyList<ReasonReports> ByReason)> CountReportsAsync(DateTimeOffset start, DateTimeOffset until, string timeZone, CancellationToken cancellationToken) => throw new NotSupportedException(); // AdminApiTests

        public Task<AdRulesVersion?> LatestAdRulesAsync(CancellationToken cancellationToken) => throw new NotSupportedException(); // AdminApiTests

        public void Add(AdRulesVersion rules) => throw new NotSupportedException();

        public Task<AiSettingsVersion?> LatestAiSettingsAsync(CancellationToken cancellationToken) => throw new NotSupportedException(); // AiApiTests

        public void Add(AiSettingsVersion settings) => throw new NotSupportedException();

        public Task<int> ForgetReporterAsync(Guid userId, CancellationToken cancellationToken)
        {
            var mine = Reports.Where(r => r.ReporterId == userId).ToList();
            mine.ForEach(r => r.ForgetReporter());
            return Task.FromResult(mine.Count);
        }

        public void Add(ReportCase reportCase) => Cases.Add(reportCase);

        public void Add(UserReport report) => Reports.Add(report);

        public void Add(Suspension suspension) => Suspensions.Add(suspension);

        public void Add(AuditEntry entry) => Audit.Add(entry);
    }
}

/// <summary>The one-way code of blocked e-mail addresses (Phase 21, ADR-0019).</summary>
public sealed class BlockedIdentityOptionsTests
{
    private static string Key(byte fill, int length = 32) => Convert.ToBase64String(Enumerable.Repeat(fill, length).ToArray());

    [Fact]
    public void The_code_ignores_case_and_spaces_and_depends_on_the_key()
    {
        var options = new BlockedIdentityOptions { Key = Key(1) };
        var code = options.HashOf("person@example.test");
        Assert.Equal(code, options.HashOf(" Person@Example.TEST "));
        Assert.Equal(code, options.HashOf("person+again@example.test"));
        Assert.NotEqual(code, options.HashOf("per.son@example.test")); // dots matter outside Gmail
        Assert.Equal(options.HashOf("aye.aye@gmail.com"), options.HashOf("ayeaye+2@googlemail.com"));
        Assert.NotEqual(code, options.HashOf("person2@example.test"));
        Assert.NotEqual(code, new BlockedIdentityOptions { Key = Key(2) }.HashOf("person@example.test"));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("not base64!", false)]
    [InlineData("c2hvcnQ=", false)]
    public void A_key_must_be_long_enough(string? key, bool valid)
    {
        var options = new BlockedIdentityOptions { Key = key };
        Assert.Equal(valid, !options.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(options)).Any());
        Assert.False(options.Enabled && valid);
    }
}
