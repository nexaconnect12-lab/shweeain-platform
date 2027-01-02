using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Tests;

/// <summary>The ad rules an administrator can save (ADR-0023).</summary>
public sealed class AdRulesTests
{
    private static readonly AdRules Rules = new(30, 24, 3, AdReviewMode.Flagged, true, 10, 12, 30, 24, AdReviewMode.Flagged, 3, 7, 90, 14, 7, 7, 90);

    [Fact]
    public void The_smallest_and_largest_values_are_accepted()
    {
        new AdRules(7, 1, 0, AdReviewMode.Flagged, false, 1, 1, 7, 1, AdReviewMode.All, 1, 0, 7, 0, 1, 0, 7).Validate();
        new AdRules(90, 168, 14, AdReviewMode.All, true, 50, 30, 90, 168, AdReviewMode.Flagged, 20, 30, 180, 60, 30, 30, 180).Validate();
    }

    public static TheoryData<AdRules, string> Refused => new()
    {
        { Rules with { ListingValidityDays = 6 }, "settings.out_of_range" },
        { Rules with { ListingRepostHours = 169 }, "settings.out_of_range" },
        { Rules with { ListingReminderDays = 15 }, "settings.out_of_range" },
        { Rules with { ListingMaxDrafts = 0 }, "settings.out_of_range" },
        { Rules with { ListingMaxPhotos = 31 }, "settings.out_of_range" },
        { Rules with { WantedValidityDays = 91 }, "settings.out_of_range" },
        { Rules with { WantedRepostHours = 0 }, "settings.out_of_range" },
        { Rules with { WantedMaxOpenAds = 21 }, "settings.out_of_range" },
        { Rules with { ListingDaysAfterMoveIn = 31 }, "settings.out_of_range" },
        { Rules with { ListingMaxValidityDays = 181 }, "settings.out_of_range" },
        { Rules with { ListingCheckDays = 61 }, "settings.out_of_range" },
        { Rules with { ListingAnswerDays = 0 }, "settings.out_of_range" },
        { Rules with { WantedDaysAfterMoveIn = -1 }, "settings.out_of_range" },
        { Rules with { WantedMaxValidityDays = 6 }, "settings.out_of_range" },
        { Rules with { ListingMaxValidityDays = 29 }, "settings.max_days_too_short" },
        { Rules with { WantedMaxValidityDays = 29 }, "settings.max_days_too_short" },
        { Rules with { ListingValidityDays = 7, ListingReminderDays = 7 }, "settings.reminder_too_long" },
        { Rules with { ListingReview = AdReviewMode.Off }, "settings.review_required" },
        { Rules with { WantedReview = AdReviewMode.Off }, "settings.review_required" },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void Other_values_are_refused(AdRules rules, string code) =>
        Assert.Equal(code, Assert.Throws<AdminDomainException>(rules.Validate).Code);

    [Fact]
    public void Only_what_changed_is_described()
    {
        Assert.Null((Rules with { }).ChangesFrom(Rules));
        Assert.Equal(
            "room ads, review: flagged → all; room ads, review first ad: yes → no; Room Wanted ads, open ads: 3 → 5",
            (Rules with { ListingReview = AdReviewMode.All, ListingReviewFirst = false, WantedMaxOpenAds = 5 }).ChangesFrom(Rules));
    }
}
