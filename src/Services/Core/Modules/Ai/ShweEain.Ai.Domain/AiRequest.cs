namespace ShweEain.Ai.Domain;

public sealed class AiDomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public enum AiTask
{
    /// <summary>Title and description in both languages from the answers.</summary>
    Write,

    /// <summary>The advertiser's text into the other language.</summary>
    Translate,

    /// <summary>The advertiser's text made easier to read, in the same language.</summary>
    Improve,
}

public enum AiRequestStatus
{
    /// <summary>Sent, or about to be; the highest possible cost is reserved.</summary>
    Started,

    Completed,

    /// <summary>Paid for, but the answer did not pass the checks.</summary>
    Rejected,

    /// <summary>No answer came, and the provider may have charged for it: the reservation stays.</summary>
    Unanswered,

    /// <summary>The provider refused the call without charging; it counts for nothing.</summary>
    Failed,
}

/// <summary>US dollars per million tokens, so a token costs that many millionths of a dollar.</summary>
public readonly record struct AiPrice(decimal InputUsdPerMillion, decimal OutputUsdPerMillion)
{
    /// <summary>Millionths of a US dollar, rounded up.</summary>
    public long CostMicros(long inputTokens, long outputTokens) =>
        (long)Math.Ceiling((inputTokens * InputUsdPerMillion) + (outputTokens * OutputUsdPerMillion));
}

/// <summary>One request to the AI provider: who, what for and what it cost. Never the text sent or received (ADR-0027).</summary>
public sealed class AiRequest
{
    public const int MaxModelLength = 100;

    private AiRequest()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Null after the account was deleted; the cost still counts for the month.</summary>
    public Guid? UserId { get; private set; }

    public AiTask Task { get; private set; }

    public string Model { get; private set; } = string.Empty;

    public AiRequestStatus Status { get; private set; }

    /// <summary>The reserved cost until the real one is known, in millionths of a US dollar.</summary>
    public long CostMicros { get; private set; }

    public int? InputTokens { get; private set; }

    public int? OutputTokens { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public static AiRequest Start(Guid userId, AiTask task, string model, long reservedMicros, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentOutOfRangeException.ThrowIfNegative(reservedMicros);
        return new AiRequest { Id = Guid.CreateVersion7(now), UserId = userId, Task = task, Model = model, Status = AiRequestStatus.Started, CostMicros = reservedMicros, StartedAt = now };
    }

    /// <summary>An answer came and was paid for.</summary>
    public void Answered(bool usable, int inputTokens, int outputTokens, long costMicros, DateTimeOffset now)
    {
        Finish(usable ? AiRequestStatus.Completed : AiRequestStatus.Rejected, now);
        (InputTokens, OutputTokens, CostMicros) = (inputTokens, outputTokens, costMicros);
    }

    public void NotAnswered(bool mayBeCharged, DateTimeOffset now)
    {
        Finish(mayBeCharged ? AiRequestStatus.Unanswered : AiRequestStatus.Failed, now);
        if (!mayBeCharged)
        {
            CostMicros = 0;
        }
    }

    private void Finish(AiRequestStatus status, DateTimeOffset now)
    {
        if (Status != AiRequestStatus.Started)
        {
            throw new InvalidOperationException("The request is finished already.");
        }

        (Status, FinishedAt) = (status, now);
    }
}
