using ShweEain.Core.Api.Moderation;
using ShweEain.Core.Api.Wanted;
using L = ShweEain.Listing.Domain;
using W = ShweEain.Wanted.Domain;

namespace ShweEain.Core.Api.Tests;

/// <summary>
/// Wanted keeps its own copy of the listing vocabulary (modules share no domain types); these tests keep both equal on
/// the wire, so a request and a listing always speak the same values (ADR-0015).
/// </summary>
public sealed class WantedVocabularyTests
{
    private static string[] Wire<T>(params T[] except)
        where T : struct, Enum =>
        [.. Enum.GetValues<T>().Where(v => !except.Contains(v)).Select(v => L.WireText.Of(v)).Order(StringComparer.Ordinal)];

    private static string[] WantedWire<T>()
        where T : struct, Enum => [.. Enum.GetValues<T>().Select(W.Wire.Of).Order(StringComparer.Ordinal)];

    [Fact]
    public void Offer_values_are_the_listing_values()
    {
        Assert.Equal(Wire<L.RoomType>(), WantedWire<W.RoomType>());
        Assert.Equal(Wire<L.Arrangement>(), WantedWire<W.Arrangement>());
        Assert.Equal(Wire<L.PropertyType>(), WantedWire<W.PropertyType>());
        Assert.Equal(Wire<L.PriceBasis>(), WantedWire<W.PriceBasis>());
        Assert.Equal(Wire<L.ContactChannel>(), WantedWire<W.ContactChannel>());
        Assert.Equal(Wire<L.TermsStatus>(), WantedWire<W.DepositTerms>());
        Assert.Equal(Wire(L.CookingPolicy.Unknown), WantedWire<W.Cooking>());
    }

    [Fact]
    public void The_content_screen_maps_the_listing_reasons()
    {
        var screen = new WantedContentScreen(new AdTextScreen(OffensiveWordsTests.Filter, PersonNamesTests.Check));
        Assert.Equal([W.WantedReviewReason.ContactDetailsInText], screen.Scan("WhatsApp 9123 4567"));
        Assert.Equal([W.WantedReviewReason.LinkInText], screen.Scan(null, "see https://example.invalid/room"));
        Assert.Equal([W.WantedReviewReason.OffensiveWordInText], screen.Scan("ok", "Fuck off"));
        Assert.Equal([W.WantedReviewReason.NameInText], screen.Scan("Please contact Ko Aung."));
        Assert.Empty(screen.Scan("Quiet nurse looking for a common room near the MRT."));
    }
}
