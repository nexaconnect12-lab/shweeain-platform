using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;
using ListingAggregate = ShweEain.Listing.Domain.Listing;

namespace ShweEain.Listing.Tests;

/// <summary>Phase 14: My Ads lifecycle, edits held for review, history, expiry reminder, allowed commands.</summary>
public sealed class ManagementTests
{
    private static readonly DateTimeOffset Later = Build.Now.AddDays(2);

    private static ListingAggregate Held(Property property)
    {
        var listing = Build.Active(property);
        listing.SetText(null, LocalizedText.Create(null, "Call 9123 4567", 4000, "description"), Later);
        listing.HoldForReview([ReviewReason.ContactDetailsInText], Later);
        return listing;
    }

    [Fact]
    public void Holding_an_active_listing_hides_it_with_one_event_and_records_it()
    {
        var property = Build.Property();
        var listing = Held(property);

        Assert.Equal(ListingState.PendingReview, listing.State);
        var only = Assert.Single(listing.DomainEvents);
        Assert.IsType<ListingHeldForReview>(only);
        Assert.Contains(ReviewReason.ContactDetailsInText, listing.ReviewFlags);
        Assert.Equal(ListingAction.HeldForReview, listing.History[^1].Action);
        Assert.Equal(ListingState.PendingReview, listing.History[^1].StateAfter);
    }

    [Fact]
    public void A_flagged_edit_of_a_paused_listing_keeps_it_paused_and_resuming_sends_it_to_review()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        var expiry = listing.ExpiresAt;
        listing.Pause(Later);
        listing.AcceptChanges();

        listing.FlagForReview([ReviewReason.LinkInText, ReviewReason.OccupancyRuleMissing], Later);
        Assert.Equal(ListingState.Paused, listing.State);
        Assert.Empty(listing.DomainEvents);
        Assert.Contains(ReviewReason.LinkInText, listing.ReviewFlags);
        Assert.DoesNotContain(ReviewReason.OccupancyRuleMissing, listing.ReviewFlags);
        Assert.Throws<ListingDomainException>(() => listing.HoldForReview([ReviewReason.LinkInText], Later));

        listing.Resume(property, Build.Context(Later.AddHours(1), review: true));
        Assert.Equal(ListingState.PendingReview, listing.State);
        Assert.Empty(listing.DomainEvents);
        Assert.Contains(ReviewReason.LinkInText, listing.ReviewFlags);

        listing.Approve(property, Build.Context(Later.AddHours(2)));
        Assert.Equal(ListingState.Active, listing.State);
        Assert.Equal(expiry, listing.ExpiresAt);
    }

    [Fact]
    public void A_flagged_edit_of_a_rented_listing_sends_its_repost_to_review_with_a_new_validity()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.MarkRented(Later);
        listing.FlagForReview([ReviewReason.ContactDetailsInText], Later);
        listing.AcceptChanges();

        listing.Repost(property, new RepostConfirmation(Build.Price(900m), new DateOnly(2027, 3, 1)), Build.Context(Later.AddHours(1), review: true));

        Assert.Equal(ListingState.PendingReview, listing.State);
        Assert.Empty(listing.DomainEvents);
        Assert.Equal(Later.AddHours(1) + Build.Settings.Validity, listing.ExpiresAt);
        Assert.Contains(ReviewReason.ContactDetailsInText, listing.ReviewFlags);
        Assert.Equal([ListingAction.Reposted, ListingAction.HeldForReview], listing.History.TakeLast(2).Select(h => h.Action));

        listing.Approve(property, Build.Context(Later.AddHours(3)));
        Assert.Equal(ListingState.Active, listing.State);
        Assert.Equal(Later.AddHours(1) + Build.Settings.Validity, listing.ExpiresAt);
        Assert.IsType<ListingPublished>(Assert.Single(listing.DomainEvents));
    }

    [Fact]
    public void The_repost_cooldown_also_applies_after_marking_rented()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.MarkRented(Build.Now.AddHours(1));

        Assert.Equal(Build.Now + Build.Settings.RepostCooldown, listing.RepostAvailableAt(Build.Now.AddHours(2), Build.Settings));
        Assert.DoesNotContain(ListingCommand.Repost, listing.AllowedCommands(Build.Now.AddHours(2), Build.Settings));
        var ex = Assert.Throws<ListingDomainException>(() =>
            listing.Repost(property, new RepostConfirmation(Build.Price(), new DateOnly(2027, 3, 1)), Build.Context(Build.Now.AddHours(2))));
        Assert.Equal("listing.repost_cooldown", ex.Code);
    }

    [Fact]
    public void A_listing_under_review_cannot_be_edited_and_resubmission_keeps_the_reasons()
    {
        var property = Build.Property();
        var listing = Held(property);
        Assert.DoesNotContain(ListingCommand.Edit, listing.AllowedCommands(Later, Build.Settings));

        listing.Reject(Later.AddHours(1));
        listing.Resubmit(property, Build.Context(Later.AddHours(2), review: true));
        Assert.Equal(ListingState.PendingReview, listing.State);
        Assert.Contains(ReviewReason.ContactDetailsInText, listing.ReviewFlags);
    }

    [Fact]
    public void Approving_a_held_edit_keeps_the_expiry_date()
    {
        var property = Build.Property();
        var listing = Held(property);
        var expiresAt = listing.ExpiresAt;
        listing.AcceptChanges();

        listing.Approve(property, Build.Context(Later.AddHours(1)));

        Assert.Equal(ListingState.Active, listing.State);
        Assert.Equal(expiresAt, listing.ExpiresAt);
        Assert.Equal(PublicationKind.Reinstated, listing.Publications[^1].Kind);
        Assert.IsType<ListingPublished>(Assert.Single(listing.DomainEvents));
        Assert.Equal(ListingAction.Approved, listing.History[^1].Action);
    }

    [Fact]
    public void Approving_a_held_edit_after_the_validity_ended_expires_it()
    {
        var property = Build.Property();
        var listing = Held(property);

        listing.Approve(property, Build.Context(Build.Now.AddDays(31)));

        Assert.Equal(ListingState.Expired, listing.State);
    }

    [Fact]
    public void A_rejected_edit_is_resubmitted_for_review_and_keeps_its_expiry_once_approved()
    {
        var property = Build.Property();
        var listing = Held(property);
        var expiresAt = listing.ExpiresAt;
        listing.Reject(Later);

        listing.Resubmit(property, Build.Context(Later, review: true));
        Assert.Equal(ListingState.PendingReview, listing.State);
        Assert.Equal(ListingAction.Resubmitted, listing.History[^1].Action);

        listing.Approve(property, Build.Context(Later.AddHours(2)));
        Assert.Equal(ListingState.Active, listing.State);
        Assert.Equal(expiresAt, listing.ExpiresAt);
    }

    [Fact]
    public void Resubmitting_without_review_publishes_a_never_published_listing_with_a_new_validity()
    {
        var property = Build.Property();
        var listing = Build.Draft(property);
        listing.Submit(property, Build.Context(review: true));
        listing.Reject(Build.Now);

        listing.Resubmit(property, Build.Context(Later));

        Assert.Equal(ListingState.Active, listing.State);
        Assert.Equal(Later + Build.Settings.Validity, listing.ExpiresAt);
    }

    [Fact]
    public void Resubmit_needs_a_rejected_listing()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        Assert.Equal("listing.invalid_state", Assert.Throws<ListingDomainException>(() => listing.Resubmit(property, Build.Context())).Code);
    }

    [Fact]
    public void Deleting_needs_a_hidden_listing_and_keeps_it_archived()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        Assert.Equal("listing.invalid_state", Assert.Throws<ListingDomainException>(() => listing.DeleteByAdvertiser(Later)).Code);

        listing.Pause(Later);
        listing.DeleteByAdvertiser(Later);
        Assert.Equal(ListingState.Archived, listing.State);
        Assert.Equal(Later, listing.DeletedAt);
        Assert.Equal(ListingAction.Deleted, listing.History[^1].Action);
        Assert.Empty(listing.AllowedCommands(Later, Build.Settings));

        var entries = listing.History.Count;
        listing.DeleteByAdvertiser(Later.AddDays(1));
        Assert.Equal(Later, listing.DeletedAt);
        Assert.Equal(entries, listing.History.Count);
    }

    [Fact]
    public void A_removed_listing_leaves_My_Ads_but_keeps_its_moderation_state()
    {
        var listing = Build.Active();
        listing.Remove("spam", Later);
        listing.DeleteByAdvertiser(Later);
        Assert.Equal(ListingState.Removed, listing.State);
        Assert.NotNull(listing.DeletedAt);
    }

    [Fact]
    public void The_expiry_reminder_is_raised_once_per_validity()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        var window = TimeSpan.FromDays(3);

        Assert.False(listing.RemindOfExpiryIfDue(Build.Now.AddDays(26), window));
        Assert.True(listing.RemindOfExpiryIfDue(Build.Now.AddDays(27.5), window));
        var reminder = Assert.IsType<ListingExpiryReminderDue>(Assert.Single(listing.DomainEvents));
        Assert.Equal(listing.ExpiresAt, reminder.ExpiresAt);
        Assert.Equal(Build.Advertiser, reminder.AdvertiserId);
        Assert.False(listing.RemindOfExpiryIfDue(Build.Now.AddDays(28), window));

        // A repost starts a new validity, so the next one is reminded again.
        listing.Repost(property, new RepostConfirmation(Build.Price(), new DateOnly(2027, 2, 1)), Build.Context(Build.Now.AddDays(28)));
        Assert.Null(listing.ExpiryReminderAt);
        Assert.True(listing.RemindOfExpiryIfDue(Build.Now.AddDays(55.5), window));
    }

    [Fact]
    public void No_reminder_after_expiry_or_for_hidden_listings()
    {
        var listing = Build.Active();
        Assert.False(listing.RemindOfExpiryIfDue(Build.Now.AddDays(31), TimeSpan.FromDays(3)));
        listing.MarkRented(Later);
        Assert.False(listing.RemindOfExpiryIfDue(Build.Now.AddDays(28), TimeSpan.FromDays(3)));
    }

    [Fact]
    public void Allowed_commands_follow_the_state_and_the_repost_cooldown()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        var settings = Build.Settings;

        Assert.Equal([ListingCommand.Edit, ListingCommand.Pause, ListingCommand.MarkRented, ListingCommand.ConfirmAvailability], listing.AllowedCommands(Build.Now.AddHours(1), settings));
        Assert.Equal(Build.Now.AddHours(24), listing.RepostAvailableAt(Build.Now, settings));
        Assert.Contains(ListingCommand.Repost, listing.AllowedCommands(Build.Now.AddHours(25), settings));

        listing.Pause(Later);
        Assert.Equal([ListingCommand.Edit, ListingCommand.Resume, ListingCommand.MarkRented, ListingCommand.ConfirmAvailability, ListingCommand.Archive, ListingCommand.Delete], listing.AllowedCommands(Later, settings));
        Assert.DoesNotContain(ListingCommand.Resume, listing.AllowedCommands(Build.Now.AddDays(31), settings));

        listing.MarkRented(Later);
        Assert.Equal([ListingCommand.Edit, ListingCommand.Archive, ListingCommand.Repost, ListingCommand.Delete], listing.AllowedCommands(Later, settings));
        Assert.Equal(Later, listing.RepostAvailableAt(Later, settings));

        listing.Archive(Later);
        Assert.Equal([ListingCommand.Delete], listing.AllowedCommands(Later, settings));
        Assert.Null(listing.RepostAvailableAt(Later, settings));
    }

    [Fact]
    public void Lifecycle_steps_are_recorded_in_the_history()
    {
        var property = Build.Property();
        var listing = Build.Draft(property);
        listing.Submit(property, Build.Context());
        listing.Pause(Later);
        listing.Resume(property, Build.Context(Later));
        listing.ConfirmAvailability(Later);
        listing.MarkRented(Later);
        listing.Repost(property, new RepostConfirmation(Build.Price(850m), new DateOnly(2027, 3, 1)), Build.Context(Later));

        Assert.Equal(
            [ListingAction.Submitted, ListingAction.Paused, ListingAction.Resumed, ListingAction.AvailabilityConfirmed, ListingAction.MarkedRented, ListingAction.Reposted],
            listing.History.Select(h => h.Action));
        Assert.Equal(850m, listing.History[^1].PriceAmount);
        Assert.Null(listing.History[0].PriceAmount);
    }

    [Fact]
    public void Changing_the_offer_reports_what_changed()
    {
        var property = Build.Property();
        var listing = Build.Active(property);

        var changes = listing.ChangeOffer(property, Build.Terms(property, price: 850m, minLease: 3), Build.Clean, Later, Build.Settings);
        Assert.Equal([ListingChange.Price, ListingChange.Availability], changes);
        Assert.IsType<ListingPriceChanged>(Assert.Single(listing.DomainEvents));

        Assert.Empty(listing.ChangeOffer(property, Build.Terms(property, price: 850m, minLease: 3), Build.Clean, Later, Build.Settings));

        listing.RecordEdit(changes, Later);
        Assert.Equal(ListingAction.Edited, listing.History[^1].Action);
        Assert.Equal(["availability", "price"], listing.History[^1].Changes);
        Assert.Equal(850m, listing.History[^1].PriceAmount);
    }

    [Fact]
    public void Expired_listings_can_be_corrected_before_a_repost_but_keep_their_offer()
    {
        var property = Build.Property();
        var listing = Build.Active(property);
        listing.ExpireIfDue(Build.Now.AddDays(31));
        listing.AcceptChanges();

        Assert.Equal([ListingChange.Price], listing.ChangeOffer(property, Build.Terms(property, price: 800m), null, Later, Build.Settings));
        Assert.Empty(listing.DomainEvents);
        Assert.Equal("listing.offer_identity_locked", Assert.Throws<ListingDomainException>(
            () => listing.ChangeOffer(property, Build.Terms(property, rooms: [property.Rooms[1].Id]), null, Later, Build.Settings)).Code);
    }

    [Fact]
    public void Stats_recorder_counts_per_listing_and_day_and_drops_beyond_its_limit()
    {
        var clock = new StepClock(new DateTimeOffset(2026, 12, 20, 15, 59, 0, TimeSpan.Zero)); // 23:59 in Singapore
        var recorder = new ListingStatsRecorder(new ListingOptions { MaxPendingStats = 100 }, clock);
        var a = Guid.CreateVersion7();
        recorder.RecordView(a);
        recorder.RecordView(a);
        recorder.RecordShare(a);
        clock.Now += TimeSpan.FromMinutes(2); // next day in Singapore
        recorder.RecordView(a);

        var drained = recorder.Drain().OrderBy(d => d.Day).ToList();
        Assert.Equal([new DailyStatDelta(a, new DateOnly(2026, 12, 20), 2, 1), new DailyStatDelta(a, new DateOnly(2026, 12, 21), 1, 0)], drained);
        Assert.Empty(recorder.Drain());

        recorder.Restore(drained);
        Assert.Equal(2, recorder.Drain().Count);

        for (var i = 0; i < 101; i++)
        {
            recorder.RecordView(Guid.CreateVersion7());
        }

        Assert.Equal(100, recorder.Drain().Count);
        Assert.Equal(1, recorder.Dropped);
    }

    [Fact]
    public void Stats_recorder_limits_views_per_client_per_minute_and_never_overflows()
    {
        var clock = new StepClock(new DateTimeOffset(2026, 12, 20, 2, 0, 0, TimeSpan.Zero));
        var recorder = new ListingStatsRecorder(new ListingOptions { ViewsPerClientPerMinute = 3 }, clock);
        var a = Guid.CreateVersion7();
        for (var i = 0; i < 5; i++)
        {
            recorder.RecordView(a, "203.0.113.7");
        }

        recorder.RecordView(a, "2001:db8:1:2::");
        Assert.Equal(4, recorder.Drain().Single().Views);
        Assert.Equal(2, recorder.Throttled);

        clock.Now += TimeSpan.FromMinutes(1);
        recorder.RecordView(a, "203.0.113.7");
        Assert.Equal(1, recorder.Drain().Single().Views);

        recorder.Restore([new DailyStatDelta(a, recorder.Today, int.MaxValue, 0)]);
        recorder.RecordView(a);
        Assert.Equal(int.MaxValue, recorder.Drain().Single().Views);
    }
}

internal sealed class StepClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
