namespace ShweEain.Admin.Domain;

/// <summary>Which new and changed ads wait for a moderator. The portal cannot choose <see cref="Off"/> (owner decision, ADR-0023).</summary>
public enum AdReviewMode
{
    /// <summary>Ads that an automatic check flags.</summary>
    Flagged,
    All,

    /// <summary>Only from the server's configuration.</summary>
    Off,
}

/// <summary>The smallest and largest value the portal accepts.</summary>
public sealed record AdRuleLimit(int Min, int Max);

/// <summary>The ad rules an administrator can change (ADR-0023): room ads (<c>Listing</c>) and Room Wanted ads (<c>Wanted</c>).</summary>
public sealed record AdRules(
    int ListingValidityDays,
    int ListingRepostHours,
    int ListingReminderDays,
    AdReviewMode ListingReview,
    bool ListingReviewFirst,
    int ListingMaxDrafts,
    int ListingMaxPhotos,
    int WantedValidityDays,
    int WantedRepostHours,
    AdReviewMode WantedReview,
    int WantedMaxOpenAds,
    int ListingDaysAfterMoveIn,
    int ListingMaxValidityDays,
    int ListingCheckDays,
    int ListingAnswerDays,
    int WantedDaysAfterMoveIn,
    int WantedMaxValidityDays)
{
    /// <summary>One limit for both kinds of ad.</summary>
    public static readonly AdRuleLimit ValidityDays = new(7, 90);
    public static readonly AdRuleLimit RepostHours = new(1, 168);

    /// <summary>0 turns the reminder off.</summary>
    public static readonly AdRuleLimit ReminderDays = new(0, 14);
    public static readonly AdRuleLimit MaxDrafts = new(1, 50);

    /// <summary>The maximum is the most photos an ad can store.</summary>
    public static readonly AdRuleLimit MaxPhotos = new(1, 30);
    public static readonly AdRuleLimit MaxOpenAds = new(1, 20);
    public static readonly AdRuleLimit DaysAfterMoveIn = new(0, 30);
    public static readonly AdRuleLimit MaxValidityDays = new(7, 180);

    /// <summary>0 asks nobody whether the room is still available, and pauses nothing.</summary>
    public static readonly AdRuleLimit CheckDays = new(0, 60);
    public static readonly AdRuleLimit AnswerDays = new(1, 30);

    /// <exception cref="AdminDomainException"><c>settings.out_of_range</c>, <c>settings.reminder_too_long</c>, <c>settings.max_days_too_short</c>, <c>settings.review_required</c>.</exception>
    public void Validate()
    {
        Check(ListingValidityDays, ValidityDays, "Room ads: days online");
        Check(ListingRepostHours, RepostHours, "Room ads: hours before a repost");
        Check(ListingReminderDays, ReminderDays, "Room ads: reminder days");
        Check(ListingMaxDrafts, MaxDrafts, "Room ads: drafts");
        Check(ListingMaxPhotos, MaxPhotos, "Room ads: photos");
        Check(WantedValidityDays, ValidityDays, "Room Wanted ads: days online");
        Check(WantedRepostHours, RepostHours, "Room Wanted ads: hours before a repost");
        Check(WantedMaxOpenAds, MaxOpenAds, "Room Wanted ads: open ads");
        Check(ListingDaysAfterMoveIn, DaysAfterMoveIn, "Room ads: days after the move-in date");
        Check(ListingMaxValidityDays, MaxValidityDays, "Room ads: most days online");
        Check(ListingCheckDays, CheckDays, "Room ads: days before asking again");
        Check(ListingAnswerDays, AnswerDays, "Room ads: days to answer");
        Check(WantedDaysAfterMoveIn, DaysAfterMoveIn, "Room Wanted ads: days after the move-in date");
        Check(WantedMaxValidityDays, MaxValidityDays, "Room Wanted ads: most days online");
        if (ListingMaxValidityDays < ListingValidityDays || WantedMaxValidityDays < WantedValidityDays)
        {
            throw new AdminDomainException("settings.max_days_too_short", "The most days online cannot be fewer than the days online.");
        }

        if (ListingReminderDays >= ListingValidityDays)
        {
            throw new AdminDomainException("settings.reminder_too_long", "The reminder must come after the ad went online: choose fewer reminder days than days online.");
        }

        if (!Reviewed(ListingReview) || !Reviewed(WantedReview))
        {
            throw new AdminDomainException("settings.review_required", "Review cannot be turned off here.");
        }
    }

    /// <summary>What differs from <paramref name="old"/>, for the audit log; null when nothing does.</summary>
    public string? ChangesFrom(AdRules old)
    {
        ArgumentNullException.ThrowIfNull(old);
        var changes = new List<string>();
        void Add(string name, object before, object after)
        {
            if (!before.Equals(after))
            {
                changes.Add($"{name}: {before} → {after}");
            }
        }

        Add("room ads, days online", old.ListingValidityDays, ListingValidityDays);
        Add("room ads, hours before a repost", old.ListingRepostHours, ListingRepostHours);
        Add("room ads, reminder days", old.ListingReminderDays, ListingReminderDays);
        Add("room ads, review", AdminCodes.Of(old.ListingReview), AdminCodes.Of(ListingReview));
        Add("room ads, review first ad", old.ListingReviewFirst ? "yes" : "no", ListingReviewFirst ? "yes" : "no");
        Add("room ads, drafts", old.ListingMaxDrafts, ListingMaxDrafts);
        Add("room ads, photos", old.ListingMaxPhotos, ListingMaxPhotos);
        Add("Room Wanted ads, days online", old.WantedValidityDays, WantedValidityDays);
        Add("Room Wanted ads, hours before a repost", old.WantedRepostHours, WantedRepostHours);
        Add("Room Wanted ads, review", AdminCodes.Of(old.WantedReview), AdminCodes.Of(WantedReview));
        Add("Room Wanted ads, open ads", old.WantedMaxOpenAds, WantedMaxOpenAds);
        Add("room ads, days after the move-in date", old.ListingDaysAfterMoveIn, ListingDaysAfterMoveIn);
        Add("room ads, most days online", old.ListingMaxValidityDays, ListingMaxValidityDays);
        Add("room ads, days before asking again", old.ListingCheckDays, ListingCheckDays);
        Add("room ads, days to answer", old.ListingAnswerDays, ListingAnswerDays);
        Add("Room Wanted ads, days after the move-in date", old.WantedDaysAfterMoveIn, WantedDaysAfterMoveIn);
        Add("Room Wanted ads, most days online", old.WantedMaxValidityDays, WantedMaxValidityDays);
        return changes.Count == 0 ? null : string.Join("; ", changes);
    }

    private static bool Reviewed(AdReviewMode mode) => mode is AdReviewMode.Flagged or AdReviewMode.All;

    private static void Check(int value, AdRuleLimit limit, string name)
    {
        if (value < limit.Min || value > limit.Max)
        {
            throw new AdminDomainException("settings.out_of_range", $"{name}: {limit.Min} to {limit.Max}.");
        }
    }
}

/// <summary>One saved set of ad rules. Rows are only added; the newest applies, and its ID is the revision.</summary>
public sealed class AdRulesVersion
{
    private AdRulesVersion()
    {
    }

    public long Id { get; private set; }

    public AdRules Rules { get; private set; } = null!;

    public Guid ChangedBy { get; private set; }

    public DateTimeOffset ChangedAt { get; private set; }

    public static AdRulesVersion Create(AdRules rules, Guid changedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        return new AdRulesVersion { Rules = rules, ChangedBy = changedBy, ChangedAt = now };
    }
}
