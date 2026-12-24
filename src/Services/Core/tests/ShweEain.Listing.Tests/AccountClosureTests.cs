using ShweEain.Listing.Domain;
using ListingAggregate = ShweEain.Listing.Domain.Listing;

namespace ShweEain.Listing.Tests;

/// <summary><see cref="ListingAggregate.CloseForAccountDeletion"/> (FR-ACC-05, Phase 11).</summary>
public sealed class AccountClosureTests
{
    [Fact]
    public void An_active_listing_is_hidden_then_archived()
    {
        var listing = Build.Active();
        listing.CloseForAccountDeletion(Build.Now.AddDays(1));
        Assert.Equal(ListingState.Archived, listing.State);
        Assert.IsType<ListingPaused>(Assert.Single(listing.DomainEvents));
    }

    public static TheoryData<string> HiddenStates() => ["paused", "expired", "rented", "rejected", "pending_review"];

    [Theory]
    [MemberData(nameof(HiddenStates))]
    public void Listings_that_are_not_public_are_archived_without_an_event(string state)
    {
        var listing = InState(state);
        listing.CloseForAccountDeletion(Build.Now.AddDays(1));
        Assert.Equal(ListingState.Archived, listing.State);
        Assert.Empty(listing.DomainEvents);
    }

    [Fact]
    public void Archived_and_removed_listings_stay_as_they_are_and_drafts_are_refused()
    {
        var archived = InState("paused");
        archived.Archive(Build.Now);
        archived.CloseForAccountDeletion(Build.Now);
        Assert.Equal(ListingState.Archived, archived.State);

        var removed = Build.Active();
        removed.Remove("moderation.spam", Build.Now);
        removed.AcceptChanges();
        removed.CloseForAccountDeletion(Build.Now);
        Assert.Equal(ListingState.Removed, removed.State);
        Assert.Empty(removed.DomainEvents);

        var property = Build.Property();
        Assert.Throws<ListingDomainException>(() => Build.Draft(property).CloseForAccountDeletion(Build.Now));
    }

    private static ListingAggregate InState(string state)
    {
        var property = Build.Property();
        ListingAggregate listing;
        switch (state)
        {
            case "paused":
                listing = Build.Active(property);
                listing.Pause(Build.Now);
                break;
            case "expired":
                listing = Build.Active(property);
                Assert.True(listing.ExpireIfDue(Build.Now.AddDays(31)));
                break;
            case "rented":
                listing = Build.Active(property);
                listing.MarkRented(Build.Now);
                break;
            case "rejected":
                listing = Build.Draft(property);
                listing.Submit(property, Build.Context(review: true));
                listing.Reject(Build.Now);
                break;
            default:
                listing = Build.Draft(property);
                listing.Submit(property, Build.Context(review: true));
                break;
        }

        listing.AcceptChanges();
        return listing;
    }
}
