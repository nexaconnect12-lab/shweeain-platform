using Npgsql;
using ShweEain.Search.Application;
using static ShweEain.Core.IntegrationTests.SearchReadModelTests;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Golden test for best match v1 (SEARCH_RANKING.md §2–§3): the order and the scores the database returns equal the
/// formula computed independently here from the stored columns, with the default weights.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SearchRankingTests(DatabaseFixture db)
{
    private static readonly DateTimeOffset Now = DatabaseFixture.Now;

    [Fact]
    public async Task Best_match_order_and_scores_follow_the_formula()
    {
        using var host = db.CreateSearchHost();
        const string C = "RK";
        var listings = new[]
        {
            // Fresh and confirmed today, sparse details.
            Snapshot(C, "Fresh") with { PublishedAt = Now.AddDays(-1), AvailabilityConfirmedAt = Now, CookingPolicy = "unknown", SmokingPolicy = "unknown", FloorAreaSqm = null },
            // A week old (one half-life), complete details.
            Snapshot(C, "Week old") with { PublishedAt = Now.AddDays(-7), AvailabilityConfirmedAt = null, PetPolicy = "allowed" },
            // Older than the stale limit (21 days) and never confirmed: freshness capped at 0.1.
            Snapshot(C, "Stale") with { PublishedAt = Now.AddDays(-25), ExpiresAt = Now.AddDays(5), AvailabilityConfirmedAt = null },
            // Same age as "Week old" but confirmed three days ago.
            Snapshot(C, "Confirmed") with { PublishedAt = Now.AddDays(-7), AvailabilityConfirmedAt = Now.AddDays(-3), DepositStatus = "unknown", DepositAmount = null },
        };
        foreach (var listing in listings)
        {
            await IndexAsync(host, ListingIndexProjection.Build(listing));
        }

        var expected = new List<(Guid Id, decimal Score)>();
        await using (var connection = new NpgsqlConnection(db.ConnectionString("admin")))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT listing_id, listed_at, availability_confirmed_at, completeness_score, contact_verified, identity_verified FROM search.room_listing_index WHERE country_code = 'RK'", connection);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var listed = reader.GetFieldValue<DateTimeOffset>(1);
                var confirmed = reader.IsDBNull(2) ? listed : reader.GetFieldValue<DateTimeOffset>(2);
                var age = Math.Max(0, (Now - (confirmed > listed ? confirmed : listed)).TotalDays);
                var freshness = Math.Exp(-Math.Log(2) * age / 7);
                if (age > 21)
                {
                    freshness = Math.Min(freshness, 0.1);
                }

                var trust = (reader.GetBoolean(4) ? 0.5 : 0) + (reader.GetBoolean(5) ? 0.5 : 0);
                // No location input: proximity is neutral (0.5); the reserved soft-preference weight is normalised away.
                var score = ((0.35 * freshness) + (0.20 * reader.GetDouble(3)) + (0.10 * trust) + (0.25 * 0.5)) / (0.35 + 0.20 + 0.10 + 0.25);
                expected.Add((reader.GetGuid(0), Math.Round((decimal)score, 4)));
            }
        }

        var result = await SearchAsync(host, new SearchFilter { Country = C, Sort = SearchValues.BestMatch });
        Assert.Equal(SearchOutcome.Ok, result.Outcome);
        // Ties break by listing_id in PostgreSQL uuid order, which is the order of the hex strings.
        var ordered = expected.OrderByDescending(e => e.Score).ThenBy(e => e.Id.ToString(), StringComparer.Ordinal).ToList();
        Assert.Equal(ordered.Select(e => e.Id), result.Page!.Items.Select(i => i.ListingId));
        Assert.Equal(ordered.Select(e => e.Score), result.Page.Items.Select(i => i.Score!.Value));
        Assert.Equal("Fresh", result.Page.Items[0].TitleEn);
        Assert.Equal("Stale", result.Page.Items[^1].TitleEn);
        Assert.True(result.Page.Items.ToList().FindIndex(i => i.TitleEn == "Confirmed") < result.Page.Items.ToList().FindIndex(i => i.TitleEn == "Week old"));
    }
}
