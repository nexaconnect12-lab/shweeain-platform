using System.Globalization;
using System.Text;

namespace ShweEain.Profile.Domain;

/// <summary>A rule of the Profile domain was broken. <see cref="Code"/> is a stable error code (API_DESIGN.md §4).</summary>
public sealed class ProfileDomainException : Exception
{
    public ProfileDomainException()
    {
    }

    public ProfileDomainException(string message)
        : base(message)
    {
        Code = "profile.invalid";
    }

    public ProfileDomainException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = "profile.invalid";
    }

    public ProfileDomainException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; } = "profile.invalid";
}

/// <summary>App language (FR-I18N-01). Stored and sent as <c>my</c> or <c>en</c>.</summary>
public enum Language
{
    My = 0,
    En = 1,
}

/// <summary>Light or dark theme, or follow the device.</summary>
public enum Appearance
{
    System = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>
/// Which notifications the user wants (FR-ACC-06). They take effect when the notification channels exist (Phase 16);
/// marketing is separate and needs explicit consent (<see cref="UserProfile.MarketingConsentAt"/>, PDPA, C-06).
/// </summary>
public sealed record NotificationPreferences(bool SavedSearchAlerts, bool Messages, bool ListingReminders)
{
    public static readonly NotificationPreferences Default = new(SavedSearchAlerts: true, Messages: true, ListingReminders: true);
}

/// <summary>
/// The profile of one account (DOMAIN_MODEL.md §4). <see cref="UserId"/> is the Keycloak <c>sub</c>; credentials,
/// e-mail and sessions stay in Keycloak (ADR-0004). Created on first use from a valid access token.
/// </summary>
public sealed class UserProfile
{
    private UserProfile()
    {
    }

    public Guid UserId { get; private set; }

    /// <summary>Optional public name. Null means the apps show a neutral label, never the e-mail address.</summary>
    public string? DisplayName { get; private set; }

    public Language Language { get; private set; }

    public Appearance Appearance { get; private set; }

    public NotificationPreferences Notifications { get; private set; } = NotificationPreferences.Default;

    /// <summary>When the user agreed to marketing messages; null = no consent (the default).</summary>
    public DateTimeOffset? MarketingConsentAt { get; private set; }

    /// <summary>Version of the terms of use the person accepted last; null = none yet (ADR-0031).</summary>
    public int? TermsVersion { get; private set; }

    public DateTimeOffset? TermsAcceptedAt { get; private set; }

    /// <summary>Raised with every change of the block list; replicas apply only newer versions.</summary>
    public long BlocksVersion { get; private set; }

    public DateTimeOffset? DeletionRequestedAt { get; private set; }

    /// <summary>The account is deleted once this time has passed, unless the user cancels before.</summary>
    public DateTimeOffset? DeletionScheduledFor { get; private set; }

    /// <summary>Set when the deletion worker begins closing the account; from then on it can no longer be cancelled.</summary>
    public DateTimeOffset? DeletionStartedAt { get; private set; }

    /// <summary>When the user's public listings were hidden for the pending deletion; null until that succeeded (retried by the worker).</summary>
    public DateTimeOffset? DeletionListingsHiddenAt { get; private set; }

    /// <summary>Failed deletion runs so far; each failure postpones the next try (<see cref="DeletionRetryAt"/>).</summary>
    public int DeletionAttempts { get; private set; }

    /// <summary>Earliest time of the next deletion run after a failure, so failing accounts do not hold up others.</summary>
    public DateTimeOffset? DeletionRetryAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool DeletionPending => DeletionScheduledFor is not null;

    /// <summary>Set while an administrator has suspended the account (Phase 20, ADR-0018); the Admin module keeps the record.</summary>
    public DateTimeOffset? SuspendedAt { get; private set; }

    public bool IsSuspended => SuspendedAt is not null;

    /// <summary>True while the account may not post, message or report: a deletion is pending or it is suspended.</summary>
    public bool Restricted => DeletionPending || IsSuspended;

    /// <summary>Suspends the account; suspending again keeps the first time.</summary>
    public void Suspend(DateTimeOffset now)
    {
        SuspendedAt ??= now;
        UpdatedAt = now;
    }

    /// <summary>Lifts a suspension; lifting an account that is not suspended changes nothing.</summary>
    public void Unsuspend(DateTimeOffset now)
    {
        if (SuspendedAt is not null)
        {
            SuspendedAt = null;
            UpdatedAt = now;
        }
    }

    public static UserProfile Create(Guid userId, Language language, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ProfileDomainException("profile.user_required", "A user ID is required.");
        }

        return new UserProfile
        {
            UserId = userId,
            Language = language,
            Appearance = Appearance.System,
            Notifications = NotificationPreferences.Default,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    /// <summary>Sets or clears (null or blank) the display name; see <see cref="DisplayNames.Normalize"/>.</summary>
    public void Rename(string? displayName, int maxLength, DateTimeOffset now)
    {
        DisplayName = DisplayNames.Normalize(displayName, maxLength);
        UpdatedAt = now;
    }

    public void ChangeSettings(Language? language, Appearance? appearance, NotificationPreferences? notifications, DateTimeOffset now)
    {
        Language = language ?? Language;
        Appearance = appearance ?? Appearance;
        Notifications = notifications ?? Notifications;
        UpdatedAt = now;
    }

    /// <summary>Records consent with its time, or withdraws it. Giving consent again keeps the first time.</summary>
    public void SetMarketingConsent(bool consent, DateTimeOffset now)
    {
        MarketingConsentAt = consent ? MarketingConsentAt ?? now : null;
        UpdatedAt = now;
    }

    /// <summary>Records that the person accepted <paramref name="version"/>. Accepting it again keeps the first time.</summary>
    public void AcceptTerms(int version, int currentVersion, DateTimeOffset now)
    {
        if (version < 1 || version != currentVersion)
        {
            throw new ProfileDomainException("profile.terms_outdated", "These are not the current terms of use; read them again.");
        }

        if (TermsVersion != version)
        {
            TermsVersion = version;
            TermsAcceptedAt = now;
            UpdatedAt = now;
        }
    }

    public long NextBlocksVersion()
    {
        BlocksVersion++;
        return BlocksVersion;
    }

    /// <summary>
    /// Schedules deletion after the grace period (FR-ACC-05). Asking again while a request is pending keeps the
    /// original schedule, so the deletion can never be pushed back by repeating the request.
    /// </summary>
    public void RequestDeletion(DateTimeOffset now, TimeSpan gracePeriod)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(gracePeriod, TimeSpan.Zero);

        if (DeletionPending)
        {
            return;
        }

        DeletionRequestedAt = now;
        DeletionScheduledFor = now + gracePeriod;
        UpdatedAt = now;
    }

    public void CancelDeletion(DateTimeOffset now)
    {
        if (!DeletionPending)
        {
            throw new ProfileDomainException("profile.no_deletion_pending", "No account deletion is pending.");
        }

        if (DeletionStartedAt is not null)
        {
            throw new ProfileDomainException("profile.deletion_in_progress", "The account is already being deleted.");
        }

        DeletionRequestedAt = null;
        DeletionScheduledFor = null;
        DeletionListingsHiddenAt = null;
        DeletionAttempts = 0;
        DeletionRetryAt = null;
        UpdatedAt = now;
    }

    /// <summary>The listings of a pending deletion were hidden. Ignored when no deletion is pending (cancelled meanwhile).</summary>
    public void MarkListingsHidden(DateTimeOffset now)
    {
        if (DeletionPending)
        {
            DeletionListingsHiddenAt ??= now;
        }
    }

    /// <summary>A deletion run failed: the next run waits for <paramref name="delay"/>.</summary>
    public void RecordDeletionFailure(DateTimeOffset now, TimeSpan delay)
    {
        if (!DeletionPending)
        {
            return;
        }

        DeletionAttempts++;
        DeletionRetryAt = now + delay;
        UpdatedAt = now;
    }

    /// <summary>
    /// Waits for the decision on an urgent report (ADR-0020): the next try is after <paramref name="recheck"/>, never later
    /// than <paramref name="longest"/> after the request. False when that time has passed or the deletion already started.
    /// </summary>
    public bool HoldDeletion(DateTimeOffset now, TimeSpan recheck, TimeSpan longest)
    {
        if (DeletionStartedAt is not null || DeletionRequestedAt is not { } requested || now >= requested + longest)
        {
            return false;
        }

        DeletionRetryAt = now + recheck < requested + longest ? now + recheck : requested + longest;
        return true; // UpdatedAt stays: the person sees it, and must not learn of the report from it
    }

    public bool IsDeletionDue(DateTimeOffset now) =>
        DeletionScheduledFor is { } due && due <= now && (DeletionRetryAt is not { } retry || retry <= now);

    /// <summary>Marks the start of the deletion (only once it is due). Repeating it after a failed run keeps the first time.</summary>
    public void BeginDeletion(DateTimeOffset now)
    {
        if (!IsDeletionDue(now))
        {
            throw new ProfileDomainException("profile.deletion_not_due", "The account deletion is not due yet.");
        }

        DeletionStartedAt ??= now;
        UpdatedAt = now;
    }
}

/// <summary>
/// One account hides another: the blocked user's listings disappear from the blocker's search results, and Messaging
/// will refuse conversations between them (Phase 17). Created from a listing, so clients never see account IDs.
/// </summary>
public sealed class UserBlock
{
    private UserBlock()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid BlockedUserId { get; private set; }

    /// <summary>The listing the user blocked from, shown back in the block list (no account ID is ever returned).</summary>
    public Guid? SourceListingId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static UserBlock Create(Guid id, Guid userId, Guid blockedUserId, Guid? sourceListingId, DateTimeOffset now)
    {
        if (id == Guid.Empty || userId == Guid.Empty || blockedUserId == Guid.Empty)
        {
            throw new ProfileDomainException("profile.block_invalid", "Block, user and blocked user IDs are required.");
        }

        if (userId == blockedUserId)
        {
            throw new ProfileDomainException("profile.block_self", "You cannot block yourself.");
        }

        return new UserBlock { Id = id, UserId = userId, BlockedUserId = blockedUserId, SourceListingId = sourceListingId, CreatedAt = now };
    }
}

/// <summary>Display-name rules.</summary>
public static class DisplayNames
{
    /// <summary>
    /// Trims, joins runs of white space into one space and normalises to NFC (Myanmar Unicode, ADR-0009). Blank means
    /// no name. Control, format (except the zero-width joiners Myanmar text uses), separator-line and private-use
    /// characters are refused, and the result may have at most <paramref name="maxLength"/> user-perceived characters.
    /// </summary>
    public static string? Normalize(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var builder = new StringBuilder(value.Length);
        var space = false;
        foreach (var c in value.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                space = true;
                continue;
            }

            if (!Allowed(c))
            {
                throw new ProfileDomainException("profile.display_name_invalid", "The display name contains characters that are not allowed.");
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(c);
        }

        var normalized = builder.ToString().Normalize(NormalizationForm.FormC);
        if (new StringInfo(normalized).LengthInTextElements > maxLength)
        {
            throw new ProfileDomainException("profile.display_name_too_long", $"The display name may have at most {maxLength} characters.");
        }

        return normalized;
    }

    private static bool Allowed(char c) => char.GetUnicodeCategory(c) switch
    {
        UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned => false,
        UnicodeCategory.Format => c is '‌' or '‍',
        _ => true,
    };
}
