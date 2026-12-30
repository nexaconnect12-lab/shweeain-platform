using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using ShweEain.Profile.Domain;

namespace ShweEain.Profile.Application;

/// <summary>
/// TohEain's own WhatsApp number (configuration section <c>WhatsApp</c>, ADR-0033): advertisers confirm a WhatsApp number
/// by sending us a message from it. Off until the owner has the number and the Meta account.
/// </summary>
public sealed class WhatsAppOptions : IValidatableObject
{
    public const string SectionName = "WhatsApp";

    public bool Enabled { get; set; }

    /// <summary>The number people write to: digits with the country code, as in a <c>wa.me</c> link.</summary>
    public string Number { get; set; } = string.Empty;

    /// <summary>Meta's ID of that number; messages to other numbers of the account are ignored.</summary>
    public string PhoneNumberId { get; set; } = string.Empty;

    /// <summary>Secret: signs what Meta sends us.</summary>
    public string AppSecret { get; set; } = string.Empty;

    /// <summary>Secret: our own word that Meta repeats when the address is set up.</summary>
    public string VerifyToken { get; set; } = string.Empty;

    /// <summary>Secret, optional: lets us answer. Without it numbers are still confirmed, only silently.</summary>
    public string AccessToken { get; set; } = string.Empty;

    [Required, Url] public string GraphUrl { get; set; } = "https://graph.facebook.com/v27.0/";

    [Range(1, 60)] public int TimeoutSeconds { get; set; } = 5;

    /// <summary>Codes per contact per day. They cost nothing, so there is no waiting time between them.</summary>
    [Range(1, 200)] public int MaxCodesPerDay { get; set; } = 20;

    /// <summary>Answers per day over all people: Meta gives 1,000 free ones a month.</summary>
    [Range(0, 100_000)] public int RepliesPerDay { get; set; } = 100;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Enabled)
        {
            yield break;
        }

        if (Number.Length is < 8 or > 15 || !Number.All(char.IsAsciiDigit) || Number[0] == '0')
        {
            yield return new ValidationResult("WhatsApp:Number must be 8 to 15 digits with the country code, without +.", [nameof(Number)]);
        }

        if (PhoneNumberId.Length == 0 || AppSecret.Length < 16 || VerifyToken.Length < 16)
        {
            yield return new ValidationResult("WhatsApp:PhoneNumberId, AppSecret and VerifyToken (at least 16 characters) are required.", [nameof(PhoneNumberId)]);
        }

        if (!GraphUrl.StartsWith("https://", StringComparison.Ordinal) || !GraphUrl.EndsWith('/'))
        {
            yield return new ValidationResult("WhatsApp:GraphUrl must be an https address that ends with /.", [nameof(GraphUrl)]);
        }
    }
}

/// <summary>What the app puts into the WhatsApp message: our number and the code the message must contain.</summary>
public sealed record WhatsAppCheckStarted(string Number, string Code, DateTimeOffset ExpiresAt);

public enum MessageCheck
{
    /// <summary>No contact with this number waits for this code.</summary>
    NoMatch,
    Confirmed,

    /// <summary>Confirmed a moment ago: Meta delivered the message again.</summary>
    AlreadyConfirmed,
}

public sealed record MessageCheckResult(MessageCheck Check, Language? Language = null);

/// <summary>
/// One message to our number. <paramref name="Number"/> (digits) is missing when the sender has a WhatsApp user name and
/// hides the number; <paramref name="UserId"/> is then Meta's ID of the sender. <paramref name="SharedNumber"/> is the
/// sender's own number, given with the button we ask for it with.
/// </summary>
public sealed record WhatsAppMessage(string? Number, string? UserId, string? Text, string? SharedNumber);

/// <summary>Answers in the WhatsApp chat. Failures are logged, never thrown: the number is confirmed either way.</summary>
public interface IWhatsAppReplies
{
    bool IsAvailable { get; }

    Task SendAsync(WhatsAppMessage answered, string text, CancellationToken cancellationToken);

    /// <summary>Shows WhatsApp's own button "share my number".</summary>
    Task AskForNumberAsync(string userId, string text, CancellationToken cancellationToken);
}

/// <summary>
/// What is remembered between two messages, in memory only: the code of a sender whose number WhatsApp hides (until they
/// share it), and how many answers were sent today. After a restart the person taps the button in the app again.
/// </summary>
public sealed class WhatsAppMemory
{
    private const int MaxWaiting = 1000;
    private readonly ConcurrentDictionary<string, (string Code, DateTimeOffset Until)> _waiting = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();
    private DateOnly _day;
    private int _replies;

    public void Remember(string userId, string code, DateTimeOffset now, TimeSpan lifetime)
    {
        foreach (var (key, value) in _waiting)
        {
            if (value.Until <= now)
            {
                _waiting.TryRemove(key, out _);
            }
        }

        if (_waiting.Count < MaxWaiting)
        {
            _waiting[userId] = (code, now + lifetime);
        }
    }

    public string? Take(string userId, DateTimeOffset now) =>
        _waiting.TryRemove(userId, out var found) && found.Until > now ? found.Code : null;

    public bool MayReply(DateTimeOffset now, int perDay)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        lock (_lock)
        {
            if (_day != today)
            {
                _day = today;
                _replies = 0;
            }

            return _replies < perDay && ++_replies > 0;
        }
    }
}

/// <summary>
/// Handles messages to our number: one that contains a code confirms the contact it was sent from. Nothing of a message
/// is stored or logged, and messages without a code are ignored (nobody reads this number).
/// </summary>
public sealed partial class WhatsAppCheckService(
    AdvertiserService advertisers, IWhatsAppReplies replies, WhatsAppMemory memory, WhatsAppOptions options, AdvertiserOptions advertiserOptions, TimeProvider clock)
{
    private const string FailedEn = "We could not confirm this number. Check that it is the same number as in TohEain, then tap \"Confirm on WhatsApp\" there again.";
    private const string FailedMy = "ဤနံပါတ်ကို အတည်မပြုနိုင်ပါ။ တို့အိမ်တွင် ထည့်ထားသော နံပါတ်နှင့် တူမတူ စစ်ပြီး ထိုနေရာတွင် \"WhatsApp ဖြင့် အတည်ပြုရန်\" ကို ထပ်နှိပ်ပါ။";
    private const string DoneEn = "Thank you, your number is confirmed. You can go back to TohEain.";
    private const string DoneMy = "ကျေးဇူးတင်ပါသည်။ သင့်နံပါတ်ကို အတည်ပြုပြီးပါပြီ။ တို့အိမ် အက်ပ်သို့ ပြန်သွားနိုင်ပါပြီ။";
    private const string AskEn = "WhatsApp does not show us your number. Tap the button to share it, so that we can confirm it.";
    private const string AskMy = "WhatsApp က သင့်နံပါတ်ကို ကျွန်ုပ်တို့အား မပြပါ။ အတည်ပြုနိုင်ရန် ခလုတ်ကို နှိပ်၍ သင့်နံပါတ်ကို မျှဝေပါ။";

    public async Task HandleAsync(WhatsAppMessage message, string? correlationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var now = clock.GetUtcNow();
        var number = message.Number;
        var code = message.Text is { } text && CodePattern().Match(text) is { Success: true } match ? match.Value : null;
        if (message is { SharedNumber: { } shared, UserId: { } sharer })
        {
            code = memory.Take(sharer, now);
            number = shared;
        }

        if (code is null)
        {
            return;
        }

        if (number is null)
        {
            if (message.UserId is { } hidden && replies.IsAvailable && memory.MayReply(now, options.RepliesPerDay))
            {
                memory.Remember(hidden, code, now, TimeSpan.FromMinutes(advertiserOptions.CodeLifetimeMinutes));
                await replies.AskForNumberAsync(hidden, $"{AskMy}\n\n{AskEn}", cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        var result = await advertisers.ConfirmByMessageAsync("+" + number, code, correlationId, cancellationToken).ConfigureAwait(false);
        if (result.Check == MessageCheck.AlreadyConfirmed || !replies.IsAvailable || !memory.MayReply(now, options.RepliesPerDay))
        {
            return;
        }

        var answer = result.Check == MessageCheck.NoMatch ? $"{FailedMy}\n\n{FailedEn}" : result.Language == Language.En ? DoneEn : DoneMy;
        await replies.SendAsync(message, answer, cancellationToken).ConfigureAwait(false);
    }

    [GeneratedRegex("(?<![0-9])[0-9]{6}(?![0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
