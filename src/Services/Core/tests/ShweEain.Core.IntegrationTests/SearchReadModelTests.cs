using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using ShweEain.Search.Application;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// SEARCH_FILTER_SPECIFICATION.md rules against the real read model (PostGIS), connected as <c>shweeain_search</c>.
/// Each test writes rows under its own synthetic country code, so tests sharing the database cannot see each other's rows.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SearchReadModelTests(DatabaseFixture db)
{
    private static readonly DateTimeOffset Now = DatabaseFixture.Now;

    internal static ListingSnapshotContract Snapshot(string country, string title = "Synthetic room") =>
        new(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), country, "active",
            new PointContract(1.30, 103.80), "990001", "condo", "not_applicable", 80m, "no", 1, "whole_room",
            [new RoomContract(Guid.CreateVersion7(), "master", "attached", "queen", "full", 2), new RoomContract(Guid.CreateVersion7(), "common", "shared", "single", "full", 1)],
            new PriceContract(1000m, "SGD", "per_room", "monthly"),
            "required", 1000m, null, "none", null, "separate", 80m,
            2, 1, 1, new DateOnly(2027, 1, 1), 6, null, "full", "not_allowed", "allowed", "unknown", [1, 3],
            null, title, Now.AddDays(-7), Now.AddDays(23), null, 0, null, Now.AddDays(-7));

    internal static async Task IndexAsync(IHost host, ListingIndexDocument document, long version = 1)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IListingIndexWriter>().UpsertAsync(document, version, CancellationToken.None);
    }

    internal static async Task<SearchResult> SearchAsync(IHost host, SearchFilter filter, string? cursor = null, int? pageSize = null)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SearchService>().SearchAsync(filter, cursor, pageSize, CancellationToken.None);
    }

    private static async Task<IReadOnlyList<Guid>> IdsAsync(IHost host, SearchFilter filter)
    {
        var result = await SearchAsync(host, filter, pageSize: 50);
        Assert.True(result.Outcome == SearchOutcome.Ok, string.Join("; ", result.Errors?.Select(e => $"{e.Key}: {string.Join(", ", e.Value)}") ?? []));
        return [.. result.Page!.Items.Select(i => i.ListingId)];
    }

    [Fact]
    public async Task Filters_follow_the_specification_and_never_match_unknown()
    {
        using var host = db.CreateSearchHost();
        const string C = "QA";
        var a = ListingIndexProjection.Build(Snapshot(C, "Bright room near NTU") with { AvailabilityConfirmedAt = Now.AddDays(-2), ForGender = "female", Couples = "yes" });
        var b = ListingIndexProjection.Build(Snapshot(C) with
        {
            PropertyType = "hdb", FlatType = "four_room", Arrangement = "shared_room", OwnerStaying = "yes", ForGender = "both", Couples = "no",
            Rooms = [new RoomContract(Guid.CreateVersion7(), "common", "shared", "single", "partial", 4)],
            Price = new PriceContract(600m, "SGD", "per_person", "monthly"),
            DepositStatus = "none", DepositAmount = null, AgentFeeStatus = "required", AgentFeeAmount = 300m, UtilitiesStatus = "included", UtilitiesAmount = null,
            MaxOccupancy = 4, CurrentOccupants = 2, AvailableSpaces = 2, AvailableFrom = new DateOnly(2027, 2, 1), MinLeaseMonths = 12, MaxLeaseMonths = 24,
            CookingPolicy = "light", SmokingPolicy = "allowed", AmenityIds = [1], TitleMy = "ဗဟိုအခန်းလေး", TitleEn = null,
        });
        var c = ListingIndexProjection.Build(Snapshot(C, "Cosy studio") with
        {
            PropertyType = "apartment", Price = new PriceContract(1200m, "SGD", "per_room", "monthly"),
            Rooms = [new RoomContract(Guid.CreateVersion7(), "studio", "unknown", "unknown", "unknown", null)],
            DepositStatus = "unknown", DepositAmount = null, AgentFeeStatus = "unknown", UtilitiesStatus = "unknown", UtilitiesAmount = null,
            MaxOccupancy = null, CurrentOccupants = null, AvailableSpaces = null, OwnerStaying = "unknown", OtherOccupants = null,
            AvailableFrom = new DateOnly(2026, 12, 20), MinLeaseMonths = null, MaxLeaseMonths = null,
            CookingPolicy = "unknown", SmokingPolicy = "unknown", VisitorPolicy = "unknown", AmenityIds = [],
        });
        var expired = ListingIndexProjection.Build(Snapshot(C) with { ExpiresAt = Now.AddHours(-1) });
        foreach (var d in new[] { a, b, c, expired })
        {
            await IndexAsync(host, d);
        }

        async Task Expect(SearchFilter filter, params ListingIndexDocument[] expected)
        {
            var ids = await IdsAsync(host, filter with { Country = C });
            Assert.Equal(expected.Select(e => e.ListingId).Order(), ids.Order());
        }

        await Expect(new SearchFilter(), a, b, c);
        await Expect(new SearchFilter { Price = new PriceFilter { Basis = "per_room", Min = 1000m, Max = 1200m } }, a, c);
        await Expect(new SearchFilter { Price = new PriceFilter { Basis = "per_room", Min = 1000.01m, Max = 1199.99m } });
        await Expect(new SearchFilter { Price = new PriceFilter { Basis = "per_person" } }, b);
        await Expect(new SearchFilter { MaxDeposit = 1000m }, a, b);
        await Expect(new SearchFilter { MaxDeposit = 999m }, b);
        await Expect(new SearchFilter { NoDeposit = true }, b);
        await Expect(new SearchFilter { NoAgentFee = true }, a);
        await Expect(new SearchFilter { UtilitiesIncluded = true }, b);
        await Expect(new SearchFilter { MaxMoveInTotal = 2000m }, a, b);
        await Expect(new SearchFilter { RoomTypes = ["master"] }, a);
        await Expect(new SearchFilter { RoomTypes = ["common"] }, a, b);
        await Expect(new SearchFilter { BathroomTypes = ["attached"] }, a);
        await Expect(new SearchFilter { Furnishing = ["partial", "full"] }, a, b);
        await Expect(new SearchFilter { BedTypes = ["queen"] }, a);
        await Expect(new SearchFilter { PropertyTypes = ["hdb", "apartment"] }, b, c);
        await Expect(new SearchFilter { Arrangements = ["shared_room"] }, b);
        await Expect(new SearchFilter { GroupSize = 2 }, b);
        await Expect(new SearchFilter { MaxSharing = 2 }, a);
        await Expect(new SearchFilter { Cooking = ["full"] }, a);
        await Expect(new SearchFilter { Cooking = ["full", "light"] }, a, b);
        await Expect(new SearchFilter { Smoking = ["not_allowed"] }, a);
        await Expect(new SearchFilter { Pets = ["allowed", "restricted", "not_allowed"] });
        await Expect(new SearchFilter { OwnerStaying = "yes" }, b);
        await Expect(new SearchFilter { OwnerStaying = "no" }, a);
        await Expect(new SearchFilter { ForGender = "female" }, a, b);
        await Expect(new SearchFilter { ForGender = "male" }, b);
        await Expect(new SearchFilter { CouplesWelcome = true }, a);
        await Expect(new SearchFilter { CouplesWelcome = false }, a, b, c);
        var shown = (await SearchAsync(host, new SearchFilter { Country = C }, pageSize: 50)).Page!.Items.ToDictionary(i => i.ListingId, i => i.ForGender);
        Assert.Equal(("female", "both", "unknown"), (shown[a.ListingId], shown[b.ListingId], shown[c.ListingId]));
        await Expect(new SearchFilter { Availability = new AvailabilityFilter { MoveIn = new DateOnly(2027, 1, 15) } }, a, c);
        await Expect(new SearchFilter { Availability = new AvailabilityFilter { MoveIn = new DateOnly(2027, 1, 15), FlexibleDays = 17 } }, a, b, c);
        await Expect(new SearchFilter { Availability = new AvailabilityFilter { LeaseMonths = 6 } }, a, c);
        await Expect(new SearchFilter { Availability = new AvailabilityFilter { LeaseMonths = 30 } }, a, c);
        await Expect(new SearchFilter { Availability = new AvailabilityFilter { LeaseMonths = 12 } }, a, b, c);
        await Expect(new SearchFilter { RecentlyConfirmedDays = 7 }, a);
        await Expect(new SearchFilter { RequiredAmenities = [1, 3] }, a);
        await Expect(new SearchFilter { RequiredAmenities = [1] }, a, b);
        await Expect(new SearchFilter { AdvertiserTypes = ["owner"] });
        await Expect(new SearchFilter { ContactVerified = true });
        await Expect(new SearchFilter { HasPhotos = true });
        await Expect(new SearchFilter { Keywords = "NTU" }, a);
        await Expect(new SearchFilter { Keywords = "studios" }, c);
        await Expect(new SearchFilter { Keywords = "ဗဟို" }, b);
        await Expect(new SearchFilter { Keywords = "NTU", RoomTypes = ["studio"] });

        await using var scope = host.Services.CreateAsyncScope();
        var count = await scope.ServiceProvider.GetRequiredService<SearchService>().CountAsync(new SearchFilter { Country = C, Cooking = ["full", "light"] }, CancellationToken.None);
        Assert.Equal(2, count.Count);
    }

    [Theory]
    [InlineData(SearchValues.BestMatch)]
    [InlineData(SearchValues.PriceAsc)]
    [InlineData(SearchValues.PriceDesc)]
    [InlineData(SearchValues.LowestMoveIn)]
    [InlineData(SearchValues.Latest)]
    [InlineData(SearchValues.RecentlyUpdated)]
    [InlineData(SearchValues.EarliestAvailable)]
    [InlineData(SearchValues.FewestOccupants)]
    [InlineData(SearchValues.RecentlyConfirmed)]
    public async Task Pages_never_skip_or_repeat_on_unchanged_data(string sort)
    {
        using var host = db.CreateSearchHost();
        var country = "P" + (char)('A' + Array.IndexOf(Sorts, sort));
        for (var i = 0; i < 23; i++)
        {
            var s = Snapshot(country) with
            {
                Price = new PriceContract(700m + (100m * (i % 3)), "SGD", "per_room", "monthly"),
                AvailableFrom = new DateOnly(2027, 1, 1).AddDays(i % 4),
                CurrentOccupants = i % 4 == 0 ? null : i % 3,
                DepositStatus = i % 5 == 0 ? "unknown" : "required",
                PublishedAt = Now.AddDays(-(i % 6)),
                UpdatedAt = Now.AddHours(-(i % 2)),
                AvailabilityConfirmedAt = i % 3 == 0 ? null : Now.AddDays(-(i % 2)),
            };
            await IndexAsync(host, ListingIndexProjection.Build(s));
        }

        var filter = new SearchFilter { Country = country, Sort = sort, Price = sort is SearchValues.PriceAsc or SearchValues.PriceDesc ? new PriceFilter { Basis = "per_room" } : null };
        var all = (await SearchAsync(host, filter, pageSize: 50)).Page!.Items.Select(x => x.ListingId).ToList();
        Assert.Equal(23, all.Count);

        var paged = new List<Guid>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = await SearchAsync(host, filter, cursor, pageSize: 4);
            Assert.Equal(SearchOutcome.Ok, page.Outcome);
            paged.AddRange(page.Page!.Items.Select(x => x.ListingId));
            cursor = page.Page.NextCursor;
            pages++;
        }
        while (cursor is not null && pages < 20);

        Assert.Equal(all, paged);
        Assert.Equal(6, pages);
    }

    private static readonly string[] Sorts = [SearchValues.BestMatch, SearchValues.PriceAsc, SearchValues.PriceDesc, SearchValues.LowestMoveIn, SearchValues.Latest, SearchValues.RecentlyUpdated, SearchValues.EarliestAvailable, SearchValues.FewestOccupants, SearchValues.RecentlyConfirmed];

    [Fact]
    public async Task Sorts_put_unknown_values_last_and_order_by_the_named_field()
    {
        using var host = db.CreateSearchHost();
        const string C = "QF";
        var none = ListingIndexProjection.Build(Snapshot(C) with { CurrentOccupants = null, AvailabilityConfirmedAt = null, DepositStatus = "unknown", DepositAmount = null });
        var two = ListingIndexProjection.Build(Snapshot(C) with { CurrentOccupants = 2, AvailabilityConfirmedAt = Now.AddDays(-3), Price = new PriceContract(900m, "SGD", "per_room", "monthly") });
        var zero = ListingIndexProjection.Build(Snapshot(C) with { CurrentOccupants = 0, AvailabilityConfirmedAt = Now.AddDays(-1), Price = new PriceContract(1500m, "SGD", "per_room", "monthly") });
        foreach (var d in new[] { none, two, zero })
        {
            await IndexAsync(host, d);
        }

        Assert.Equal([zero.ListingId, two.ListingId, none.ListingId], await IdsAsync(host, new SearchFilter { Country = C, Sort = SearchValues.FewestOccupants }));
        Assert.Equal([zero.ListingId, two.ListingId, none.ListingId], await IdsAsync(host, new SearchFilter { Country = C, Sort = SearchValues.RecentlyConfirmed }));
        Assert.Equal([two.ListingId, zero.ListingId, none.ListingId], await IdsAsync(host, new SearchFilter { Country = C, Sort = SearchValues.LowestMoveIn }));
        Assert.Equal([zero.ListingId, none.ListingId, two.ListingId], await IdsAsync(host, new SearchFilter { Country = C, Sort = SearchValues.PriceDesc, Price = new PriceFilter { Basis = "per_room" } }));
    }

    [Fact]
    public async Task Best_match_prefers_fresh_or_recently_confirmed_listings_and_caps_stale_ones()
    {
        using var host = db.CreateSearchHost();
        const string C = "QC";
        var fresh = ListingIndexProjection.Build(Snapshot(C) with { PublishedAt = Now.AddDays(-1) });
        var confirmed = ListingIndexProjection.Build(Snapshot(C) with { PublishedAt = Now.AddDays(-30), AvailabilityConfirmedAt = Now.AddDays(-2) });
        var stale = ListingIndexProjection.Build(Snapshot(C) with { PublishedAt = Now.AddDays(-25) });
        var staleComplete = ListingIndexProjection.Build(Snapshot(C, "Room") with { PublishedAt = Now.AddDays(-22), TitleMy = "အခန်း" });
        foreach (var d in new[] { stale, fresh, staleComplete, confirmed })
        {
            await IndexAsync(host, d);
        }

        var result = await SearchAsync(host, new SearchFilter { Country = C });
        var items = result.Page!.Items;
        Assert.Equal([fresh.ListingId, confirmed.ListingId], items.Take(2).Select(i => i.ListingId));
        Assert.Equal(staleComplete.ListingId, items[2].ListingId);
        Assert.All(items, i => Assert.NotNull(i.Score));
        Assert.True(items[0].Score > items[1].Score);
    }

    [Fact]
    public async Task Boundaries_derived_deposits_and_unknown_rules_follow_the_specification()
    {
        using var host = db.CreateSearchHost();
        const string C = "QJ";
        // Deposit stated as 1.5 months of a 1000 rent: filtered as 1500.
        var months = ListingIndexProjection.Build(Snapshot(C) with { DepositAmount = null, DepositMonths = 1.5m, AvailabilityConfirmedAt = Now.AddDays(-7) });
        var justOutside = ListingIndexProjection.Build(Snapshot(C) with { DepositAmount = 1500.01m, AvailabilityConfirmedAt = Now.AddDays(-7).AddSeconds(-1), VisitorPolicy = "unknown" });
        foreach (var d in new[] { months, justOutside })
        {
            await IndexAsync(host, d);
        }

        async Task Expect(SearchFilter filter, params ListingIndexDocument[] expected)
        {
            filter = filter with { Country = C };
            var ids = await IdsAsync(host, filter);
            Assert.Equal(expected.Select(e => e.ListingId).Order(), ids.Order());
            await using var scope = host.Services.CreateAsyncScope();
            Assert.Equal(expected.Length, (await scope.ServiceProvider.GetRequiredService<SearchService>().CountAsync(filter, CancellationToken.None)).Count);
        }

        await Expect(new SearchFilter { MaxDeposit = 1500m }, months);
        await Expect(new SearchFilter { MaxDeposit = 1499.99m });
        await Expect(new SearchFilter { MaxMoveInTotal = 2500m }, months);
        await Expect(new SearchFilter { RecentlyConfirmedDays = 7 }, months);
        await Expect(new SearchFilter { Visitors = ["allowed", "restricted", "not_allowed"] }, months);
        await Expect(new SearchFilter { RoomTypes = ["common"], BathroomTypes = ["shared"], BedTypes = ["single"] }, months, justOutside);
        await Expect(new SearchFilter { Price = new PriceFilter { Basis = "per_room", Min = 1000m, Max = 1000m } }, months, justOutside);
    }

    [Fact]
    public async Task Every_search_word_must_fit_the_title_the_town_or_a_station_near()
    {
        using var host = db.CreateSearchHost();
        const string C = "QW";
        ListingIndexDocument Titled(string? en, string? my = null) => ListingIndexProjection.Build(Snapshot(C) with { TitleEn = en, TitleMy = my });
        var master = Titled("Master room for one lady");
        var common = Titled("Common room, near the park");
        var women = Titled(null, "အမျိုးသမီး တစ်ဦးတည်း နေရန်");
        var men = Titled(null, "အမျိုးသား အခန်းငှားရန်");
        var bed = Titled("Bed space 100% new");
        foreach (var d in new[] { master, common, women, men, bed })
        {
            await IndexAsync(host, d);
        }

        // Made-up towns: the common room and the women's room are in one, the bed space in the other.
        await db.ExecuteAsync("admin", $"""
            INSERT INTO search.area (area_id, country_code, key, type, parent_id, name_en, name_my, last_version) VALUES
              (990100, '{C}', 'qw-region', 'region', NULL, 'Westland Region', 'အနောက်ပိုင်း', 1),
              (990101, '{C}', 'qw-harbour', 'planning_area', 990100, 'Clemenhill West', 'ကလီမင်', 1),
              (990102, '{C}', 'qw-bedok', 'planning_area', 990100, 'Bedrock East', NULL, 1);
            UPDATE search.room_listing_index SET area_id = 990101 WHERE listing_id IN ('{common.ListingId}', '{women.ListingId}');
            UPDATE search.room_listing_index SET area_id = 990102 WHERE listing_id = '{bed.ListingId}';
            INSERT INTO search.transit_station (station_id, country_code, key, name_en, name_my, location, opened_on, closed_on, last_version) VALUES
              (990201, '{C}', 'qw-near', 'Commonhaven', 'ဘူဂစ်လေး', ST_SetSRID(ST_MakePoint(103.8, 1.3), 4326)::geography, '2020-01-01', NULL, 1),
              (990202, '{C}', 'qw-future', 'Futuria', NULL, ST_SetSRID(ST_MakePoint(103.8, 1.3), 4326)::geography, '2099-01-01', NULL, 1);
            INSERT INTO search.listing_station_distance (listing_id, station_id, distance_m) VALUES
              ('{master.ListingId}', 990201, 1000), ('{women.ListingId}', 990201, 1001), ('{master.ListingId}', 990202, 100);
            """);

        async Task Expect(string keywords, params ListingIndexDocument[] expected)
        {
            var ids = await IdsAsync(host, new SearchFilter { Country = C, Keywords = keywords });
            Assert.True(expected.Select(e => e.ListingId).Order().SequenceEqual(ids.Order()), $"'{keywords}' found {ids.Count} rooms, not the {expected.Length} expected.");
        }

        // Every word counts; one shared word is not enough.
        await Expect("master room", master);
        await Expect("room", master, common);
        await Expect("ROOM, lady", master);
        await Expect("master bed");

        // The town, in both languages, also together with a word of the title; not the region above it.
        await Expect("Clemenhill", common, women);
        await Expect("Clemenhill common", common);
        await Expect("ကလီမင်", common, women);
        await Expect("clemenhill west", common, women);
        await Expect("Westland");

        // An open station within the usual distance, also with a word of the title.
        await Expect("Commonhaven", master);
        await Expect("commonhaven lady", master);
        await Expect("commonhaven park");
        await Expect("ဘူဂစ်", master);
        await Expect("Futuria");

        // Similar to a whole word, not to a part of one: "common" is not Commonhaven, near which the master room is.
        await Expect("common", common);

        // A typing mistake in a long English word, never in a short one: "bed" is not "Bedrock", and here not "bad".
        await Expect("clemnhill", common, women);
        await Expect("comon", common);
        await Expect("bed", bed);
        await Expect("bad");

        // Myanmar words as they are written: men are not women.
        await Expect("အမျိုးသား", men);
        await Expect("အမျိုးသမီး", women);
        await Expect("အခန်း", men);

        // Signs are text, not commands or wildcards; words without a meaning of their own narrow nothing.
        await Expect("-room", master, common);
        await Expect("%အခန်း");
        await Expect("အမျိုး_ား");
        await Expect("the park", common);
        await Expect("lady' OR 1=1 --");
    }

    [Fact]
    public async Task Concurrent_index_writes_for_one_listing_end_in_the_newest_version()
    {
        using var host = db.CreateSearchHost();
        const string C = "QK";
        for (var i = 0; i < 10; i++)
        {
            var doc = ListingIndexProjection.Build(Snapshot(C));
            async Task<IndexOutcome> Write(Func<IListingIndexWriter, Task<IndexOutcome>> write)
            {
                await using var scope = host.Services.CreateAsyncScope();
                return await write(scope.ServiceProvider.GetRequiredService<IListingIndexWriter>());
            }

            var outcomes = await Task.WhenAll(
                Write(w => w.UpsertAsync(doc, 5, CancellationToken.None)),
                Write(w => w.RemoveAsync(doc.ListingId, 6, CancellationToken.None)));
            Assert.Equal(IndexOutcome.Applied, outcomes[1]);
            Assert.Equal(6, await db.ScalarAsync<long>("admin", $"SELECT last_version FROM search.index_state WHERE listing_id = '{doc.ListingId}'"));
            Assert.Equal(0, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.room_listing_index WHERE listing_id = '{doc.ListingId}'"));
        }
    }

    [Fact]
    public async Task Best_match_scores_stay_fixed_across_pages_while_time_moves_on()
    {
        var clock = new MovableClock(Now);
        using var host = db.CreateSearchHost(clock: clock);
        const string C = "QL";
        for (var i = 0; i < 6; i++)
        {
            await IndexAsync(host, ListingIndexProjection.Build(Snapshot(C) with { PublishedAt = Now.AddDays(-i * 1.5) }));
        }

        var filter = new SearchFilter { Country = C };
        var all = (await SearchAsync(host, filter, pageSize: 50)).Page!.Items;
        var paged = new List<SearchItem>();
        string? cursor = null;
        do
        {
            var page = (await SearchAsync(host, filter, cursor, pageSize: 2)).Page!;
            paged.AddRange(page.Items);
            cursor = page.NextCursor;
            clock.Now += TimeSpan.FromMinutes(20);
        }
        while (cursor is not null);

        Assert.Equal(all.Select(i => (i.ListingId, i.Score)), paged.Select(i => (i.ListingId, i.Score)));
        // A fresh query at the later time does score differently: the cursor's asOf is what held the pages still.
        var later = (await SearchAsync(host, filter, pageSize: 50)).Page!.Items;
        Assert.NotEqual(all.Select(i => i.Score), later.Select(i => i.Score));
    }

    [Fact]
    public async Task Index_writes_are_version_checked_and_hidden_listings_do_not_come_back()
    {
        using var host = db.CreateSearchHost();
        const string C = "QD";
        var doc = ListingIndexProjection.Build(Snapshot(C));
        await using var scope = host.Services.CreateAsyncScope();
        var writer = scope.ServiceProvider.GetRequiredService<IListingIndexWriter>();

        Assert.Equal(IndexOutcome.Applied, await writer.UpsertAsync(doc, 2, CancellationToken.None));
        Assert.Equal(IndexOutcome.Stale, await writer.UpsertAsync(doc with { PriceAmount = 1m }, 2, CancellationToken.None));
        Assert.Equal(1000m, (await SearchAsync(host, new SearchFilter { Country = C })).Page!.Items.Single().PriceAmount);
        Assert.Equal(IndexOutcome.Applied, await writer.RemoveAsync(doc.ListingId, 3, CancellationToken.None));
        Assert.Equal(IndexOutcome.Stale, await writer.UpsertAsync(doc, 2, CancellationToken.None));
        Assert.Empty((await SearchAsync(host, new SearchFilter { Country = C })).Page!.Items);
        Assert.Equal(IndexOutcome.Applied, await writer.UpsertAsync(doc, 4, CancellationToken.None));
        Assert.Single((await SearchAsync(host, new SearchFilter { Country = C })).Page!.Items);
    }

    [Theory]
    [InlineData("shweeain_search", "INSERT INTO search.__ef_migrations_history VALUES ('x', 'y')")]
    [InlineData("shweeain_search", "TRUNCATE search.room_listing_index")]
    [InlineData("shweeain_core", "SELECT count(*) FROM search.room_listing_index")]
    [InlineData("shweeain_search", "SELECT count(*) FROM listing.listing")]
    public async Task Roles_cannot_reach_beyond_their_rights(string role, string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync(role, sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }
}
