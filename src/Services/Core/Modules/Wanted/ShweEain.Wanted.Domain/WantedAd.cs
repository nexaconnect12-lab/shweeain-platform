using System.Text;

namespace ShweEain.Wanted.Domain;

/// <summary>Lifecycle settings from configuration (<c>Wanted</c> section); never hard-coded.</summary>
public sealed record WantedSettings(TimeSpan Validity, TimeSpan RepostCooldown, WantedReviewMode ReviewMode)
{
    /// <summary>A request stays online until this long after its move-in date, when that is later than <see cref="Validity"/>.</summary>
    public TimeSpan AfterMoveIn { get; init; }

    /// <summary>The longest a request stays online after one post or repost; never less than <see cref="Validity"/>.</summary>
    public TimeSpan MaxValidity
    {
        get => field > Validity ? field : Validity;
        init;
    }

    /// <summary>The time zone of "today" and of move-in dates.</summary>
    public TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Utc;

    /// <summary>The same rule as for room ads (INV-05). Without a move-in date only the validity counts.</summary>
    public DateTimeOffset EndOf(DateTimeOffset postedAt, DateOnly? moveIn)
    {
        var untilMoveIn = moveIn is { } date ? TimeSpan.FromDays(date.DayNumber - LocalDate(postedAt).DayNumber) + AfterMoveIn : TimeSpan.Zero;
        var days = untilMoveIn > Validity ? untilMoveIn : Validity;
        return postedAt + (days < MaxValidity ? days : MaxValidity);
    }

    public DateOnly LocalDate(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Zone).DateTime);
}

/// <summary>
/// A Room Wanted request or roommate ad (DOMAIN_MODEL.md §5, ADR-0015). The owner is a signed-in user; the ad never
/// carries their name or contact values. Flagged text waits for a moderator (owner decision: same as listings). Only
/// Active ads within their validity are shown to other signed-in users.
/// </summary>
public sealed class WantedAd
{
    /// <summary>Reasons that come from the text; <see cref="WantedReviewReason.ReviewAll"/> comes from the review mode.</summary>
    public static readonly IReadOnlySet<WantedReviewReason> ContentReasons = new HashSet<WantedReviewReason>
    {
        WantedReviewReason.ContactDetailsInText, WantedReviewReason.LinkInText, WantedReviewReason.UnitNumberInText,
        WantedReviewReason.ProtectedAttributeInText, WantedReviewReason.OffensiveWordInText,
        WantedReviewReason.NameInText,
    };

    private static readonly HashSet<WantedState> Editable = new()
    {
        WantedState.Active, WantedState.Paused, WantedState.Expired, WantedState.Found, WantedState.Rejected,
    };

    // Criteria are stored flat so the database can filter on them; enum lists are snake_case text.
    private int[] _stationIds = [];
    private string[] _lineCodes = [];
    private int? _maxDistanceM;
    private decimal? _budgetMax;
    private string? _budgetCurrency;
    private string? _budgetBasis;
    private decimal? _maxDeposit;
    private string[] _roomTypes = [];
    private string[] _arrangements = [];
    private string[] _propertyTypes = [];
    private string[] _cooking = [];
    private int? _groupSize;
    private int? _maxSharing;
    private DateOnly? _moveIn;
    private int? _flexibleDays;
    private int? _leaseMonths;
    private int[] _preferredAmenityIds = [];
    private int[] _areaIds = [];
    private string[] _aboutMe = [];
    private string[] _lookingFor = [];
    private string[] _contactChannels = [];
    private string[] _reviewFlags = [];

    private WantedAd()
    {
        CountryCode = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid OwnerId { get; private set; }

    public string CountryCode { get; private set; }

    public WantedKind Kind { get; private set; }

    public WantedState State { get; private set; }

    /// <summary>The owner's live listing, for <see cref="WantedKind.ExistingTenantSeeking"/> only.</summary>
    public Guid? LinkedListingId { get; private set; }

    public string? DescriptionMy { get; private set; }

    public string? DescriptionEn { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>First time the ad went live; null while a new ad waits for review or after a first rejection.</summary>
    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }

    public DateTimeOffset? RepostedAt { get; private set; }

    public int RepostCount { get; private set; }

    public DateTimeOffset? FoundAt { get; private set; }

    /// <summary>Removed by the owner: gone from My requests and never shown again.</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>When a moderator removed the ad (ADR-0025); it is Archived meanwhile. Null again after an accepted appeal.</summary>
    public DateTimeOffset? RemovedAt { get; private set; }

    /// <summary>Set when the owner's account was deleted while a report case held the ad: it is erased with the case, without waiting (ADR-0019).</summary>
    public DateTimeOffset? OwnerDeletedAt { get; private set; }

    /// <summary>Optimistic concurrency: every change adds one; edits must name the version they were made on.</summary>
    public long Version { get; private set; }

    public WantedCriteria? Criteria => _budgetMax is not { } max
        ? null
        : WantedCriteria.Create(
            _stationIds, _lineCodes, _maxDistanceM, Budget.Create(max, _budgetCurrency!, Wire.Parse<PriceBasis>(_budgetBasis!)), _maxDeposit,
            _roomTypes.Select(Wire.Parse<RoomType>), _arrangements.Select(Wire.Parse<Arrangement>),
            _propertyTypes.Select(Wire.Parse<PropertyType>), _cooking.Select(Wire.Parse<Cooking>),
            _groupSize ?? 1, _maxSharing, _moveIn!.Value, _flexibleDays ?? 0, _leaseMonths, _preferredAmenityIds, _areaIds);

    public Lifestyle Lifestyle => Lifestyle.Create(_aboutMe, _lookingFor);

    public IReadOnlyList<ContactChannel> ContactChannels => [.. _contactChannels.Select(Wire.Parse<ContactChannel>)];

    public IReadOnlySet<WantedReviewReason> ReviewFlags => _reviewFlags.Select(Wire.Parse<WantedReviewReason>).ToHashSet();

    /// <summary>Last time the ad was published or reposted: the order of browse results and the start of the repost cooldown.</summary>
    public DateTimeOffset? FreshAt { get; private set; }

    /// <summary>Kinds that describe what someone is looking for (all but an existing tenant's ad).</summary>
    public static bool IsDemand(WantedKind kind) => kind != WantedKind.ExistingTenantSeeking;

    /// <summary>
    /// A new ad. It goes live at once, or waits for a moderator when <paramref name="contentReasons"/> (the content screen)
    /// finds something or the review mode is <c>All</c>.
    /// </summary>
    public static WantedAd Post(
        Guid id, Guid ownerId, string countryCode, WantedKind kind, WantedContent content,
        IReadOnlySet<WantedReviewReason> contentReasons, DateTimeOffset now, WantedSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (id == Guid.Empty || ownerId == Guid.Empty)
        {
            throw new WantedDomainException("wanted.id_required", "An ID and an owner are required.");
        }

        if (countryCode is not { Length: 2 } || !countryCode.All(char.IsAsciiLetterUpper))
        {
            throw new WantedDomainException("wanted.country_invalid", "A two-letter country code is required.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new WantedDomainException("wanted.kind_invalid", "Unknown kind of ad.");
        }

        var ad = new WantedAd { Id = id, OwnerId = ownerId, CountryCode = countryCode, Kind = kind, CreatedAt = now, UpdatedAt = now, Version = 1 };
        ad.Apply(content);
        ad.SetFlags(ReasonsFor(contentReasons, settings, changed: true));
        if (ad.NeedsReviewBeforeShowing(settings))
        {
            ad.State = WantedState.PendingReview;
        }
        else
        {
            ad.Publish(now, settings);
        }

        return ad;
    }

    /// <summary>
    /// Replaces the content. A live ad whose new content needs review is hidden until a moderator approves it; a hidden
    /// ad keeps the reasons, so showing it again (resume, repost, resubmit) goes to review (the Phase 14 lesson: hiding,
    /// editing and showing again must not skip review). Returns whether the change waits for a moderator.
    /// </summary>
    public bool Edit(WantedContent content, IReadOnlySet<WantedReviewReason> contentReasons, DateTimeOffset now, WantedSettings settings)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(settings);
        if (State == WantedState.PendingReview)
        {
            throw new WantedDomainException("wanted.invalid_state", "The ad is being reviewed; it can be changed after the decision.");
        }

        Require(Editable);
        var changed = !SameContent(content);
        if (!changed)
        {
            return false;
        }

        var moveIn = _moveIn;
        Apply(content);
        if (_moveIn != moveIn && State is WantedState.Active or WantedState.Paused && FreshAt is { } posted)
        {
            // A date that has passed counts as today, so correcting an old one never ends the request at once.
            var today = settings.LocalDate(now);
            ExpiresAt = settings.EndOf(posted, _moveIn > today ? _moveIn : today);
        }

        SetFlags(ReasonsFor(contentReasons, settings, changed));
        var held = NeedsReviewBeforeShowing(settings);
        if (held && State == WantedState.Active)
        {
            State = WantedState.PendingReview;
        }

        Touch(now);
        return held;
    }

    public void Pause(DateTimeOffset now)
    {
        Require(WantedState.Active);
        State = WantedState.Paused;
        Touch(now);
    }

    /// <summary>Paused → Active (or waiting for review after a flagged edit, or Expired when its validity ended meanwhile).</summary>
    public void Resume(DateTimeOffset now, WantedSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Require(WantedState.Paused);
        State = ExpiresAt <= now ? WantedState.Expired
            : NeedsReviewBeforeShowing(settings) ? WantedState.PendingReview
            : WantedState.Active;
        Touch(now);
    }

    /// <summary>The person found what they were looking for: the ad closes, and can be reposted later.</summary>
    public void MarkFound(DateTimeOffset now)
    {
        Require(WantedState.Active, WantedState.Paused, WantedState.Expired);
        State = WantedState.Found;
        FoundAt = now;
        Touch(now);
    }

    public void Archive(DateTimeOffset now)
    {
        Require(WantedState.Active, WantedState.Paused, WantedState.Expired, WantedState.Found, WantedState.Rejected);
        State = WantedState.Archived;
        Touch(now);
    }

    /// <summary>When the cooldown since the last publication or repost ends; null when the ad cannot be reposted in its state.</summary>
    public DateTimeOffset? RepostAvailableAt(DateTimeOffset now, WantedSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (State is not (WantedState.Active or WantedState.Expired or WantedState.Found) || FreshAt is not { } last)
        {
            return null;
        }

        var available = last + settings.RepostCooldown;
        return available > now ? available : now;
    }

    /// <summary>
    /// A new validity with a confirmed move-in date (demand kinds). The cooldown runs from the last publication or
    /// repost in every state, so closing and reposting cannot bump an ad more often (Phase 14 security review M1).
    /// </summary>
    public void Repost(DateOnly? moveIn, DateTimeOffset now, WantedSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Require(WantedState.Active, WantedState.Expired, WantedState.Found);
        if (FreshAt is not { } last)
        {
            throw new WantedDomainException("wanted.invalid_state", "Only an ad that was published can be reposted.");
        }

        if (last + settings.RepostCooldown > now)
        {
            throw new WantedDomainException("wanted.repost_cooldown", $"The ad can be reposted after {last + settings.RepostCooldown:O}.");
        }

        if (IsDemand(Kind))
        {
            var date = moveIn ?? throw new WantedDomainException("wanted.move_in_required", "Confirm the move-in date to repost.");
            SetCriteria(Criteria!.WithMoveIn(date));
        }

        RepostedAt = now;
        FreshAt = now;
        RepostCount++;
        ExpiresAt = settings.EndOf(now, _moveIn);
        State = NeedsReviewBeforeShowing(settings) ? WantedState.PendingReview : WantedState.Active;
        Touch(now);
    }

    /// <summary>An Active ad past its validity becomes Expired (maintenance).</summary>
    public bool ExpireIfDue(DateTimeOffset now)
    {
        if (State != WantedState.Active || ExpiresAt is not { } expires || expires > now)
        {
            return false;
        }

        State = WantedState.Expired;
        Touch(now);
        return true;
    }

    /// <summary>
    /// A moderator approves: a new ad starts its validity now; an ad that was live before keeps its expiry (an edit or a
    /// resubmission is not a free repost) and becomes Expired if that has passed.
    /// </summary>
    public void Approve(DateTimeOffset now, WantedSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Require(WantedState.PendingReview);
        _reviewFlags = [];
        if (PublishedAt is null)
        {
            Publish(now, settings);
            Touch(now);
            return;
        }

        State = ExpiresAt <= now ? WantedState.Expired : WantedState.Active;
        Touch(now);
    }

    public void Reject(DateTimeOffset now)
    {
        Require(WantedState.PendingReview);
        State = WantedState.Rejected;
        Touch(now);
    }

    /// <summary>A rejected ad, corrected, goes back to a moderator with its reasons (unless review mode is <c>None</c>).</summary>
    public void Resubmit(IReadOnlySet<WantedReviewReason> contentReasons, DateTimeOffset now, WantedSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Require(WantedState.Rejected);
        if (settings.ReviewMode == WantedReviewMode.None)
        {
            _reviewFlags = [];
            if (PublishedAt is null)
            {
                Publish(now, settings);
            }
            else
            {
                State = ExpiresAt <= now ? WantedState.Expired : WantedState.Active;
            }

            Touch(now);
            return;
        }

        SetFlags(ReasonsFor(contentReasons, settings, changed: true));
        State = WantedState.PendingReview;
        Touch(now);
    }

    /// <summary>Soft delete by the owner. An Active ad is paused or closed first, so a live ad never vanishes in one tap.</summary>
    public void Delete(DateTimeOffset now)
    {
        if (DeletedAt is not null)
        {
            throw new WantedDomainException("wanted.not_found", "Ad not found.");
        }

        if (State == WantedState.Active)
        {
            throw new WantedDomainException("wanted.invalid_state", "Pause or close the ad before deleting it.");
        }

        State = WantedState.Archived;
        DeletedAt = now;
        Touch(now);
    }

    /// <summary>
    /// Account deletion requested: the ad closes at once, in any state (also while waiting for review). It stays in My
    /// requests, closed, if the person cancels the deletion. Returns whether anything changed.
    /// </summary>
    public bool Withdraw(DateTimeOffset now)
    {
        if (DeletedAt is not null || State == WantedState.Archived)
        {
            return false;
        }

        State = WantedState.Archived;
        Touch(now);
        return true;
    }

    /// <summary>A moderator removes the ad: closed at once in any open state, and marked as removed so the owner can appeal.</summary>
    public void Remove(DateTimeOffset now)
    {
        if (!Withdraw(now))
        {
            throw new WantedDomainException("wanted.invalid_state", "This request is already closed.");
        }

        RemovedAt = now;
    }

    /// <summary>
    /// A removal taken back after an appeal (ADR-0025): Paused, so the owner shows it again themself; Expired when its
    /// validity ended or the owner has no place for another open ad (<paramref name="hasPlace"/>); an ad that was never
    /// shown goes back to the moderators.
    /// </summary>
    public void RestoreAfterAppeal(bool hasPlace, DateTimeOffset now)
    {
        if (RemovedAt is null || DeletedAt is not null)
        {
            throw new WantedDomainException("wanted.invalid_state", "This request was not removed.");
        }

        RemovedAt = null;
        State = PublishedAt is null ? WantedState.PendingReview
            : !hasPlace || ExpiresAt <= now ? WantedState.Expired
            : WantedState.Paused;
        Touch(now);
    }

    /// <summary>The account is deleted but a report case still needs the ad: closed and deleted in any state. Repeating is a no-op.</summary>
    public void CloseForAccountDeletion(DateTimeOffset now)
    {
        OwnerDeletedAt ??= now;
        if (DeletedAt is not null)
        {
            return;
        }

        State = WantedState.Archived;
        DeletedAt = now;
        Touch(now);
    }

    /// <summary>Shown to other signed-in users now.</summary>
    public bool IsVisible(DateTimeOffset now) => State == WantedState.Active && DeletedAt is null && ExpiresAt > now;

    public IReadOnlyList<WantedCommand> AllowedCommands(DateTimeOffset now, WantedSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var commands = new List<WantedCommand>();
        if (DeletedAt is not null)
        {
            return commands;
        }

        if (Editable.Contains(State))
        {
            commands.Add(WantedCommand.Edit);
        }

        switch (State)
        {
            case WantedState.Active:
                commands.Add(WantedCommand.Pause);
                commands.Add(WantedCommand.MarkFound);
                break;
            case WantedState.Paused:
                commands.Add(WantedCommand.Resume);
                commands.Add(WantedCommand.MarkFound);
                break;
            case WantedState.Expired:
                commands.Add(WantedCommand.MarkFound);
                break;
            case WantedState.Rejected:
                commands.Add(WantedCommand.Resubmit);
                break;
        }

        if (RepostAvailableAt(now, settings) is { } available && available <= now)
        {
            commands.Add(WantedCommand.Repost);
        }

        if (State is WantedState.Active or WantedState.Paused or WantedState.Expired or WantedState.Found or WantedState.Rejected)
        {
            commands.Add(WantedCommand.Archive);
        }

        if (State != WantedState.Active)
        {
            commands.Add(WantedCommand.Delete);
        }

        return commands;
    }

    private static HashSet<WantedReviewReason> ReasonsFor(IReadOnlySet<WantedReviewReason> contentReasons, WantedSettings settings, bool changed)
    {
        ArgumentNullException.ThrowIfNull(contentReasons);
        return settings.ReviewMode switch
        {
            WantedReviewMode.None => [],
            WantedReviewMode.All when changed => contentReasons.Where(ContentReasons.Contains).Append(WantedReviewReason.ReviewAll).ToHashSet(),
            _ => contentReasons.Where(ContentReasons.Contains).ToHashSet(),
        };
    }

    private bool NeedsReviewBeforeShowing(WantedSettings settings) => settings.ReviewMode != WantedReviewMode.None && _reviewFlags.Length > 0;

    private void Publish(DateTimeOffset now, WantedSettings settings)
    {
        State = WantedState.Active;
        PublishedAt ??= now;
        FreshAt = now;
        ExpiresAt = settings.EndOf(now, _moveIn);
    }

    private void Apply(WantedContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(content.Lifestyle);
        ArgumentNullException.ThrowIfNull(content.Text);
        if (IsDemand(Kind))
        {
            var criteria = content.Criteria ?? throw new WantedDomainException("wanted.criteria_required", "Say what you are looking for.");
            if (content.LinkedListingId is not null)
            {
                throw new WantedDomainException("wanted.listing_not_allowed", "Only an existing tenant's ad points to a listing.");
            }

            if (Kind == WantedKind.GroupSeeking && criteria.GroupSize < 2)
            {
                throw new WantedDomainException("wanted.group_size_invalid", "A group is 2 or more people.");
            }

            SetCriteria(criteria);
            LinkedListingId = null;
        }
        else
        {
            if (content.Criteria is not null)
            {
                throw new WantedDomainException("wanted.criteria_not_allowed", "An existing tenant's ad describes the room through its listing.");
            }

            LinkedListingId = content.LinkedListingId is { } listing && listing != Guid.Empty
                ? listing
                : throw new WantedDomainException("wanted.listing_required", "Choose the listing of the room you are filling.");
        }

        var channels = WithChat(content.ContactChannels);
        if (channels.Any(c => !Enum.IsDefined(c)))
        {
            throw new WantedDomainException("wanted.contact_channel_invalid", "Unknown contact channel.");
        }

        _aboutMe = [.. content.Lifestyle.AboutMe];
        _lookingFor = [.. content.Lifestyle.LookingFor];
        DescriptionMy = content.Text.My;
        DescriptionEn = content.Text.En;
        _contactChannels = [.. channels.Select(Wire.Of)];
    }

    private void SetCriteria(WantedCriteria c)
    {
        _stationIds = [.. c.StationIds];
        _lineCodes = [.. c.LineCodes];
        _maxDistanceM = c.MaxDistanceM;
        _budgetMax = c.Budget.Max;
        _budgetCurrency = c.Budget.Currency;
        _budgetBasis = Wire.Of(c.Budget.Basis);
        _maxDeposit = c.MaxDeposit;
        _roomTypes = [.. c.RoomTypes.Select(Wire.Of)];
        _arrangements = [.. c.Arrangements.Select(Wire.Of)];
        _propertyTypes = [.. c.PropertyTypes.Select(Wire.Of)];
        _cooking = [.. c.Cooking.Select(Wire.Of)];
        _groupSize = c.GroupSize;
        _maxSharing = c.MaxSharing;
        _moveIn = c.MoveIn;
        _flexibleDays = c.FlexibleDays;
        _leaseMonths = c.LeaseMonths;
        _preferredAmenityIds = [.. c.PreferredAmenityIds];
        _areaIds = [.. c.AreaIds];
    }

    private bool SameContent(WantedContent content) =>
        (content.Criteria is null ? Criteria is null : content.Criteria.SameAs(Criteria))
        && content.LinkedListingId == LinkedListingId
        && content.Lifestyle.SameAs(Lifestyle)
        && content.Text.My == DescriptionMy && content.Text.En == DescriptionEn
        && WithChat(content.ContactChannels).SequenceEqual(ContactChannels);

    /// <summary>
    /// The chat in the app is always offered: a request never shows a number, so without the chat nobody could answer it (K-211).
    /// </summary>
    private static List<ContactChannel> WithChat(IReadOnlyList<ContactChannel>? channels) =>
        [.. (channels ?? []).Append(ContactChannel.InAppChat).Distinct().Order()];

    private void SetFlags(IEnumerable<WantedReviewReason> reasons) => _reviewFlags = [.. reasons.Distinct().Order().Select(Wire.Of)];

    private void Require(params WantedState[] states) => Require(states.ToHashSet());

    private void Require(HashSet<WantedState> states)
    {
        if (DeletedAt is not null)
        {
            throw new WantedDomainException("wanted.not_found", "Ad not found.");
        }

        if (!states.Contains(State))
        {
            throw new WantedDomainException("wanted.invalid_state", $"Not possible while the ad is {Wire.Of(State)}.");
        }
    }

    private void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Version++;
    }
}

/// <summary>snake_case text for enum values, the form used on the wire and in the database (<c>WholeRoom</c> ↔ <c>whole_room</c>).</summary>
public static class Wire
{
    public static string Of<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        var name = value.ToString();
        var builder = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0)
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(c));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    public static bool TryParse<TEnum>(string? text, out TEnum value)
        where TEnum : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<TEnum>())
        {
            if (string.Equals(Of(candidate), text, StringComparison.Ordinal))
            {
                value = candidate;
                return true;
            }
        }

        value = default;
        return false;
    }

    public static TEnum Parse<TEnum>(string text)
        where TEnum : struct, Enum =>
        TryParse<TEnum>(text, out var value) ? value : throw new WantedDomainException("wanted.value_invalid", $"Unknown {typeof(TEnum).Name} value.");
}
