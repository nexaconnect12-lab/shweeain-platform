using System.Text.RegularExpressions;

namespace ShweEain.Admin.Domain;

public enum FeedbackTopic
{
    Problem,
    Idea,
    Other,
}

public enum FeedbackStatus
{
    New,
    Done,
}

/// <summary>
/// What a visitor of the website wrote to us, without an account (K-215). Only staff read it; everything, with the
/// screenshot, is erased after <c>Retention:FeedbackDays</c>.
/// </summary>
public sealed partial class Feedback
{
    public const int MaxTextLength = 2000;
    public const int MaxEmailLength = 254;

    private Feedback()
    {
    }

    public Guid Id { get; private set; }

    public FeedbackTopic Topic { get; private set; }

    public string Text { get; private set; } = string.Empty;

    /// <summary>Only when the person wants an answer. Not checked: anybody can type any address.</summary>
    public string? Email { get; private set; }

    /// <summary>The language of the page (<c>my</c> or <c>en</c>), for the answer.</summary>
    public string Language { get; private set; } = string.Empty;

    public bool HasScreenshot { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public FeedbackStatus Status { get; private set; }

    public Guid? DoneBy { get; private set; }

    public DateTimeOffset? DoneAt { get; private set; }

    public static Feedback Write(Guid id, FeedbackTopic topic, string? text, string? email, string? language, bool hasScreenshot, DateTimeOffset now)
    {
        var address = FreeText.Clean(email, MaxEmailLength, "feedback.email");
        if (address is not null && !EmailPattern().IsMatch(address))
        {
            throw new AdminDomainException("feedback.email_invalid", "This is not an e-mail address.");
        }

        return new Feedback
        {
            Id = id,
            Topic = topic,
            // Browsers send line breaks of a text box as CR LF; Myanmar text from the web is full of zero-width spaces.
            Text = FreeText.Clean(text?.ReplaceLineEndings("\n").Replace("\u200B", string.Empty, StringComparison.Ordinal), MaxTextLength, "feedback.text") ?? throw new AdminDomainException("feedback.text_required", "Write what it is about."),
            Email = address,
            Language = language == "en" ? "en" : "my",
            HasScreenshot = hasScreenshot,
            CreatedAt = now,
        };
    }

    /// <summary>False when somebody was faster.</summary>
    public bool MarkDone(Guid staffId, DateTimeOffset now)
    {
        if (Status == FeedbackStatus.Done)
        {
            return false;
        }

        (Status, DoneBy, DoneAt) = (FeedbackStatus.Done, staffId, now);
        return true;
    }

    [GeneratedRegex(@"^[^@\s<>,;]+@[^@\s<>,;]+\.[^@\s<>,;]+$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();
}

/// <summary>The picture sent with it, drawn anew by us (no metadata). In its own table, so that lists never read it.</summary>
public sealed class FeedbackScreenshot
{
    private FeedbackScreenshot()
    {
    }

    public FeedbackScreenshot(Guid feedbackId, byte[] jpeg) => (FeedbackId, Jpeg) = (feedbackId, jpeg);

    public Guid FeedbackId { get; private set; }

#pragma warning disable CA1819 // A database column.
    public byte[] Jpeg { get; private set; } = [];
#pragma warning restore CA1819
}
