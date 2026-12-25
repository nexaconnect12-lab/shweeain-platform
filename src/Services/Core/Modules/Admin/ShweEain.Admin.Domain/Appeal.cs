namespace ShweEain.Admin.Domain;

/// <summary>What an appeal is about: an ad a moderator removed, or a suspended account.</summary>
public enum AppealSubjectKind
{
    Listing,
    WantedRequest,
    Suspension,
}

/// <summary><see cref="Closed"/>: nothing is left to decide (the ad was deleted, or the suspension lifted meanwhile).</summary>
public enum AppealStatus
{
    Open,
    Accepted,
    Declined,
    Closed,
}

/// <summary>How it reached us: from the app, or by e-mail and recorded by staff (a suspended person cannot sign in).</summary>
public enum AppealChannel
{
    App,
    Email,
}

/// <summary>The decision an appeal is against: whose content or account, who decided, when and why.</summary>
public sealed record AppealedDecision(AppealSubjectKind Kind, Guid SubjectId, Guid UserId, Guid DecidedBy, DateTimeOffset DecidedAt, string? Reason);

/// <summary>
/// A person asks for a second look at one decision (ADR-0025). Each decision can be appealed once, and somebody other
/// than the person who made it decides. For a suspension the subject is the suspension, not the account.
/// </summary>
public sealed class Appeal
{
    public const int MaxExplanationLength = 1000;
    public const int MaxNoteLength = 1000;

    private Appeal()
    {
    }

    public Guid Id { get; private set; }

    public AppealSubjectKind SubjectKind { get; private set; }

    public Guid SubjectId { get; private set; }

    /// <summary>The person who appeals: the owner of the ad or the suspended account.</summary>
    public Guid UserId { get; private set; }

    public Guid DecisionBy { get; private set; }

    /// <summary>With the subject, this names the decision: a later removal of the same ad is another decision.</summary>
    public DateTimeOffset DecisionAt { get; private set; }

    public string? DecisionReason { get; private set; }

    public AppealChannel Channel { get; private set; }

    /// <summary>In the person's own words; null once their account is deleted.</summary>
    public string? Explanation { get; private set; }

    /// <summary>The staff member who recorded an appeal that came by e-mail.</summary>
    public Guid? RecordedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset DueAt { get; private set; }

    public AppealStatus Status { get; private set; }

    public Guid? ClosedBy { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Internal note of the decision; never sent to the person.</summary>
    public string? Note { get; private set; }

    public static Appeal File(Guid id, AppealedDecision decision, string? explanation, Guid? recordedBy, DateTimeOffset now, TimeSpan response)
    {
        ArgumentNullException.ThrowIfNull(decision);
        if (recordedBy == decision.UserId)
        {
            throw new AdminDomainException("admin.self", "You cannot record an appeal for your own account.");
        }

        return new Appeal
        {
            Id = id,
            SubjectKind = decision.Kind,
            SubjectId = decision.SubjectId,
            UserId = decision.UserId,
            DecisionBy = decision.DecidedBy,
            DecisionAt = decision.DecidedAt,
            DecisionReason = decision.Reason,
            Channel = recordedBy is null ? AppealChannel.App : AppealChannel.Email,
            Explanation = FreeText.Clean(explanation, MaxExplanationLength, "appeal.explanation")
                ?? throw new AdminDomainException("appeal.explanation_required", "Say why the decision should change."),
            RecordedBy = recordedBy,
            CreatedAt = now,
            DueAt = now + response,
            Status = AppealStatus.Open,
        };
    }

    public bool IsOverdue(DateTimeOffset now) => Status == AppealStatus.Open && DueAt <= now;

    /// <summary>Whether this person may decide: not the one who made the decision, and not the one it is about.</summary>
    public bool MayDecide(Guid staffId) => staffId != DecisionBy && staffId != UserId;

    public void Accept(Guid staffId, string? note, DateTimeOffset now) => Decide(AppealStatus.Accepted, staffId, note, now);

    public void Decline(Guid staffId, string? note, DateTimeOffset now) => Decide(AppealStatus.Declined, staffId, note, now);

    /// <summary>Nothing is left to decide. Anyone's action can cause it, also that of the first decision maker.</summary>
    public void Close(Guid staffId, string? note, DateTimeOffset now) => End(AppealStatus.Closed, staffId, note, now);

    /// <summary>The rules of a decision, checked before anything is changed for it.</summary>
    public void EnsureDecidable(Guid staffId)
    {
        if (Status != AppealStatus.Open)
        {
            throw new AdminDomainException("appeal.closed", "This appeal is already decided.");
        }

        if (staffId == UserId)
        {
            throw new AdminDomainException("admin.own_case", "You cannot decide your own appeal.");
        }

        if (staffId == DecisionBy)
        {
            throw new AdminDomainException("appeal.same_decider", "Somebody other than the person who made the decision decides the appeal.");
        }
    }

    private void Decide(AppealStatus status, Guid staffId, string? note, DateTimeOffset now)
    {
        EnsureDecidable(staffId);
        End(status, staffId, note, now);
    }

    private void End(AppealStatus status, Guid staffId, string? note, DateTimeOffset now)
    {
        if (Status != AppealStatus.Open)
        {
            throw new AdminDomainException("appeal.closed", "This appeal is already decided.");
        }

        Note = FreeText.Clean(note, MaxNoteLength, "admin.note");
        Status = status;
        ClosedBy = staffId;
        ClosedAt = now;
    }
}
