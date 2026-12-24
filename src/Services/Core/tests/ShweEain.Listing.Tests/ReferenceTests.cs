using ShweEain.Reference.Application;
using ShweEain.Reference.Domain;

namespace ShweEain.Listing.Tests;

public sealed class RegulatoryRuleTests
{
    private static readonly DateOnly Start = new(2026, 12, 1);

    internal static RegulatoryRule Rule(
        string key, int value = 6, string propertyType = "hdb", string? flatType = null, decimal? minArea = null,
        LegalReviewStatus status = LegalReviewStatus.Approved, DateOnly? from = null, DateOnly? to = null, RuleKind kind = RuleKind.MaxOccupancy) =>
        RegulatoryRule.Create(key, "SG", new RuleDefinition(
            kind, propertyType, flatType, minArea, value, from ?? Start, to, "https://example.invalid/rule",
            status == LegalReviewStatus.Approved ? Start : null, status));

    [Fact]
    public void Approved_rules_need_a_review_date_and_an_https_source()
    {
        Assert.Equal("reference.rule_review_missing", Assert.Throws<ReferenceDomainException>(() => RegulatoryRule.Create("SG-X", "SG",
            new RuleDefinition(RuleKind.MaxOccupancy, "hdb", null, null, 6, Start, null, "https://example.invalid/", null, LegalReviewStatus.Approved))).Code);
        Assert.Equal("reference.rule_source_invalid", Assert.Throws<ReferenceDomainException>(() => RegulatoryRule.Create("SG-X", "SG",
            new RuleDefinition(RuleKind.MaxOccupancy, "hdb", null, null, 6, Start, null, "http://example.invalid/", null, LegalReviewStatus.Pending))).Code);
    }

    [Fact]
    public void Rules_are_in_force_from_start_until_the_exclusive_end()
    {
        var rule = Rule("SG-A", from: Start, to: Start.AddDays(10));
        Assert.False(rule.IsInForceOn(Start.AddDays(-1)));
        Assert.True(rule.IsInForceOn(Start));
        Assert.False(rule.IsInForceOn(Start.AddDays(10)));
    }

    [Fact]
    public void Matcher_ignores_pending_rules()
    {
        var rules = new[] { Rule("SG-PENDING", status: LegalReviewStatus.Pending) };
        Assert.Null(RuleMatcher.FindApplicable(rules, "SG", RuleKind.MaxOccupancy, "hdb", null, null, Start));
    }

    [Fact]
    public void Matcher_prefers_flat_type_then_largest_reached_minimum_area()
    {
        var rules = new[]
        {
            Rule("SG-GENERAL", 6),
            Rule("SG-LARGE", 8, minArea: 90m),
            Rule("SG-FOUR-ROOM", 5, flatType: "four_room"),
        };

        Assert.Equal("SG-FOUR-ROOM", RuleMatcher.FindApplicable(rules, "SG", RuleKind.MaxOccupancy, "hdb", "four_room", 100m, Start)!.Key);
        Assert.Equal("SG-LARGE", RuleMatcher.FindApplicable(rules, "SG", RuleKind.MaxOccupancy, "hdb", "five_room", 100m, Start)!.Key);
        Assert.Equal("SG-GENERAL", RuleMatcher.FindApplicable(rules, "SG", RuleKind.MaxOccupancy, "hdb", "five_room", 80m, Start)!.Key);

        // A minimum-area rule never applies to an unknown area.
        Assert.Equal("SG-GENERAL", RuleMatcher.FindApplicable(rules, "SG", RuleKind.MaxOccupancy, "hdb", null, null, Start)!.Key);
    }
}

public sealed class ReferenceCacheTests
{
    private sealed class CountingStore : IReferenceStore
    {
        public int Loads { get; private set; }

        public Task<ReferenceSnapshot> LoadAsync(CancellationToken cancellationToken)
        {
            Loads++;
            return Task.FromResult(new ReferenceSnapshot([], [], [RegulatoryRuleTests.Rule("SG-A")]));
        }
    }

    [Fact]
    public async Task Cache_reloads_after_max_age_and_after_invalidation()
    {
        var store = new CountingStore();
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero));
        using var cache = new ReferenceCache();
        var service = new ReferenceDataService(store, cache, new ReferenceOptions { CacheSeconds = 60 }, clock);
        var query = new RuleQuery("SG", RegulatoryRuleKind.MaxOccupancy, "hdb", null, null, new DateOnly(2026, 12, 17));

        Assert.Equal(6, (await service.FindRuleAsync(query, CancellationToken.None))!.Value);
        await service.FindRuleAsync(query, CancellationToken.None);
        Assert.Equal(1, store.Loads);

        clock.Advance(TimeSpan.FromSeconds(61));
        await service.FindRuleAsync(query, CancellationToken.None);
        Assert.Equal(2, store.Loads);

        cache.Invalidate();
        await service.FindRuleAsync(query, CancellationToken.None);
        Assert.Equal(3, store.Loads);
    }
}

internal sealed class ManualClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
