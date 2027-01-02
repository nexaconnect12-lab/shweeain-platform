using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;
using ShweEain.Listing.Infrastructure.Persistence;
using ShweEain.Search.Application;
using static ShweEain.Core.IntegrationTests.ListingTests;

namespace ShweEain.Core.IntegrationTests;

/// <summary>The consumer-side contract in Search matches what the Listing module really produces.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SearchContractTests(DatabaseFixture db)
{
    private static readonly AdvertiserStanding Owner = new(AdvertiserType.Owner, false, false, true);

    [Fact]
    public void Every_listing_enum_value_is_selectable_in_search_except_unknown()
    {
        static void Check<T>(IReadOnlySet<string> allowed)
            where T : struct, Enum
        {
            foreach (var value in Enum.GetValues<T>())
            {
                var wire = WireText.Of(value);
                Assert.True(wire is "unknown" or "not_applicable" || allowed.Contains(wire), $"{typeof(T).Name}.{value} ({wire}) is not selectable in search.");
            }

            Assert.All(allowed, a => Assert.Contains(a, Enum.GetValues<T>().Select(v => WireText.Of(v))));
        }

        Check<PropertyType>(SearchValues.PropertyTypes);
        Check<RoomType>(SearchValues.RoomTypes);
        Check<Arrangement>(SearchValues.Arrangements);
        Check<PriceBasis>(SearchValues.PriceBases);
        Check<BathroomType>(SearchValues.BathroomTypes);
        Check<Furnishing>(SearchValues.Furnishings);
        Check<BedType>(SearchValues.BedTypes);
        Check<CookingPolicy>(SearchValues.CookingPolicies);
        Check<HouseRulePolicy>(SearchValues.HouseRulePolicies);
        Check<OfferGender>(SearchValues.OfferGenders);
        Check<AdvertiserType>(SearchValues.AdvertiserTypes);
    }

    [Fact]
    public async Task Real_outbox_payloads_project_without_loss()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990004", Details(PropertyType.Hdb, FlatType.FourRoom, YesNoUnknown.Yes), rooms: 1);
        var id = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]) with { Rules = HouseRules.Unknown with { ForGender = OfferGender.Female, Couples = YesNoUnknown.Yes } });
        await RunAsync(host, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));
        var payload = await db.ScalarAsync<string>("admin", $"SELECT payload::text FROM listing.outbox WHERE aggregate_id = '{id}' AND event_type = 'listing.published'");

        var writer = new CapturingWriter();
        var outcome = await new ListingEventProcessor(writer).HandleAsync(System.Text.Encoding.UTF8.GetBytes(payload), CancellationToken.None);

        Assert.Equal(IndexOutcome.Applied, outcome);
        var doc = writer.Document!;
        Assert.Equal(id, doc.ListingId);
        Assert.Equal(2, writer.Version);
        Assert.Equal("990004", doc.PostalCode);
        Assert.Equal("hdb", doc.PropertyType);
        Assert.Equal("four_room", doc.FlatType);
        Assert.Equal("yes", doc.OwnerStaying);
        Assert.Equal("female", doc.ForGender);
        Assert.Equal("yes", doc.Couples);
        Assert.Equal("per_room", doc.PriceBasis);
        Assert.NotEmpty(doc.RoomTypes);
    }

    private sealed class CapturingWriter : IListingIndexWriter
    {
        public ListingIndexDocument? Document { get; private set; }

        public long Version { get; private set; }

        public Task<IndexOutcome> UpsertAsync(ListingIndexDocument document, long version, CancellationToken cancellationToken)
        {
            Document = document;
            Version = version;
            return Task.FromResult(IndexOutcome.Applied);
        }

        public Task<IndexOutcome> RemoveAsync(Guid listingId, long version, CancellationToken cancellationToken) => Task.FromResult(IndexOutcome.Applied);
    }
}
