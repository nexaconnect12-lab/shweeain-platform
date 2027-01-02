using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ShweEain.Admin.Domain;

/// <summary>A broken administration rule. <see cref="Code"/> is the stable error code the APIs return.</summary>
public sealed class AdminDomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>What a report is about. Listings and requests are reported in the app; conversations come from Messaging.</summary>
public enum ReportSubjectKind
{
    Listing,
    WantedRequest,
    Conversation,
}

/// <summary>Why something was reported. Stored as snake_case text.</summary>
public enum ReportReason
{
    Scam,
    WrongInformation,
    AlreadyRented,
    Offensive,
    Discriminatory,
    Spam,
    Harassment,

    /// <summary>Danger to a person, or a threat.</summary>
    Danger,
    Other,
}

public enum CaseStatus
{
    Open,
    Resolved,
    Dismissed,
}

/// <summary>What was done about a resolved case. The action itself (removal, suspension) is a separate, audited command.</summary>
public enum CaseOutcome
{
    ContentRemoved,
    AccountSuspended,
    AdvertiserContacted,
    OtherAction,
}

/// <summary>Why a moderator rejected or removed an ad; sent to the advertiser with the notice.</summary>
public enum ModerationReason
{
    Misleading,
    Prohibited,
    Duplicate,
    Discriminatory,
    Scam,
    PoorQuality,
    AlreadyRented,
    Other,
}

/// <summary>Why an account was suspended.</summary>
public enum SuspensionReason
{
    Scam,
    Spam,
    Harassment,
    Discrimination,
    FakeListings,
    Other,
}

/// <summary>The snake_case codes of the administration enums, as stored and sent.</summary>
public static partial class AdminCodes
{
    public static string Of<T>(T value)
        where T : struct, Enum => SnakeCase().Replace(value.ToString(), "$1_$2").ToLowerInvariant();

    /// <summary>Parses a snake_case code; null for anything else (including numbers and other spellings).</summary>
    public static T? Parse<T>(string? code)
        where T : struct, Enum =>
        code is null ? null : Enum.GetValues<T>().Cast<T?>().FirstOrDefault(v => string.Equals(Of(v!.Value), code, StringComparison.Ordinal));

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex SnakeCase();
}

/// <summary>
/// Free text from people (report details, moderator notes): trimmed, NFC, a length limit, and no hidden characters
/// (controls other than new line and tab, format characters other than ZWJ/ZWNJ, separators, private use, unassigned,
/// lone surrogates), the same screen as chat messages (ADR-0017). Blank becomes null.
/// </summary>
public static class FreeText
{
    public static string? Clean(string? value, int maxLength, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (HasLoneSurrogate(value))
        {
            throw new AdminDomainException(field + "_invalid_characters", "The text contains characters that are not allowed.");
        }

        var text = value.Trim().Normalize(NormalizationForm.FormC);
        if (text.Length > maxLength)
        {
            throw new AdminDomainException(field + "_too_long", $"The text can be at most {maxLength} characters.");
        }

        return text.EnumerateRunes().Any(IsForbidden)
            ? throw new AdminDomainException(field + "_invalid_characters", "The text contains characters that are not allowed.")
            : text;
    }

    private static bool HasLoneSurrogate(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(value[i]))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsForbidden(Rune r) => Rune.GetUnicodeCategory(r) switch
    {
        UnicodeCategory.Control => r.Value is not '\n' and not '\t',
        UnicodeCategory.Format => r.Value is not 0x200C and not 0x200D,
        UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate
            or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned => true,
        _ => false,
    };
}

/// <summary>
/// One report from one person. Listing and request reports are filed here; a conversation report is a reference to
/// Messaging's report (<see cref="SourceReportId"/>), which keeps the evidence. The reporter is forgotten when their
/// account is deleted; the report itself stays with its case.
/// </summary>
public sealed class UserReport
{
    public const int MaxDetailsLength = 500;

    private UserReport()
    {
    }

    public Guid Id { get; private set; }

    public Guid CaseId { get; private set; }

    public ReportSubjectKind SubjectKind { get; private set; }

    public Guid SubjectId { get; private set; }

    public Guid? ReporterId { get; private set; }

    public Guid ReportedUserId { get; private set; }

    public ReportReason Reason { get; private set; }

    public string? Details { get; private set; }

    /// <summary>Messaging's report ID for conversation reports (idempotent intake); null otherwise.</summary>
    public Guid? SourceReportId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Reasons a person can choose for a listing or request (conversation reasons come from Messaging).</summary>
    public static readonly IReadOnlySet<ReportReason> ContentReasons = new HashSet<ReportReason>
    {
        ReportReason.Scam, ReportReason.Danger, ReportReason.WrongInformation, ReportReason.AlreadyRented, ReportReason.Offensive, ReportReason.Discriminatory, ReportReason.Other,
    };

    /// <summary>Reasons Messaging sends (ADR-0017).</summary>
    public static readonly IReadOnlySet<ReportReason> ConversationReasons = new HashSet<ReportReason>
    {
        ReportReason.Spam, ReportReason.Scam, ReportReason.Harassment, ReportReason.Danger, ReportReason.Other,
    };

    /// <summary>Reasons staff look at first (owner, 2027-01-01): money, threats, insults and sexual content.</summary>
    public static readonly IReadOnlySet<ReportReason> UrgentReasons = new HashSet<ReportReason>
    {
        ReportReason.Scam, ReportReason.Danger, ReportReason.Harassment, ReportReason.Offensive,
    };

    public static UserReport Create(Guid id, ReportCase reportCase, Guid reporterId, ReportReason reason, string? details, Guid? sourceReportId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reportCase);
        if (reporterId == Guid.Empty || reporterId == reportCase.ReportedUserId)
        {
            throw new AdminDomainException("report.own_content", "You cannot report your own ad or yourself.");
        }

        var allowed = reportCase.SubjectKind == ReportSubjectKind.Conversation ? ConversationReasons : ContentReasons;
        if (!allowed.Contains(reason))
        {
            throw new AdminDomainException("report.reason_invalid", "Choose one of the listed reasons.");
        }

        if ((reportCase.SubjectKind == ReportSubjectKind.Conversation) != (sourceReportId is not null))
        {
            throw new AdminDomainException("report.source_invalid", "Conversation reports come from Messaging only.");
        }

        return new UserReport
        {
            Id = id,
            CaseId = reportCase.Id,
            SubjectKind = reportCase.SubjectKind,
            SubjectId = reportCase.SubjectId,
            ReporterId = reporterId,
            ReportedUserId = reportCase.ReportedUserId,
            Reason = reason,
            Details = FreeText.Clean(details, MaxDetailsLength, "report.details"),
            SourceReportId = sourceReportId,
            CreatedAt = now,
        };
    }

    /// <summary>The reporter deleted their account (PDPA): the report stays, without who made it.</summary>
    public void ForgetReporter() => ReporterId = null;
}

/// <summary>
/// The moderators' unit of work: every open report about one subject and one reported person. An urgent reason
/// (<see cref="UserReport.UrgentReasons"/>) makes the case urgent and brings its due time forward (D-15: 24 hours). Closed cases stay as the record; a new report then
/// opens a new case.
/// </summary>
public sealed class ReportCase
{
    public const int MaxNoteLength = 1000;

    private ReportCase()
    {
    }

    public Guid Id { get; private set; }

    public ReportSubjectKind SubjectKind { get; private set; }

    public Guid SubjectId { get; private set; }

    public Guid ReportedUserId { get; private set; }

    /// <summary>For a conversation: the ad it was about, which is kept while this case exists (ADR-0019).</summary>
    public ReportSubjectKind? AboutKind { get; private set; }

    public Guid? AboutId { get; private set; }

    public CaseStatus Status { get; private set; }

    /// <summary>0 = urgent (<see cref="UserReport.UrgentReasons"/>), 1 = normal. Ascending order puts urgent cases first.</summary>
    public int Priority { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public DateTimeOffset LastReportAt { get; private set; }

    public int ReportCount { get; private set; }

    /// <summary>When moderators should have acted (the response time of its most urgent report).</summary>
    public DateTimeOffset DueAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public Guid? ClosedBy { get; private set; }

    public CaseOutcome? Outcome { get; private set; }

    public string? Note { get; private set; }

    public bool IsUrgent => Priority == 0;

    /// <summary>Records the ad a reported conversation was about; the first one known stays.</summary>
    public void SetAbout(ReportSubjectKind kind, Guid id)
    {
        if (SubjectKind == ReportSubjectKind.Conversation && kind != ReportSubjectKind.Conversation && id != Guid.Empty)
        {
            AboutId ??= id;
            AboutKind ??= kind;
        }
    }

    /// <summary>Opens a case for its first report (counted by <see cref="Add"/>, which the caller calls next).</summary>
    public static ReportCase Open(Guid id, ReportSubjectKind kind, Guid subjectId, Guid reportedUserId, DateTimeOffset now, TimeSpan normalResponse)
    {
        if (subjectId == Guid.Empty || reportedUserId == Guid.Empty)
        {
            throw new AdminDomainException("report.subject_required", "A subject and the reported person are required.");
        }

        return new ReportCase
        {
            Id = id,
            SubjectKind = kind,
            SubjectId = subjectId,
            ReportedUserId = reportedUserId,
            Status = CaseStatus.Open,
            Priority = 1,
            OpenedAt = now,
            LastReportAt = now,
            DueAt = now + normalResponse,
        };
    }

    /// <summary>Counts a new report and moves the due time forward if its response time is shorter.</summary>
    public void Add(ReportReason reason, DateTimeOffset reportedAt, TimeSpan urgentResponse, TimeSpan normalResponse)
    {
        RequireOpen();
        ReportCount++;
        if (reportedAt > LastReportAt)
        {
            LastReportAt = reportedAt;
        }

        var urgent = UserReport.UrgentReasons.Contains(reason);
        if (urgent)
        {
            Priority = 0;
        }

        var due = reportedAt + (urgent ? urgentResponse : normalResponse);
        if (due < DueAt)
        {
            DueAt = due;
        }
    }

    public void Resolve(Guid moderatorId, CaseOutcome outcome, string? note, DateTimeOffset now)
    {
        RequireOpen();
        Close(CaseStatus.Resolved, moderatorId, note, now);
        Outcome = outcome;
    }

    public void Dismiss(Guid moderatorId, string? note, DateTimeOffset now)
    {
        RequireOpen();
        Close(CaseStatus.Dismissed, moderatorId, note, now);
    }

    public bool IsOverdue(DateTimeOffset now) => Status == CaseStatus.Open && DueAt <= now;

    private void Close(CaseStatus status, Guid moderatorId, string? note, DateTimeOffset now)
    {
        if (moderatorId == ReportedUserId)
        {
            throw new AdminDomainException("admin.own_case", "You cannot decide a case about yourself.");
        }

        Note = FreeText.Clean(note, MaxNoteLength, "admin.note");
        Status = status;
        ClosedAt = now;
        ClosedBy = moderatorId;
    }

    private void RequireOpen()
    {
        if (Status != CaseStatus.Open)
        {
            throw new AdminDomainException("admin.case_closed", "This case is already closed.");
        }
    }
}

/// <summary>
/// An account suspension (FR-ADM-01, ADR-0018). At most one is active per account. Lifting keeps the record. The effect
/// (profile flag, hidden content, sign-in disabled) is applied through a port; this is the decision and its history.
/// </summary>
public sealed class Suspension
{
    public const int MaxNoteLength = 1000;

    private Suspension()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public SuspensionReason Reason { get; private set; }

    public string? Note { get; private set; }

    public Guid SuspendedBy { get; private set; }

    public DateTimeOffset SuspendedAt { get; private set; }

    public Guid? LiftedBy { get; private set; }

    public DateTimeOffset? LiftedAt { get; private set; }

    public string? LiftNote { get; private set; }

    /// <summary>When the account was deleted while suspended; the record is then erased after its retention period.</summary>
    public DateTimeOffset? AccountDeletedAt { get; private set; }

    public bool IsActive => LiftedAt is null;

    public static Suspension Create(Guid id, Guid userId, SuspensionReason reason, string? note, Guid adminId, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new AdminDomainException("admin.user_required", "An account is required.");
        }

        if (userId == adminId)
        {
            throw new AdminDomainException("admin.self", "You cannot suspend your own account.");
        }

        return new Suspension
        {
            Id = id,
            UserId = userId,
            Reason = reason,
            Note = FreeText.Clean(note, MaxNoteLength, "admin.note"),
            SuspendedBy = adminId,
            SuspendedAt = now,
        };
    }

    public void Lift(Guid adminId, string? note, DateTimeOffset now)
    {
        if (!IsActive)
        {
            throw new AdminDomainException("admin.not_suspended", "The account is not suspended.");
        }

        if (adminId == UserId)
        {
            throw new AdminDomainException("admin.self", "You cannot lift your own suspension.");
        }

        LiftNote = FreeText.Clean(note, MaxNoteLength, "admin.note");
        LiftedBy = adminId;
        LiftedAt = now;
    }
}

/// <summary>The actor of decisions the platform takes itself (retention, returning suspended people).</summary>
public static class SystemActor
{
    public const string Role = "system";

    public static readonly Guid Id = new("00000000-0000-0000-0000-000000000001");
}

/// <summary>
/// The keyed one-way code of the e-mail address of an account that was deleted while suspended (K-142). It is all that is
/// kept of the address: without the key (never in the database) it cannot be tested against known addresses.
/// </summary>
public sealed record BlockedIdentity(string EmailHash, SuspensionReason Reason, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

/// <summary>An account already compared with the blocked identities.</summary>
public sealed record ScreenedAccount(Guid UserId, DateTimeOffset ScreenedAt);

/// <summary>What happened, by whom, to what: the input of one audit entry.</summary>
public sealed record AuditRecord(
    Guid ActorId,
    IReadOnlyList<string> ActorRoles,
    string Action,
    string TargetKind,
    string TargetId,
    string? Reason = null,
    string? Details = null,
    string? CorrelationId = null);

/// <summary>
/// One entry of the append-only audit log (SECURITY_ARCHITECTURE.md §6, FR-ADM-04). Entries are numbered without gaps
/// and each carries the SHA-256 of the previous entry's hash and its own canonical content, so changing, removing or
/// reordering any entry breaks every later hash. The database refuses updates and deletes; the chain makes a change
/// made around that detectable. Times are kept to the microsecond, as PostgreSQL stores them.
/// </summary>
public sealed partial class AuditEntry
{
    public const string GenesisHash = "0000000000000000000000000000000000000000000000000000000000000000";
    public const int MaxDetailsLength = 2000;

    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private AuditEntry()
    {
    }

    public long Sequence { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public Guid ActorId { get; private set; }

    /// <summary>The actor's roles at the time, comma-separated and sorted.</summary>
    public string ActorRoles { get; private set; } = string.Empty;

    public string Action { get; private set; } = string.Empty;

    public string TargetKind { get; private set; } = string.Empty;

    public string TargetId { get; private set; } = string.Empty;

    public string? Reason { get; private set; }

    public string? Details { get; private set; }

    public string? CorrelationId { get; private set; }

    public string PreviousHash { get; private set; } = GenesisHash;

    public string Hash { get; private set; } = string.Empty;

    /// <summary>The entry after <paramref name="previous"/> (null for the first entry of the log).</summary>
    public static AuditEntry Append(AuditEntry? previous, AuditRecord record, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.ActorId == Guid.Empty)
        {
            throw new AdminDomainException("audit.actor_required", "An audit entry needs an actor.");
        }

        Require(CodePattern(), record.Action, "audit.action_invalid");
        Require(KindPattern(), record.TargetKind, "audit.target_invalid");
        Require(TargetPattern(), record.TargetId, "audit.target_invalid");
        if (record.Reason is not null)
        {
            Require(CodePattern(), record.Reason, "audit.reason_invalid");
        }

        if (record.CorrelationId is not null)
        {
            Require(CorrelationPattern(), record.CorrelationId, "audit.correlation_invalid");
        }

        var roles = record.ActorRoles.Where(r => RolePattern().IsMatch(r)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        var entry = new AuditEntry
        {
            Sequence = (previous?.Sequence ?? 0) + 1,
            OccurredAt = Truncate(now),
            ActorId = record.ActorId,
            ActorRoles = string.Join(',', roles),
            Action = record.Action,
            TargetKind = record.TargetKind,
            TargetId = record.TargetId,
            Reason = record.Reason,
            Details = FreeText.Clean(record.Details, MaxDetailsLength, "audit.details"),
            CorrelationId = record.CorrelationId,
            PreviousHash = previous?.Hash ?? GenesisHash,
        };
        entry.Hash = entry.ComputeHash();
        return entry;
    }

    /// <summary>The hash this entry should have, from its content and <see cref="PreviousHash"/>.</summary>
    public string ComputeHash()
    {
        var canonical = JsonSerializer.Serialize(
            new object?[]
            {
                Sequence, OccurredAt.UtcTicks / 10, ActorId.ToString("D"), ActorRoles, Action, TargetKind, TargetId, Reason, Details, CorrelationId,
            },
            Json);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(PreviousHash + "\n" + canonical)));
    }

    /// <summary>Whether this entry follows <paramref name="previous"/> (null: it is the first) and its hash matches its content.</summary>
    public bool Follows(AuditEntry? previous) =>
        Sequence == (previous?.Sequence ?? 0) + 1
        && string.Equals(PreviousHash, previous?.Hash ?? GenesisHash, StringComparison.Ordinal)
        && string.Equals(Hash, ComputeHash(), StringComparison.Ordinal);

    private static DateTimeOffset Truncate(DateTimeOffset value) => new(value.UtcTicks - (value.UtcTicks % 10), TimeSpan.Zero);

    private static void Require(Regex pattern, string value, string code)
    {
        if (value is null || !pattern.IsMatch(value))
        {
            throw new AdminDomainException(code, "The audit entry is malformed.");
        }
    }

    [GeneratedRegex("^[a-z][a-z0-9_.]{1,79}$")]
    private static partial Regex CodePattern();

    [GeneratedRegex("^[a-z][a-z_]{1,39}$")]
    private static partial Regex KindPattern();

    [GeneratedRegex("^[A-Za-z0-9_.:-]{1,80}$")]
    private static partial Regex TargetPattern();

    [GeneratedRegex("^[\\x21-\\x7E]{1,100}$")]
    private static partial Regex CorrelationPattern();

    [GeneratedRegex("^[a-z][a-z_]{1,39}$")]
    private static partial Regex RolePattern();
}
