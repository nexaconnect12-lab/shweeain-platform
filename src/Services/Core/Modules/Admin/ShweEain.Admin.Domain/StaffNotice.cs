namespace ShweEain.Admin.Domain;

/// <summary>What can wait for staff in the portal.</summary>
public enum WaitingKind
{
    Listing,
    WantedRequest,
    Report,
    Appeal,
    Feedback,
}

/// <summary>
/// Staff were told by e-mail that this item waits, so that they are told once, and reminded once (K-219). Only the kind and
/// the ID; the row goes a day after the item stopped waiting.
/// </summary>
public sealed class StaffNotice
{
    private StaffNotice()
    {
    }

    public StaffNotice(WaitingKind kind, Guid itemId, DateTimeOffset now) => (Kind, ItemId, NotifiedAt) = (kind, itemId, now);

    public WaitingKind Kind { get; private set; }

    public Guid ItemId { get; private set; }

    public DateTimeOffset NotifiedAt { get; private set; }

    public DateTimeOffset? RemindedAt { get; private set; }

    /// <summary>When it was first seen no longer waiting. The row stays a while, because it also says when the last e-mail went out.</summary>
    public DateTimeOffset? GoneAt { get; private set; }

    public DateTimeOffset LastNoticeAt => RemindedAt ?? NotifiedAt;

    /// <summary>It waits again, for example an ad that was changed after the approval.</summary>
    public void NotifyAgain(DateTimeOffset now) => (NotifiedAt, RemindedAt, GoneAt) = (now, null, null);

    public void Remind(DateTimeOffset now) => RemindedAt = now;

    public void MarkGone(DateTimeOffset now) => GoneAt ??= now;
}
