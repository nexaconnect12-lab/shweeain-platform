using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Tests;

/// <summary>Appeals (ADR-0025) against the same in-memory ports.</summary>
public sealed partial class AdminServiceTests
{
    private static readonly AdminActor Moderator = new(Guid.CreateVersion7(), ["moderator"], "corr-2");
    private static readonly Func<AppealSubjectKind, bool> Anything = _ => true;

    private readonly FakeAppealSubjects _removed = new();

    private AppealService Appeals => new(_appeals, _repository, new FakeUnitOfWork(), _removed, _members, Service, _options, _clock);

    [Fact]
    public async Task A_removal_is_appealed_once_within_the_time_limit_and_only_by_its_owner()
    {
        var owner = Guid.CreateVersion7();
        var ad = await RemovedAdAsync(owner);
        var state = await Appeals.GetStateAsync(owner, AppealSubjectKind.Listing, ad, default);
        Assert.Equal(("scam", true, _clock.GetUtcNow().AddDays(30)), (state!.Reason, state.CanAppeal, state.AppealUntil!.Value));

        var stranger = Guid.CreateVersion7();
        Assert.Null(await Appeals.GetStateAsync(stranger, AppealSubjectKind.Listing, ad, default));
        Assert.Equal("appeal.subject_not_found", await CodeAsync(() => Appeals.FileAsync(stranger, AppealSubjectKind.Listing, ad, "Mine", default)));
        Assert.Equal("appeal.explanation_required", await CodeAsync(() => Appeals.FileAsync(owner, AppealSubjectKind.Listing, ad, "  ", default)));
        Assert.Equal("appeal.explanation_too_long", await CodeAsync(() => Appeals.FileAsync(owner, AppealSubjectKind.Listing, ad, new string('x', 1001), default)));
        _members.Restricted.Add(owner);
        Assert.Equal("appeal.account_restricted", await CodeAsync(() => Appeals.FileAsync(owner, AppealSubjectKind.Listing, ad, "Why", default)));
        _members.Restricted.Clear();

        _clock.Advance(TimeSpan.FromDays(30) - TimeSpan.FromSeconds(1));
        var filed = await Appeals.FileAsync(owner, AppealSubjectKind.Listing, ad, " It is my own flat. ", default);
        Assert.Equal(("It is my own flat.", false, AppealStatus.Open), (filed.Appeal!.Explanation, filed.CanAppeal, filed.Appeal.Status));
        Assert.Equal("appeal.already_made", await CodeAsync(() => Appeals.FileAsync(owner, AppealSubjectKind.Listing, ad, "Again", default)));
        Assert.Equal(new AppealCounts(1, 0), await Appeals.CountOpenAsync(default));

        var late = await RemovedAdAsync(owner);
        _clock.Advance(TimeSpan.FromDays(30));
        Assert.False((await Appeals.GetStateAsync(owner, AppealSubjectKind.Listing, late, default))!.CanAppeal);
        Assert.Equal("appeal.window_closed", await CodeAsync(() => Appeals.FileAsync(owner, AppealSubjectKind.Listing, late, "Late", default)));
        Assert.Equal(new AppealCounts(1, 1), await Appeals.CountOpenAsync(default));
    }

    [Fact]
    public async Task Without_an_audit_entry_nobody_knows_who_decided_so_there_is_no_appeal()
    {
        var owner = Guid.CreateVersion7();
        var ad = Guid.CreateVersion7();
        _removed.Owners[ad] = owner;
        Assert.Equal(new AppealState(null, null, null, false, null), await Appeals.GetStateAsync(owner, AppealSubjectKind.Listing, ad, default));
        Assert.Equal("appeal.subject_not_found", await CodeAsync(() => Appeals.FileAsync(owner, AppealSubjectKind.Listing, ad, "Why", default)));
    }

    [Fact]
    public async Task Somebody_else_decides_and_accepting_brings_the_ad_back()
    {
        var owner = Guid.CreateVersion7();
        var ad = await RemovedAdAsync(owner);
        var id = (await Appeals.FileAsync(owner, AppealSubjectKind.Listing, ad, "It is my own flat.", default)).Appeal!.Id;

        Assert.Null(await Appeals.DecideAsync(Admin, Guid.CreateVersion7(), true, null, Anything, default));
        Assert.Equal("appeal.same_decider", await CodeAsync(() => Appeals.DecideAsync(Moderator, id, true, null, Anything, default)));
        Assert.Equal("admin.own_case", await CodeAsync(() => Appeals.DecideAsync(new AdminActor(owner, ["admin"], null), id, true, null, Anything, default)));
        Assert.Equal("appeal.not_permitted", await CodeAsync(() => Appeals.DecideAsync(Admin, id, true, null, _ => false, default)));
        Assert.Empty(_removed.Restored);

        var accepted = await Appeals.DecideAsync(Admin, id, true, "Checked the lease.", Anything, default);
        Assert.Equal((AppealStatus.Accepted, Admin.Id, "Checked the lease."), (accepted!.Status, accepted.ClosedBy!.Value, accepted.Note));
        Assert.Equal([ad], _removed.Restored);
        var entry = _repository.Audit[^1];
        Assert.Equal(("appeal.accepted", "listing", ad.ToString(), $"appeal={id}; Checked the lease."), (entry.Action, entry.TargetKind, entry.TargetId, entry.Details));
        Assert.Equal("appeal.closed", await CodeAsync(() => Appeals.DecideAsync(Admin, id, false, null, Anything, default)));

        // A later removal is another decision, with an appeal of its own.
        _clock.Advance(TimeSpan.FromDays(1));
        await RemovedAdAsync(owner, ad);
        Assert.True((await Appeals.GetStateAsync(owner, AppealSubjectKind.Listing, ad, default))!.CanAppeal);
        var second = await Appeals.FileAsync(owner, AppealSubjectKind.Listing, ad, "Again wrong.", default);
        Assert.Equal(AppealStatus.Declined, (await Appeals.DecideAsync(Admin, second.Appeal!.Id, false, null, Anything, default))!.Status);
        Assert.Equal([ad], _removed.Restored);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_appeal_about_an_ad_that_is_gone_is_closed(bool accept)
    {
        var owner = Guid.CreateVersion7();
        var ad = await RemovedAdAsync(owner);
        var id = (await Appeals.FileAsync(owner, AppealSubjectKind.Listing, ad, "Why", default)).Appeal!.Id;
        _removed.Owners.Remove(ad);
        Assert.Equal(AppealStatus.Closed, (await Appeals.DecideAsync(Admin, id, accept, null, Anything, default))!.Status);
        Assert.Equal("appeal.closed", _repository.Audit[^1].Action);
    }

    [Fact]
    public async Task An_emailed_appeal_against_a_suspension_is_recorded_by_staff_and_accepting_lifts_it()
    {
        var user = Guid.CreateVersion7();
        var (today, tomorrow) = (_clock.GetUtcNow().Date, _clock.GetUtcNow().Date.AddDays(1));
        Task<Appeal> RecordAsync(DateTime from, DateTime until) => Appeals.RecordForSuspensionAsync(Moderator, user, "I was hacked.", new(from, TimeSpan.Zero), new(until, TimeSpan.Zero), default);

        Assert.Equal("admin.not_suspended", await CodeAsync(() => RecordAsync(today, tomorrow)));
        await Service.SuspendAsync(Admin, user, SuspensionReason.Scam, null, default);
        Assert.Equal("appeal.received_invalid", await CodeAsync(() => RecordAsync(today.AddDays(-1), today)));
        Assert.Equal("appeal.received_invalid", await CodeAsync(() => RecordAsync(tomorrow, tomorrow.AddDays(1))));

        // Written on time, recorded after the limit.
        _clock.Advance(TimeSpan.FromDays(40));
        Assert.Equal("appeal.window_closed", await CodeAsync(() => RecordAsync(today.AddDays(35), today.AddDays(36))));
        var appeal = await RecordAsync(today.AddDays(3), today.AddDays(4));
        Assert.Equal((AppealChannel.Email, Moderator.Id, Admin.Id, "scam"), (appeal.Channel, appeal.RecordedBy!.Value, appeal.DecisionBy, appeal.DecisionReason));
        Assert.Equal(("appeal.recorded", "account", user.ToString()), (_repository.Audit[^1].Action, _repository.Audit[^1].TargetKind, _repository.Audit[^1].TargetId));
        Assert.Equal("appeal.already_made", await CodeAsync(() => RecordAsync(today.AddDays(3), today.AddDays(4))));
        Assert.Equal("appeal.same_decider", await CodeAsync(() => Appeals.DecideAsync(Admin, appeal.Id, true, null, Anything, default)));

        var other = new AdminActor(Guid.CreateVersion7(), ["admin"], null);
        _accounts.Fail = true;
        await Assert.ThrowsAsync<AdminEnforcementException>(() => Appeals.DecideAsync(other, appeal.Id, true, null, Anything, default));
        Assert.Equal(AppealStatus.Open, appeal.Status);
        _accounts.Fail = false;
        Assert.Equal(AppealStatus.Accepted, (await Appeals.DecideAsync(other, appeal.Id, true, "Password was stolen.", Anything, default))!.Status);
        Assert.False(await Service.IsSuspendedAsync(user, default));
        Assert.Equal(("account.unsuspended", "appeal.accepted"), (_repository.Audit[^1].Action, _repository.Audit[^1].Reason));
    }

    [Fact]
    public async Task Declining_keeps_the_suspension_lifting_it_directly_closes_the_appeal_and_a_new_suspension_is_not_touched()
    {
        var (first, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var other = new AdminActor(Guid.CreateVersion7(), ["admin"], null);
        var day = new DateTimeOffset(_clock.GetUtcNow().Date, TimeSpan.Zero);
        async Task<Appeal> SuspendedAsync(Guid user)
        {
            await Service.SuspendAsync(Admin, user, SuspensionReason.Spam, null, default);
            return await Appeals.RecordForSuspensionAsync(Moderator, user, "Please look again.", day, day.AddDays(1), default);
        }

        var declined = await SuspendedAsync(first);
        Assert.Equal(AppealStatus.Declined, (await Appeals.DecideAsync(other, declined.Id, false, null, Anything, default))!.Status);
        Assert.True(await Service.IsSuspendedAsync(first, default));

        var overtaken = await SuspendedAsync(second);
        await Service.LiftAsync(Admin, second, null, default);
        Assert.Equal(AppealStatus.Closed, overtaken.Status);

        // An appeal left open against an earlier suspension does not lift the present one.
        typeof(Appeal).GetProperty(nameof(Appeal.Status))!.SetValue(overtaken, AppealStatus.Open);
        _clock.Advance(TimeSpan.FromHours(1));
        await Service.SuspendAsync(Admin, second, SuspensionReason.Scam, null, default);
        var lifts = _accounts.Lifted.Count;
        Assert.Equal(AppealStatus.Closed, (await Appeals.DecideAsync(other, overtaken.Id, true, null, Anything, default))!.Status);
        Assert.True(await Service.IsSuspendedAsync(second, default));
        Assert.Equal(lifts, _accounts.Lifted.Count);
        Assert.Equal("admin.self", await CodeAsync(() => Appeals.RecordForSuspensionAsync(new AdminActor(second, ["moderator"], null), second, "Me", day, day.AddDays(1), default)));
    }

    [Fact]
    public async Task The_list_pages_open_appeals_oldest_first_and_decided_ones_newest_first()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 12; i++)
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            var owner = Guid.CreateVersion7();
            ids.Add((await Appeals.FileAsync(owner, AppealSubjectKind.Listing, await RemovedAdAsync(owner), "Why", default)).Appeal!.Id);
        }

        var page = await Appeals.ListAsync(AppealStatus.Open, null, default);
        var rest = await Appeals.ListAsync(AppealStatus.Open, page.NextCursor, default);
        Assert.Equal(ids, page.Items.Concat(rest.Items).Select(a => a.Id));
        Assert.Null(rest.NextCursor);
        foreach (var bad in new[] { "", "@@", "1-2", "-1-" + Guid.Empty.ToString("N"), new string('9', 200) })
        {
            Assert.Equal("admin.invalid_cursor", await CodeAsync(() => Appeals.ListAsync(AppealStatus.Open, bad, default)));
        }
    }

    private static async Task<string> CodeAsync(Func<Task> action) => (await Assert.ThrowsAsync<AdminDomainException>(action)).Code;

    private async Task<Guid> RemovedAdAsync(Guid owner, Guid? existing = null)
    {
        var id = existing ?? Guid.CreateVersion7();
        _removed.Owners[id] = owner;
        await Service.AuditAsync(new AuditRecord(Moderator.Id, Moderator.Roles, AuditActions.ListingRemoved, "listing", id.ToString(), "scam"), default);
        return id;
    }

    private sealed class FakeAppealSubjects : IAppealSubjects
    {
        public Dictionary<Guid, Guid> Owners { get; } = [];

        public List<Guid> Restored { get; } = [];

        public Task<Guid?> FindRemovedOwnerAsync(AppealSubjectKind kind, Guid subjectId, CancellationToken cancellationToken) =>
            Task.FromResult(Owners.TryGetValue(subjectId, out var owner) ? owner : (Guid?)null);

        public Task<bool> RestoreAsync(AppealSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
        {
            if (!Owners.Remove(subjectId))
            {
                return Task.FromResult(false);
            }

            Restored.Add(subjectId);
            return Task.FromResult(true);
        }
    }

    private sealed class FakeAppealRepository(FakeRepository repository) : IAppealRepository
    {
        private readonly List<Appeal> _items = [];

        public void Add(Appeal appeal) => _items.Add(appeal);

        public Task<Appeal?> FindAsync(Guid id, bool lockForUpdate, CancellationToken cancellationToken) => Task.FromResult(_items.SingleOrDefault(a => a.Id == id));

        public Task<Appeal?> FindByDecisionAsync(AppealSubjectKind kind, Guid subjectId, DateTimeOffset decisionAt, CancellationToken cancellationToken) =>
            Task.FromResult(_items.SingleOrDefault(a => a.SubjectKind == kind && a.SubjectId == subjectId && a.DecisionAt == decisionAt));

        public Task<IReadOnlyList<Appeal>> ListAsync(AppealStatus status, AppealCursor? after, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Appeal>>([.. _items.Where(a => a.Status == status && (after is null || a.CreatedAt > after.CreatedAt)).OrderBy(a => a.CreatedAt).Take(limit)]);

        public Task<IReadOnlyList<Appeal>> OfUserAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Appeal>>([.. _items.Where(a => a.UserId == userId)]);

        public Task<AppealCounts> CountOpenAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(new AppealCounts(_items.Count(a => a.Status == AppealStatus.Open), _items.Count(a => a.IsOverdue(now))));

        public Task<AuditEntry?> LastAuditOfAsync(string action, string targetId, CancellationToken cancellationToken) =>
            Task.FromResult(repository.Audit.LastOrDefault(a => a.Action == action && a.TargetId == targetId));
    }
}
