using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;

namespace ShweEain.Listing.Tests;

/// <summary>When ads end (INV-05: validity, move-in date, most days) and the question whether the room is still available.</summary>
public sealed class AvailabilityTests
{
    private static readonly ListingLifecycleSettings Settings = new ListingOptions().ToSettings();
    private static readonly AvailabilityCheckSettings Check = new ListingOptions().AvailabilityCheck!;

    // 30 December 2026, 15:00 in Singapore.
    private static readonly DateTimeOffset Posted = new(2026, 12, 30, 7, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("2026-12-01", "2027-01-29")]
    [InlineData("2027-01-05", "2027-01-29")]
    [InlineData("2027-01-22", "2027-01-29")]
    [InlineData("2027-01-23", "2027-01-30")]
    [InlineData("2027-02-15", "2027-02-22")]
    [InlineData("2027-06-01", "2027-03-30")]
    public void An_ad_ends_after_its_validity_or_a_week_after_moving_in_but_never_after_90_days(string moveIn, string end)
    {
        var listing = Active(DateOnly.Parse(moveIn, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(DateOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture), Settings.LocalDate(listing.ExpiresAt!.Value));
        Assert.Equal(Posted.TimeOfDay, listing.ExpiresAt.Value.TimeOfDay);
    }

    [Fact]
    public void The_move_in_date_is_counted_from_the_day_of_posting_in_Singapore()
    {
        // 23:00 UTC is already the next day there.
        var late = new DateTimeOffset(2026, 12, 29, 23, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2027, 2, 22), Settings.LocalDate(Settings.EndOf(late, new DateOnly(2027, 2, 15))));
    }

    [Fact]
    public void The_most_days_are_never_fewer_than_the_validity() =>
        Assert.Equal(Posted.AddDays(120), new ListingLifecycleSettings(TimeSpan.FromDays(120), TimeSpan.Zero) { MaxValidity = TimeSpan.FromDays(90) }.EndOf(Posted, new DateOnly(2028, 1, 1)));

    [Fact]
    public void A_new_move_in_date_moves_the_end_but_other_edits_do_not()
    {
        var property = Build.Property();
        var listing = Active(new DateOnly(2027, 1, 5), property);
        var end = listing.ExpiresAt;
        listing.RemindOfExpiryIfDue(Posted.AddDays(28), TimeSpan.FromDays(3));

        listing.ChangeOffer(property, Terms(property, new DateOnly(2027, 1, 5), 850m), Build.Clean, Posted.AddDays(28), Settings);
        Assert.Equal(end, listing.ExpiresAt);
        Assert.NotNull(listing.ExpiryReminderAt);

        // The later end is reminded again.
        listing.ChangeOffer(property, Terms(property, new DateOnly(2027, 2, 15), 850m), Build.Clean, Posted.AddDays(28), Settings);
        Assert.Equal(Posted.AddDays(54), listing.ExpiresAt);
        Assert.Null(listing.ExpiryReminderAt);

        listing.ChangeOffer(property, Terms(property, new DateOnly(2027, 12, 1), 850m), Build.Clean, Posted.AddDays(28), Settings);
        Assert.Equal(Posted.AddDays(90), listing.ExpiresAt);

        // A date long ago counts as today: the ad does not end at once.
        listing.ChangeOffer(property, Terms(property, new DateOnly(2026, 11, 1), 850m), Build.Clean, Posted.AddDays(40), Settings);
        Assert.Equal(Posted.AddDays(47), listing.ExpiresAt);
    }

    [Fact]
    public void A_repost_counts_from_the_repost_with_its_new_date()
    {
        var property = Build.Property();
        var listing = Active(new DateOnly(2027, 6, 1), property);
        var at = Posted.AddDays(60);
        listing.Repost(property, new RepostConfirmation(Build.Price(), new DateOnly(2027, 6, 1)), new PublishContext(at, Build.Owner, Settings, Build.Clean));
        Assert.Equal(at.AddDays(90), listing.ExpiresAt);
        listing.ChangeOffer(property, Terms(property, new DateOnly(2027, 3, 1)), Build.Clean, at, Settings);
        Assert.Equal(at.AddDays(30), listing.ExpiresAt);
    }

    [Fact]
    public void The_advertiser_is_asked_every_two_weeks()
    {
        var listing = Active(new DateOnly(2027, 3, 1));
        Assert.False(listing.AskAvailabilityIfDue(Posted.AddDays(13.9), Check, Settings));
        Assert.True(listing.AskAvailabilityIfDue(Posted.AddDays(14), Check, Settings));
        var asked = Assert.IsType<ListingAvailabilityCheckDue>(Assert.Single(listing.DomainEvents));
        Assert.False(asked.Paused);
        Assert.Equal(Build.Advertiser, asked.AdvertiserId);
        Assert.False(listing.AskAvailabilityIfDue(Posted.AddDays(15), Check, Settings));

        listing.ConfirmAvailability(Posted.AddDays(16));
        Assert.Null(listing.AvailabilityAskedAt);
        Assert.False(listing.AskAvailabilityIfDue(Posted.AddDays(29), Check, Settings));
        Assert.True(listing.AskAvailabilityIfDue(Posted.AddDays(30), Check, Settings));
    }

    [Fact]
    public void The_advertiser_is_asked_on_the_move_in_date_unless_they_said_so_lately()
    {
        // Midnight in Singapore at the start of 5 January.
        var moveInDay = new DateTimeOffset(2027, 1, 4, 16, 0, 0, TimeSpan.Zero);
        var listing = Active(new DateOnly(2027, 1, 5));
        Assert.False(listing.AskAvailabilityIfDue(moveInDay.AddMinutes(-1), Check, Settings));
        Assert.True(listing.AskAvailabilityIfDue(moveInDay, Check, Settings));

        var confirmed = Active(new DateOnly(2027, 1, 5));
        confirmed.ConfirmAvailability(moveInDay.AddDays(-1));
        Assert.False(confirmed.AskAvailabilityIfDue(moveInDay.AddDays(1), Check, Settings));
        Assert.True(confirmed.AskAvailabilityIfDue(moveInDay.AddDays(2), Check, Settings));

        // Once they said so after that day, only the two weeks count.
        var after = Active(new DateOnly(2027, 1, 5));
        after.ConfirmAvailability(moveInDay.AddHours(1));
        Assert.False(after.AskAvailabilityIfDue(moveInDay.AddDays(10), Check, Settings));
    }

    [Fact]
    public void Nobody_is_asked_about_an_ad_that_ends_before_it_could_be_paused()
    {
        var listing = Active(new DateOnly(2027, 1, 5));
        Assert.False(listing.AskAvailabilityIfDue(Posted.AddDays(23), Check, Settings));
    }

    [Fact]
    public void Without_an_answer_the_ad_is_paused_and_showing_it_again_answers()
    {
        var property = Build.Property();
        var listing = Active(new DateOnly(2027, 3, 1), property);
        var asked = Posted.AddDays(14);
        Assert.False(listing.PauseIfUnanswered(Posted.AddDays(30), Check));
        listing.AskAvailabilityIfDue(asked, Check, Settings);
        listing.AcceptChanges();
        Assert.False(listing.PauseIfUnanswered(asked.AddDays(6.9), Check));
        Assert.True(listing.PauseIfUnanswered(asked.AddDays(7), Check));

        Assert.Equal(ListingState.Paused, listing.State);
        Assert.True(listing.PausedWithoutAnswer);
        Assert.Collection(listing.DomainEvents, e => Assert.IsType<ListingPaused>(e), e => Assert.True(Assert.IsType<ListingAvailabilityCheckDue>(e).Paused));
        Assert.Equal(ListingAction.PausedWithoutAnswer, listing.History[^1].Action);
        Assert.False(listing.PauseIfUnanswered(asked.AddDays(8), Check));

        var back = asked.AddDays(9);
        listing.Resume(property, new PublishContext(back, Build.Owner, Settings, Build.Clean));
        Assert.Equal((ListingState.Active, back, null, false), (listing.State, listing.AvailabilityConfirmedAt, listing.AvailabilityAskedAt, listing.PausedWithoutAnswer));
        Assert.False(listing.AskAvailabilityIfDue(back.AddDays(1), Check, Settings));
    }

    [Fact]
    public void Pausing_yourself_or_a_review_withdraws_the_question()
    {
        var paused = Active(new DateOnly(2027, 3, 1));
        paused.AskAvailabilityIfDue(Posted.AddDays(14), Check, Settings);
        paused.Pause(Posted.AddDays(15));
        Assert.False(paused.PausedWithoutAnswer);

        var held = Active(new DateOnly(2027, 3, 1));
        held.AskAvailabilityIfDue(Posted.AddDays(14), Check, Settings);
        held.HoldForReview([ReviewReason.LinkInText], Posted.AddDays(15));
        Assert.Null(held.AvailabilityAskedAt);
    }

    [Fact]
    public void The_question_can_be_switched_off() => Assert.Null(new ListingOptions { AvailabilityCheckDays = 0 }.AvailabilityCheck);

    private static OfferTerms Terms(Property property, DateOnly moveIn, decimal price = 900m)
    {
        var terms = Build.Terms(property, price: price);
        return terms with { Lease = terms.Lease with { AvailableFrom = moveIn } };
    }

    private static Domain.Listing Active(DateOnly moveIn, Property? property = null)
    {
        property ??= Build.Property();
        var listing = Build.Draft(property, Terms(property, moveIn));
        listing.Submit(property, new PublishContext(Posted, Build.Owner, Settings, Build.Clean));
        listing.AcceptChanges();
        return listing;
    }
}
