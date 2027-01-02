using System.Text.Json;
using ShweEain.Profile.Application;
using ShweEain.Profile.Domain;

namespace ShweEain.Profile.Tests;

public sealed class DisplayNameTests
{
    [Theory]
    [InlineData("  Ko   Aung \t Min ", "Ko Aung Min")]
    [InlineData("မောင်မောင်", "မောင်မောင်")]
    [InlineData("A\u200CB", "A\u200CB")]
    [InlineData("Ko\u2028Aung", "Ko Aung")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Names_are_trimmed_and_white_space_joined(string? input, string? expected) =>
        Assert.Equal(expected, DisplayNames.Normalize(input, 50));

    [Theory]
    [InlineData("Ko\u0000Aung")]
    [InlineData("Ko\u0007Aung")]
    [InlineData("Ko\u202EAung")]
    [InlineData("Ko\uE000Aung")]
    public void Control_bidi_override_and_private_use_characters_are_refused(string input)
    {
        var ex = Assert.Throws<ProfileDomainException>(() => DisplayNames.Normalize(input, 50));
        Assert.Equal("profile.display_name_invalid", ex.Code);
    }

    [Fact]
    public void Length_counts_user_perceived_characters()
    {
        // Each Myanmar syllable below is several code points but one or two text elements.
        var syllables = string.Concat(Enumerable.Repeat("မ", 10));
        Assert.Equal(syllables, DisplayNames.Normalize(syllables, 10));
        var ex = Assert.Throws<ProfileDomainException>(() => DisplayNames.Normalize(syllables + "x", 10));
        Assert.Equal("profile.display_name_too_long", ex.Code);
    }

    [Fact]
    public void Decomposed_text_is_stored_composed()
    {
        Assert.Equal("caf\u00E9", DisplayNames.Normalize("cafe\u0301", 50));
    }
}

public sealed class UserProfileTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 2, 0, 0, TimeSpan.Zero);
    private static readonly Guid User = Guid.CreateVersion7();

    [Fact]
    public void A_new_profile_has_safe_defaults()
    {
        var profile = UserProfile.Create(User, Language.My, Now);
        Assert.Null(profile.DisplayName);
        Assert.Equal(Appearance.System, profile.Appearance);
        Assert.Equal(NotificationPreferences.Default, profile.Notifications);
        Assert.Null(profile.MarketingConsentAt);
        Assert.False(profile.DeletionPending);
        Assert.Throws<ProfileDomainException>(() => UserProfile.Create(Guid.Empty, Language.En, Now));
    }

    [Fact]
    public void Only_the_current_terms_can_be_accepted_and_the_first_time_is_kept()
    {
        var profile = UserProfile.Create(Guid.CreateVersion7(), Language.En, Now);
        Assert.Equal("profile.terms_outdated", Assert.Throws<ProfileDomainException>(() => profile.AcceptTerms(1, 2, Now)).Code);
        Assert.Equal("profile.terms_outdated", Assert.Throws<ProfileDomainException>(() => profile.AcceptTerms(0, 0, Now)).Code);
        Assert.Null(profile.TermsVersion);

        profile.AcceptTerms(1, 1, Now);
        profile.AcceptTerms(1, 1, Now.AddDays(1));
        Assert.Equal((1, Now), (profile.TermsVersion, profile.TermsAcceptedAt));
        profile.AcceptTerms(2, 2, Now.AddDays(2));
        Assert.Equal((2, Now.AddDays(2)), (profile.TermsVersion, profile.TermsAcceptedAt));
    }

    [Fact]
    public void Marketing_consent_keeps_its_first_time_and_can_be_withdrawn()
    {
        var profile = UserProfile.Create(User, Language.En, Now);
        profile.SetMarketingConsent(true, Now);
        profile.SetMarketingConsent(true, Now.AddDays(1));
        Assert.Equal(Now, profile.MarketingConsentAt);
        profile.SetMarketingConsent(false, Now.AddDays(2));
        Assert.Null(profile.MarketingConsentAt);
    }

    [Fact]
    public void Repeating_a_deletion_request_never_postpones_it()
    {
        var profile = UserProfile.Create(User, Language.En, Now);
        profile.RequestDeletion(Now, TimeSpan.FromDays(14));
        profile.RequestDeletion(Now.AddDays(10), TimeSpan.FromDays(14));
        Assert.Equal(Now.AddDays(14), profile.DeletionScheduledFor);
        Assert.False(profile.IsDeletionDue(Now.AddDays(14).AddTicks(-1)));
        Assert.True(profile.IsDeletionDue(Now.AddDays(14)));
    }

    [Fact]
    public void Deletion_can_be_cancelled_until_it_has_started()
    {
        var profile = UserProfile.Create(User, Language.En, Now);
        Assert.Equal("profile.no_deletion_pending", Assert.Throws<ProfileDomainException>(() => profile.CancelDeletion(Now)).Code);
        profile.RequestDeletion(Now, TimeSpan.FromDays(1));
        Assert.Equal("profile.deletion_not_due", Assert.Throws<ProfileDomainException>(() => profile.BeginDeletion(Now)).Code);
        profile.CancelDeletion(Now);
        Assert.False(profile.DeletionPending);

        profile.RequestDeletion(Now, TimeSpan.Zero);
        profile.BeginDeletion(Now.AddMinutes(1));
        profile.BeginDeletion(Now.AddMinutes(2));
        Assert.Equal(Now.AddMinutes(1), profile.DeletionStartedAt);
        Assert.Equal("profile.deletion_in_progress", Assert.Throws<ProfileDomainException>(() => profile.CancelDeletion(Now)).Code);
    }

    [Fact]
    public void A_recorded_failure_postpones_the_next_run_and_cancelling_resets_it()
    {
        var profile = UserProfile.Create(User, Language.En, Now);
        profile.RequestDeletion(Now, TimeSpan.Zero);
        profile.RecordDeletionFailure(Now, TimeSpan.FromMinutes(10));
        Assert.Equal(1, profile.DeletionAttempts);
        Assert.False(profile.IsDeletionDue(Now.AddMinutes(9)));
        Assert.True(profile.IsDeletionDue(Now.AddMinutes(10)));

        profile.MarkListingsHidden(Now);
        profile.CancelDeletion(Now);
        Assert.Equal((0, null, null), (profile.DeletionAttempts, profile.DeletionRetryAt, profile.DeletionListingsHiddenAt));
        profile.MarkListingsHidden(Now);
        Assert.Null(profile.DeletionListingsHiddenAt);
    }

    [Fact]
    public void A_user_cannot_block_themselves()
    {
        Assert.Equal("profile.block_self", Assert.Throws<ProfileDomainException>(() => UserBlock.Create(Guid.CreateVersion7(), User, User, null, Now)).Code);
    }
}

public sealed class ProfileServiceTests
{
    private static readonly Guid User = Guid.CreateVersion7();
    private static readonly Guid AdvertiserA = Guid.CreateVersion7();
    private static readonly Guid AdvertiserB = Guid.CreateVersion7();
    private static readonly Guid ListingA = Guid.CreateVersion7();
    private static readonly Guid ListingA2 = Guid.CreateVersion7();
    private static readonly Guid ListingB = Guid.CreateVersion7();
    private static readonly Guid OwnListing = Guid.CreateVersion7();

    private readonly FakeStore _store = new();
    private readonly FakeClosure _closure = new();
    private readonly FakeNotices _notices = new();
    private readonly MutableClock _clock = new(new DateTimeOffset(2026, 12, 18, 2, 0, 0, TimeSpan.Zero));

    private ProfileService Service(ProfileOptions? options = null) => new(
        _store, _store, new FakeListings(new() { [ListingA] = AdvertiserA, [ListingA2] = AdvertiserA, [ListingB] = AdvertiserB, [OwnListing] = User }),
        [_closure], _notices, options ?? new ProfileOptions(), _clock);

    [Fact]
    public async Task The_profile_is_created_on_first_use_in_the_configured_language()
    {
        var view = await Service(new ProfileOptions { DefaultLanguage = "en" }).GetAsync(User, default);
        Assert.Equal(Language.En, view.Language);
        Assert.Single(_store.Profiles);
    }

    [Fact]
    public async Task Updates_change_only_the_given_fields()
    {
        var service = Service();
        await service.UpdateAsync(User, new ProfileUpdate(SetDisplayName: true, DisplayName: " Ko  Aung ", Appearance: Appearance.Dark), default);
        var view = await service.UpdateAsync(User, new ProfileUpdate(Notifications: new NotificationPatch(null, false, null), MarketingConsent: true), default);
        Assert.Equal("Ko Aung", view.DisplayName);
        Assert.Equal(Appearance.Dark, view.Appearance);
        Assert.Equal(new NotificationPreferences(true, false, true), view.Notifications);
        Assert.NotNull(view.MarketingConsentAt);

        view = await service.UpdateAsync(User, new ProfileUpdate(SetDisplayName: true, DisplayName: null), default);
        Assert.Null(view.DisplayName);
    }

    [Fact]
    public async Task Blocking_publishes_the_full_list_with_a_rising_version_and_is_idempotent()
    {
        var service = Service();
        var first = await service.BlockAdvertiserAsync(User, ListingA, "corr-1", default);
        var again = await service.BlockAdvertiserAsync(User, ListingA2, null, default);
        await service.BlockAdvertiserAsync(User, ListingB, null, default);
        Assert.Equal(first.BlockId, again.BlockId);
        Assert.Equal(2, _store.Blocks.Count);

        Assert.Equal(2, _store.Outbox.Count);
        var last = Payload(_store.Outbox[^1]);
        Assert.Equal(ProfileEvents.BlocksChanged, _store.Outbox[^1].EventType);
        Assert.Equal(2, _store.Outbox[^1].AggregateVersion);
        Assert.Equal(new[] { AdvertiserA, AdvertiserB }.Order(), last.GetProperty("data").GetProperty("blockedUserIds").EnumerateArray().Select(e => e.GetGuid()));
        Assert.Equal("corr-1", Payload(_store.Outbox[0]).GetProperty("correlationId").GetString());

        Assert.True(await service.UnblockAsync(User, first.BlockId, null, default));
        Assert.False(await service.UnblockAsync(User, first.BlockId, null, default));
        var after = Payload(_store.Outbox[^1]);
        Assert.Equal(3, _store.Outbox[^1].AggregateVersion);
        Assert.Equal([AdvertiserB], after.GetProperty("data").GetProperty("blockedUserIds").EnumerateArray().Select(e => e.GetGuid()));

        var blocks = await service.ListBlocksAsync(User, default);
        Assert.Equal(ListingB, Assert.Single(blocks).ListingId);
    }

    [Fact]
    public async Task Blocking_needs_a_published_listing_of_someone_else_and_respects_the_limit()
    {
        var service = Service(new ProfileOptions { MaxBlocks = 1 });
        Assert.Equal("profile.listing_not_found", (await Assert.ThrowsAsync<ProfileDomainException>(() => service.BlockAdvertiserAsync(User, Guid.CreateVersion7(), null, default))).Code);
        Assert.Equal("profile.block_self", (await Assert.ThrowsAsync<ProfileDomainException>(() => service.BlockAdvertiserAsync(User, OwnListing, null, default))).Code);
        await service.BlockAdvertiserAsync(User, ListingA, null, default);
        Assert.Equal("profile.block_limit", (await Assert.ThrowsAsync<ProfileDomainException>(() => service.BlockAdvertiserAsync(User, ListingB, null, default))).Code);
    }

    [Fact]
    public async Task A_deletion_request_hides_listings_and_repeating_it_hides_them_again()
    {
        var service = Service(new ProfileOptions { DeletionGraceDays = 7 });
        var view = await service.RequestDeletionAsync(User, default);
        await service.RequestDeletionAsync(User, default);
        Assert.Equal(_clock.Now.AddDays(7), view.Deletion!.ScheduledFor);
        Assert.True(view.Deletion.ListingsHidden);
        Assert.Equal([User, User], _closure.Requested);
        Assert.Equal([(new DeletionNotice(User, Language.My, false), _clock.Now.AddDays(7), _clock.Now.AddDays(30))], _notices.Asked); // once
        await service.CancelDeletionAsync(User, default);
        Assert.Null((await service.GetAsync(User, default)).Deletion);
    }

    [Fact]
    public async Task Deletion_runs_only_when_due_closes_listings_before_the_identity_and_leaves_a_record()
    {
        var service = Service(new ProfileOptions { DeletionGraceDays = 1 });
        await service.BlockAdvertiserAsync(User, ListingA, null, default);
        await service.RequestDeletionAsync(User, default);
        var identity = new FakeIdentity(_closure);
        var deletion = new AccountDeletionService(_store, _store, _store, identity, [_closure], new NoAccountDeletionHold(), _notices, new ProfileOptions(), _clock);

        Assert.Equal(new DeletionRunResult(0, 0), await deletion.RunAsync(null, default));

        _clock.Now = _clock.Now.AddDays(1);
        Assert.Equal(new DeletionRunResult(1, 0), await deletion.RunAsync(null, default));
        Assert.Equal(["signed out", "closed", "identity", "closed"], _closure.Order);
        Assert.Equal([(new DeletionNotice(User, Language.My, false), "member@example.test")], _notices.Done);
        Assert.Empty(_store.Profiles);
        Assert.Empty(_store.Blocks);
        Assert.Single(_store.Deleted);
        var deleted = _store.Outbox[^1];
        Assert.Equal(ProfileEvents.AccountDeleted, deleted.EventType);
        Assert.Equal(2, deleted.AggregateVersion);

        // A token issued before the deletion cannot bring the profile back.
        Assert.Equal("profile.account_deleted", (await Assert.ThrowsAsync<ProfileDomainException>(() => service.GetAsync(User, default))).Code);
    }

    [Fact]
    public async Task A_failed_identity_deletion_keeps_the_profile_and_is_retried()
    {
        var service = Service(new ProfileOptions { DeletionGraceDays = 0 });
        await service.RequestDeletionAsync(User, default);
        var identity = new FakeIdentity(_closure) { FailNext = true };
        var deletion = new AccountDeletionService(_store, _store, _store, identity, [_closure], new NoAccountDeletionHold(), _notices, new ProfileOptions(), _clock);
        var failures = new List<(Guid User, int Attempts)>();

        Assert.Equal(new DeletionRunResult(0, 1), await deletion.RunAsync((user, _, attempts) => failures.Add((user, attempts)), default));
        Assert.Equal([(User, 1)], failures);
        Assert.Empty(_notices.Done); // nothing is confirmed before it is done
        Assert.Single(_store.Profiles);
        Assert.NotNull(_store.Profiles[0].DeletionStartedAt);
        Assert.Equal("profile.deletion_in_progress", (await Assert.ThrowsAsync<ProfileDomainException>(() => service.CancelDeletionAsync(User, default))).Code);

        // The failed account waits (DeletionCheckSeconds, doubling), so it cannot hold up other due accounts.
        Assert.Equal(new DeletionRunResult(0, 0), await deletion.RunAsync(null, default));
        _clock.Now = _clock.Now.AddSeconds(new ProfileOptions().DeletionCheckSeconds);
        Assert.Equal(new DeletionRunResult(1, 0), await deletion.RunAsync(null, default));
        Assert.Empty(_store.Profiles);
    }

    [Fact]
    public async Task A_failed_listing_hide_is_reported_and_retried_by_the_worker()
    {
        var service = Service(new ProfileOptions { DeletionGraceDays = 7 });
        _closure.FailRequests = 1;
        var view = await service.RequestDeletionAsync(User, default);
        Assert.False(view.Deletion!.ListingsHidden);
        Assert.Null(_store.Profiles[0].DeletionListingsHiddenAt);

        var deletion = new AccountDeletionService(_store, _store, _store, new FakeIdentity(_closure), [_closure], new NoAccountDeletionHold(), _notices, new ProfileOptions(), _clock);
        Assert.Equal(new DeletionRunResult(0, 0), await deletion.RunAsync(null, default));
        Assert.True((await service.GetAsync(User, default)).Deletion!.ListingsHidden);
        Assert.Equal(2, _closure.Requested.Count);

        // Once hidden, the worker leaves it alone.
        await deletion.RunAsync(null, default);
        Assert.Equal(2, _closure.Requested.Count);
    }

    [Theory]
    [InlineData(1, 300)]
    [InlineData(2, 600)]
    [InlineData(5, 4800)]
    [InlineData(20, 86_400)]
    [InlineData(1000, 86_400)]
    public void Retry_delays_double_up_to_a_day(int attempts, int expectedSeconds) =>
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), AccountDeletionService.RetryDelay(attempts, 300));

    [Fact]
    public async Task A_held_deletion_is_checked_again_later_ends_at_the_limit_and_never_stops_one_that_started()
    {
        var service = Service(new ProfileOptions { DeletionGraceDays = 0 });
        await service.RequestDeletionAsync(User, default);
        var requested = _clock.Now;
        var profile = _store.Profiles[0];
        var (recheck, longest) = (TimeSpan.FromHours(1), TimeSpan.FromDays(30));

        Assert.True(profile.HoldDeletion(requested, recheck, longest));
        Assert.False(profile.IsDeletionDue(requested.AddMinutes(59)));
        Assert.True(profile.IsDeletionDue(requested.AddHours(1)));
        Assert.True(profile.HoldDeletion(requested.AddDays(30).AddMinutes(-10), recheck, longest));
        Assert.True(profile.IsDeletionDue(requested.AddDays(30))); // not an hour later
        Assert.False(profile.HoldDeletion(requested.AddDays(30), recheck, longest));

        profile.BeginDeletion(requested.AddDays(30));
        Assert.False(profile.HoldDeletion(requested.AddDays(1), recheck, longest));
    }

    [Fact]
    public async Task Republishing_writes_every_block_list_with_a_newer_version()
    {
        var service = Service();
        var other = Guid.CreateVersion7();
        await service.BlockAdvertiserAsync(User, ListingA, null, default);
        await service.GetAsync(other, default);
        _store.Outbox.Clear();

        var written = await new ProfileBlockRepublisher(_store, _store, _store, _clock).RepublishAllAsync(1, default);

        Assert.Equal(2, written);
        var mine = Assert.Single(_store.Outbox, m => m.AggregateId == User);
        Assert.Equal(2, mine.AggregateVersion);
        Assert.Equal([AdvertiserA], Payload(mine).GetProperty("data").GetProperty("blockedUserIds").EnumerateArray().Select(e => e.GetGuid()));
        var theirs = Assert.Single(_store.Outbox, m => m.AggregateId == other);
        Assert.Empty(Payload(theirs).GetProperty("data").GetProperty("blockedUserIds").EnumerateArray());
    }

    private static JsonElement Payload(OutboxMessage message) => JsonDocument.Parse(message.Payload).RootElement;

    internal sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeListings(Dictionary<Guid, Guid> advertisers) : IListingAdvertiserLookup
    {
        public Task<Guid?> FindAdvertiserAsync(Guid listingId, CancellationToken cancellationToken) =>
            Task.FromResult(advertisers.TryGetValue(listingId, out var a) ? a : (Guid?)null);
    }

    private sealed class FakeNotices : IAccountDeletionNotices
    {
        public List<(DeletionNotice, DateTimeOffset, DateTimeOffset)> Asked { get; } = [];

        public List<(DeletionNotice, string)> Done { get; } = [];

        public void Requested(DeletionNotice notice, DateTimeOffset scheduledFor, DateTimeOffset latest) => Asked.Add((notice, scheduledFor, latest));

        public Task<string?> AddressAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<string?>("member@example.test");

        public void Finished(DeletionNotice notice, string address) => Done.Add((notice, address));
    }

    private sealed class FakeClosure : IAccountClosureParticipant
    {
        public List<Guid> Requested { get; } = [];

        public List<string> Order { get; } = [];

        public int FailRequests { get; set; }

        public Task OnDeletionRequestedAsync(Guid userId, CancellationToken cancellationToken)
        {
            Requested.Add(userId);
            if (FailRequests > 0)
            {
                FailRequests--;
                throw new InvalidOperationException("Listing changed at the same time");
            }

            return Task.CompletedTask;
        }

        public Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken)
        {
            Order.Add("closed");
            return Task.CompletedTask;
        }
    }

    private sealed class FakeIdentity(FakeClosure log) : IIdentityProviderAdmin
    {
        public bool FailNext { get; set; }

        public Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken)
        {
            if (FailNext)
            {
                FailNext = false;
                throw new InvalidOperationException("Keycloak down");
            }

            log.Order.Add("identity");
            return Task.CompletedTask;
        }

        public Task SignOutEverywhereAsync(Guid userId, CancellationToken cancellationToken)
        {
            log.Order.Add("signed out");
            return Task.CompletedTask;
        }
    }

    /// <summary>Repository and unit of work in memory; a failed command discards its changes (like a rolled-back transaction).</summary>
    internal sealed class FakeStore : IProfileRepository, IProfileUnitOfWork, IAdvertiserRepository
    {
        public List<UserProfile> Profiles { get; } = [];

        public List<UserBlock> Blocks { get; } = [];

        public List<DeletedAccount> Deleted { get; } = [];

        public List<OutboxMessage> Outbox { get; } = [];

        public List<AdvertiserProfile> Advertisers { get; } = [];

        public List<ContactMethod> Contacts { get; } = [];

        public List<DeclarationAcceptance> Acceptances { get; } = [];

        public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
        {
            var (profiles, blocks, deleted, outbox) = (Profiles.ToList(), Blocks.ToList(), Deleted.ToList(), Outbox.ToList());
            var (advertisers, contacts, acceptances) = (Advertisers.ToList(), Contacts.ToList(), Acceptances.ToList());
            try
            {
                return await work(cancellationToken);
            }
            catch
            {
                Restore(Profiles, profiles);
                Restore(Blocks, blocks);
                Restore(Deleted, deleted);
                Restore(Outbox, outbox);
                Restore(Advertisers, advertisers);
                Restore(Contacts, contacts);
                Restore(Acceptances, acceptances);
                throw;
            }

            static void Restore<TItem>(List<TItem> target, List<TItem> saved)
            {
                target.Clear();
                target.AddRange(saved);
            }
        }

        public Task<UserProfile?> FindAsync(Guid userId, bool lockForUpdate, CancellationToken cancellationToken) => Task.FromResult(Profiles.FirstOrDefault(p => p.UserId == userId));

        public Task<bool> IsDeletedAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Deleted.Any(d => d.UserId == userId));

        public Task<IReadOnlyList<UserBlock>> ListBlocksAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<UserBlock>>([.. Blocks.Where(b => b.UserId == userId)]);

        public Task<IReadOnlyList<Guid>> PendingListingHideAsync(int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>([.. Profiles.Where(p => p.DeletionPending && p.DeletionStartedAt is null && p.DeletionListingsHiddenAt is null).Select(p => p.UserId).Take(limit)]);

        public Task<IReadOnlyList<Guid>> ListUserIdsAsync(Guid after, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>([.. Profiles.Select(p => p.UserId).Where(id => id.CompareTo(after) > 0).Order().Take(limit)]);

        public Task<IReadOnlyList<Guid>> DueForDeletionAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>([.. Profiles.Where(p => p.IsDeletionDue(now)).Select(p => p.UserId).Take(limit)]);

        public void Add(UserProfile profile) => Profiles.Add(profile);

        public void Remove(UserProfile profile) => Profiles.Remove(profile);

        public void AddBlock(UserBlock block) => Blocks.Add(block);

        public void RemoveBlock(UserBlock block) => Blocks.Remove(block);

        public Task<int> RemoveBlocksNamingAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Blocks.RemoveAll(b => b.BlockedUserId == userId));

        public void AddDeleted(DeletedAccount account) => Deleted.Add(account);

        public void AddOutbox(OutboxMessage message) => Outbox.Add(message);

        public Task<AdvertiserProfile?> FindAdvertiserAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Advertisers.FirstOrDefault(a => a.UserId == userId));

        public Task<IReadOnlyList<Guid>> FindMessageCheckUsersAsync(string number, DateTimeOffset now, DateTimeOffset confirmedAfter, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Tested against the database.");

        public Task<IReadOnlyList<ContactMethod>> ListContactsAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ContactMethod>>([.. Contacts.Where(c => c.UserId == userId)]);

        public void AddAdvertiser(AdvertiserProfile advertiser) => Advertisers.Add(advertiser);

        public void AddContact(ContactMethod contact) => Contacts.Add(contact);

        public void RemoveContact(ContactMethod contact) => Contacts.Remove(contact);

        public void AddAcceptance(DeclarationAcceptance acceptance) => Acceptances.Add(acceptance);

        public Task RemoveAdvertiserDataAsync(Guid userId, CancellationToken cancellationToken)
        {
            Advertisers.RemoveAll(a => a.UserId == userId);
            Contacts.RemoveAll(c => c.UserId == userId);
            Acceptances.RemoveAll(a => a.UserId == userId);
            return Task.CompletedTask;
        }
    }
}
