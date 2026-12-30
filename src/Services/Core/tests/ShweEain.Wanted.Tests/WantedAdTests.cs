using ShweEain.Wanted.Domain;

namespace ShweEain.Wanted.Tests;

public sealed class WantedAdTests
{
    internal static readonly DateTimeOffset Now = new(2027, 1, 10, 2, 0, 0, TimeSpan.Zero);
    internal static readonly WantedSettings Flagged = new(TimeSpan.FromDays(30), TimeSpan.FromHours(24), WantedReviewMode.Flagged);
    private static readonly IReadOnlySet<WantedReviewReason> Clean = new HashSet<WantedReviewReason>();
    private static readonly IReadOnlySet<WantedReviewReason> Phone = new HashSet<WantedReviewReason> { WantedReviewReason.ContactDetailsInText };

    internal static WantedCriteria Criteria(int groupSize = 1, DateOnly? moveIn = null, decimal budget = 900) => WantedCriteria.Create(
        [101], [], 800, Budget.Create(budget, "SGD", PriceBasis.PerPerson), 1000, [RoomType.Common], [Arrangement.WholeRoom], [], [Cooking.Full, Cooking.Light],
        groupSize, null, moveIn ?? new DateOnly(2027, 2, 1), 7, 6);

    internal static WantedContent Content(WantedCriteria? criteria = null, string en = "Quiet student, non-smoker.", Guid? listing = null) =>
        new(listing is null ? criteria ?? Criteria() : null, listing, Lifestyle.Create(["student"], ["non_smoking"]), WantedText.Create(null, en, 1500), [ContactChannel.InAppChat]);

    private static WantedAd Post(IReadOnlySet<WantedReviewReason>? reasons = null, WantedSettings? settings = null, WantedKind kind = WantedKind.RoomWanted) =>
        WantedAd.Post(Guid.NewGuid(), Guid.NewGuid(), "SG", kind, kind == WantedKind.ExistingTenantSeeking ? Content(listing: Guid.NewGuid()) : Content(Criteria(kind == WantedKind.GroupSeeking ? 2 : 1)),
            reasons ?? Clean, Now, settings ?? Flagged);

    [Fact]
    public void A_clean_ad_goes_live_for_the_configured_validity()
    {
        var ad = Post();
        Assert.Equal(WantedState.Active, ad.State);
        Assert.Equal(Now, ad.PublishedAt);
        Assert.Equal(Now.AddDays(30), ad.ExpiresAt);
        Assert.True(ad.IsVisible(Now));
        Assert.False(ad.IsVisible(Now.AddDays(30)));
    }

    [Fact]
    public void A_request_stays_until_a_week_after_its_move_in_date_but_at_most_90_days()
    {
        var settings = Flagged with { AfterMoveIn = TimeSpan.FromDays(7), MaxValidity = TimeSpan.FromDays(90), Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Singapore") };
        WantedAd At(DateOnly moveIn) => WantedAd.Post(Guid.NewGuid(), Guid.NewGuid(), "SG", WantedKind.RoomWanted, Content(Criteria(moveIn: moveIn)), Clean, Now, settings);
        Assert.Equal(Now.AddDays(30), At(new DateOnly(2027, 1, 20)).ExpiresAt);
        var ad = At(new DateOnly(2027, 2, 15));
        Assert.Equal(Now.AddDays(43), ad.ExpiresAt);
        Assert.Equal(Now.AddDays(90), At(new DateOnly(2027, 8, 1)).ExpiresAt);

        // Another text keeps the end, another date moves it, and a date that has passed counts as today.
        ad.Edit(Content(Criteria(moveIn: new DateOnly(2027, 2, 15)), en: "Quiet worker."), Clean, Now.AddDays(1), settings);
        Assert.Equal(Now.AddDays(43), ad.ExpiresAt);
        ad.Edit(Content(Criteria(moveIn: new DateOnly(2027, 3, 1))), Clean, Now.AddDays(1), settings);
        Assert.Equal(Now.AddDays(57), ad.ExpiresAt);
        ad.Edit(Content(Criteria(moveIn: new DateOnly(2027, 1, 1))), Clean, Now.AddDays(40), settings);
        Assert.Equal(Now.AddDays(47), ad.ExpiresAt);

        ad.Repost(new DateOnly(2027, 4, 1), Now.AddDays(41), settings);
        Assert.Equal(Now.AddDays(88), ad.ExpiresAt);

        // A room mate for an advertised room: no move-in date.
        Assert.Equal(Now.AddDays(30), Post(settings: settings, kind: WantedKind.ExistingTenantSeeking).ExpiresAt);
    }

    [Fact]
    public void Flagged_text_waits_for_a_moderator_and_review_mode_all_holds_everything()
    {
        var flagged = Post(Phone);
        Assert.Equal(WantedState.PendingReview, flagged.State);
        Assert.Null(flagged.PublishedAt);
        Assert.False(flagged.IsVisible(Now));

        var all = Post(settings: Flagged with { ReviewMode = WantedReviewMode.All });
        Assert.Equal(WantedState.PendingReview, all.State);
        Assert.Contains(WantedReviewReason.ReviewAll, all.ReviewFlags);

        var none = Post(Phone, Flagged with { ReviewMode = WantedReviewMode.None });
        Assert.Equal(WantedState.Active, none.State);
    }

    [Fact]
    public void Kinds_need_their_own_content()
    {
        var tenant = Post(kind: WantedKind.ExistingTenantSeeking);
        Assert.NotNull(tenant.LinkedListingId);
        Assert.Null(tenant.Criteria);

        var noListing = Assert.Throws<WantedDomainException>(() =>
            WantedAd.Post(Guid.NewGuid(), Guid.NewGuid(), "SG", WantedKind.ExistingTenantSeeking, Content(), Clean, Now, Flagged));
        Assert.Equal("wanted.criteria_not_allowed", noListing.Code);

        var smallGroup = Assert.Throws<WantedDomainException>(() =>
            WantedAd.Post(Guid.NewGuid(), Guid.NewGuid(), "SG", WantedKind.GroupSeeking, Content(Criteria(1)), Clean, Now, Flagged));
        Assert.Equal("wanted.group_size_invalid", smallGroup.Code);

        var unknown = Assert.Throws<WantedDomainException>(() =>
            WantedAd.Post(Guid.NewGuid(), Guid.NewGuid(), "SG", WantedKind.RoomWanted, Content() with { ContactChannels = [(ContactChannel)99] }, Clean, Now, Flagged));
        Assert.Equal("wanted.contact_channel_invalid", unknown.Code);
    }

    [Theory]
    [InlineData(new ContactChannel[0], new[] { ContactChannel.InAppChat })]
    [InlineData(new[] { ContactChannel.Viber, ContactChannel.Phone }, new[] { ContactChannel.InAppChat, ContactChannel.Phone, ContactChannel.Viber })]
    public void The_chat_in_the_app_is_always_offered(ContactChannel[] chosen, ContactChannel[] offered)
    {
        var ad = WantedAd.Post(Guid.NewGuid(), Guid.NewGuid(), "SG", WantedKind.RoomWanted, Content() with { ContactChannels = chosen }, Clean, Now, Flagged);
        Assert.Equal(offered, ad.ContactChannels);
    }

    [Fact]
    public void Preferred_amenities_are_kept_once_and_changing_them_is_a_change()
    {
        static WantedCriteria With(params int[] amenities) => WantedCriteria.Create(
            [], [], null, Budget.Create(900, "SGD", PriceBasis.PerRoom), null, [], [], [], [], 1, null, new DateOnly(2027, 2, 1), 0, null, amenities);

        var ad = WantedAd.Post(Guid.NewGuid(), Guid.NewGuid(), "SG", WantedKind.RoomWanted, Content(With(7, 3, 7)), Clean, Now, Flagged);
        Assert.Equal([3, 7], ad.Criteria!.PreferredAmenityIds);
        Assert.True(With(3, 7).SameAs(ad.Criteria));
        Assert.False(With(3).SameAs(ad.Criteria));
        Assert.Equal([3, 7], ad.Criteria.WithMoveIn(new DateOnly(2027, 3, 1)).PreferredAmenityIds);
        Assert.Equal("wanted.amenities_invalid", Assert.Throws<WantedDomainException>(() => With(0)).Code);
        Assert.Equal("wanted.amenities_invalid", Assert.Throws<WantedDomainException>(() => With([.. Enumerable.Range(1, 21)])).Code);
    }

    [Fact]
    public void Criteria_round_trip_through_the_stored_fields()
    {
        var ad = Post();
        Assert.True(Criteria().SameAs(ad.Criteria));
        Assert.Equal(["student"], ad.Lifestyle.AboutMe);
        Assert.Equal([ContactChannel.InAppChat], ad.ContactChannels);
    }

    [Fact]
    public void A_flagged_edit_of_a_live_ad_hides_it_until_approved_and_keeps_its_expiry()
    {
        var ad = Post();
        var later = Now.AddDays(5);
        Assert.True(ad.Edit(Content(en: "Call 9123 4567"), Phone, later, Flagged));
        Assert.Equal(WantedState.PendingReview, ad.State);
        Assert.Throws<WantedDomainException>(() => ad.Edit(Content(), Clean, later, Flagged));

        ad.Approve(later, Flagged);
        Assert.Equal(WantedState.Active, ad.State);
        Assert.Equal(Now.AddDays(30), ad.ExpiresAt);
        Assert.Empty(ad.ReviewFlags);
    }

    [Fact]
    public void Editing_a_paused_ad_keeps_the_reasons_so_resuming_goes_to_review()
    {
        var ad = Post();
        ad.Pause(Now);
        Assert.True(ad.Edit(Content(en: "Call 9123 4567"), Phone, Now, Flagged));
        Assert.Equal(WantedState.Paused, ad.State);
        ad.Resume(Now, Flagged);
        Assert.Equal(WantedState.PendingReview, ad.State);
    }

    [Fact]
    public void An_unchanged_edit_changes_nothing()
    {
        var ad = Post();
        var version = ad.Version;
        Assert.False(ad.Edit(Content(), Clean, Now, Flagged));
        Assert.Equal(version, ad.Version);
    }

    [Fact]
    public void Resuming_after_the_validity_ended_expires_the_ad()
    {
        var ad = Post();
        ad.Pause(Now);
        ad.Resume(Now.AddDays(31), Flagged);
        Assert.Equal(WantedState.Expired, ad.State);
    }

    [Fact]
    public void Repost_waits_for_the_cooldown_confirms_the_move_in_date_and_starts_a_new_validity()
    {
        var ad = Post();
        var early = Assert.Throws<WantedDomainException>(() => ad.Repost(new DateOnly(2027, 3, 1), Now.AddHours(23), Flagged));
        Assert.Equal("wanted.repost_cooldown", early.Code);
        Assert.Equal("wanted.move_in_required", Assert.Throws<WantedDomainException>(() => ad.Repost(null, Now.AddHours(25), Flagged)).Code);

        ad.Repost(new DateOnly(2027, 3, 1), Now.AddHours(25), Flagged);
        Assert.Equal(new DateOnly(2027, 3, 1), ad.Criteria!.MoveIn);
        Assert.Equal(Now.AddHours(25).AddDays(30), ad.ExpiresAt);
        Assert.Equal(Now.AddHours(25), ad.FreshAt);
        Assert.Equal(1, ad.RepostCount);

        // Closing and reposting does not reset the cooldown.
        ad.MarkFound(Now.AddHours(26));
        Assert.DoesNotContain(WantedCommand.Repost, ad.AllowedCommands(Now.AddHours(26), Flagged));
        Assert.Throws<WantedDomainException>(() => ad.Repost(new DateOnly(2027, 3, 1), Now.AddHours(30), Flagged));
    }

    [Fact]
    public void An_ad_that_never_went_live_cannot_be_reposted_and_approval_starts_its_validity()
    {
        var ad = Post(Phone);
        ad.Reject(Now);
        Assert.Equal(WantedState.Rejected, ad.State);
        Assert.Contains(WantedCommand.Resubmit, ad.AllowedCommands(Now, Flagged));
        Assert.DoesNotContain(WantedCommand.Repost, ad.AllowedCommands(Now.AddDays(5), Flagged));

        ad.Resubmit(Phone, Now.AddDays(1), Flagged);
        Assert.Equal(WantedState.PendingReview, ad.State);
        ad.Approve(Now.AddDays(2), Flagged);
        Assert.Equal(Now.AddDays(2), ad.PublishedAt);
        Assert.Equal(Now.AddDays(32), ad.ExpiresAt);
    }

    [Fact]
    public void Expiry_and_delete_rules()
    {
        var ad = Post();
        Assert.False(ad.ExpireIfDue(Now.AddDays(29)));
        Assert.Equal("wanted.invalid_state", Assert.Throws<WantedDomainException>(() => ad.Delete(Now)).Code);
        Assert.True(ad.ExpireIfDue(Now.AddDays(30)));
        Assert.Equal(WantedState.Expired, ad.State);

        ad.Delete(Now.AddDays(31));
        Assert.NotNull(ad.DeletedAt);
        Assert.Empty(ad.AllowedCommands(Now.AddDays(31), Flagged));
        Assert.Equal("wanted.not_found", Assert.Throws<WantedDomainException>(() => ad.Archive(Now.AddDays(31))).Code);
    }

    [Fact]
    public void Withdraw_closes_an_ad_in_any_state()
    {
        var pending = Post(Phone);
        Assert.True(pending.Withdraw(Now));
        Assert.Equal(WantedState.Archived, pending.State);
        Assert.False(pending.Withdraw(Now));
    }

    [Fact]
    public void An_accepted_appeal_brings_a_removed_ad_back_hidden()
    {
        var ad = Post();
        Assert.Throws<WantedDomainException>(() => ad.RestoreAfterAppeal(true, Now));
        ad.Remove(Now);
        Assert.Equal((WantedState.Archived, Now), (ad.State, ad.RemovedAt!.Value));
        Assert.Equal("wanted.invalid_state", Assert.Throws<WantedDomainException>(() => ad.Remove(Now)).Code);
        ad.RestoreAfterAppeal(true, Now.AddDays(2));
        Assert.Equal((WantedState.Paused, (DateTimeOffset?)null, Now.AddDays(30)), (ad.State, ad.RemovedAt, ad.ExpiresAt));

        ad.Remove(Now.AddDays(3));
        ad.RestoreAfterAppeal(false, Now.AddDays(3)); // no place for another open ad
        Assert.Equal(WantedState.Expired, ad.State);

        var late = Post();
        late.Remove(Now);
        late.RestoreAfterAppeal(true, Now.AddDays(30));
        Assert.Equal(WantedState.Expired, late.State);

        var neverShown = Post(Phone);
        neverShown.Remove(Now);
        neverShown.RestoreAfterAppeal(true, Now);
        Assert.Equal(WantedState.PendingReview, neverShown.State);

        var deleted = Post();
        deleted.Remove(Now);
        deleted.Delete(Now);
        Assert.Throws<WantedDomainException>(() => deleted.RestoreAfterAppeal(true, Now));
    }

    [Fact]
    public void Allowed_commands_follow_the_state()
    {
        var ad = Post();
        Assert.Equal([WantedCommand.Edit, WantedCommand.Pause, WantedCommand.MarkFound, WantedCommand.Archive], ad.AllowedCommands(Now, Flagged));
        Assert.Contains(WantedCommand.Repost, ad.AllowedCommands(Now.AddDays(2), Flagged));
        ad.Pause(Now);
        Assert.Equal([WantedCommand.Edit, WantedCommand.Resume, WantedCommand.MarkFound, WantedCommand.Archive, WantedCommand.Delete], ad.AllowedCommands(Now, Flagged));
    }

    [Theory]
    [InlineData("WholeRoom", "whole_room")]
    [InlineData("InAppChat", "in_app_chat")]
    [InlineData("ExistingTenantSeeking", "existing_tenant_seeking")]
    public void Wire_text_is_snake_case(string name, string wire)
    {
        Assert.Equal(wire, name switch
        {
            "WholeRoom" => Wire.Of(Arrangement.WholeRoom),
            "InAppChat" => Wire.Of(ContactChannel.InAppChat),
            _ => Wire.Of(WantedKind.ExistingTenantSeeking),
        });
        Assert.True(Wire.TryParse<WantedKind>("existing_tenant_seeking", out _));
        Assert.False(Wire.TryParse<WantedKind>("ExistingTenantSeeking", out _));
    }
}
