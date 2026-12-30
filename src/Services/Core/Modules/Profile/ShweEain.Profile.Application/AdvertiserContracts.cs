using System.ComponentModel.DataAnnotations;
using ShweEain.Profile.Domain;

namespace ShweEain.Profile.Application;

/// <summary>Advertiser onboarding settings (configuration section <c>Advertiser</c>, Phase 12).</summary>
public sealed class AdvertiserOptions
{
    public const string SectionName = "Advertiser";

    /// <summary>Calling code added to 8-digit local numbers entered without <c>+</c> (Singapore).</summary>
    [Required, RegularExpression("^[1-9][0-9]{0,2}$")] public string DefaultCallingCode { get; set; } = "65";

    [Range(1, 20)] public int MaxContacts { get; set; } = 5;

    [Range(1, 60)] public int CodeLifetimeMinutes { get; set; } = 10;

    [Range(10, 3600)] public int ResendCooldownSeconds { get; set; } = 60;

    [Range(1, 50)] public int MaxSendsPerDay { get; set; } = 5;

    [Range(1, 20)] public int MaxCodeAttempts { get; set; } = 5;

    /// <summary>Codes per advertiser per day across all contacts; survives removing a contact.</summary>
    [Range(1, 100)] public int MaxSendsPerUserPerDay { get; set; } = 10;

    /// <summary>
    /// Calling codes that codes may be sent to (Singapore and Myanmar by default): limits SMS cost abuse to premium or
    /// far-away numbers. Contacts with other codes can still be added and shown, only not verified.
    /// </summary>
    [Required, MinLength(1)] public string[] VerifiableCallingCodes { get; set; } = ["65", "95"];

    /// <summary>True when codes may be sent to <paramref name="value"/> (a normalised <c>+</c> number).</summary>
    public bool CanSendTo(string value) =>
        value.StartsWith('+') && VerifiableCallingCodes.Any(code => value.AsSpan(1).StartsWith(code, StringComparison.Ordinal));

    public VerificationRules Rules => new(
        TimeSpan.FromMinutes(CodeLifetimeMinutes), TimeSpan.FromSeconds(ResendCooldownSeconds), MaxSendsPerDay, MaxCodeAttempts);
}

/// <summary>Advertiser data in the Profile schema (same database and transaction as <see cref="IProfileRepository"/>).</summary>
public interface IAdvertiserRepository
{
    Task<AdvertiserProfile?> FindAdvertiserAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ContactMethod>> ListContactsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Who has this WhatsApp number (<c>+</c> and digits) with a code that still runs or a confirmation after
    /// <paramref name="confirmedAfter"/>; the newest codes first, only a few.
    /// </summary>
    Task<IReadOnlyList<Guid>> FindMessageCheckUsersAsync(string number, DateTimeOffset now, DateTimeOffset confirmedAfter, CancellationToken cancellationToken);

    void AddAdvertiser(AdvertiserProfile advertiser);

    void AddContact(ContactMethod contact);

    void RemoveContact(ContactMethod contact);

    void AddAcceptance(DeclarationAcceptance acceptance);

    /// <summary>Removes everything advertiser-related of a deleted account.</summary>
    Task RemoveAdvertiserDataAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>What a one-time code is sent to.</summary>
public sealed record VerificationMessage(ContactKind Kind, string Value, string Code, Language Language);

/// <summary>
/// Delivers verification codes (SMS or the messaging app). No provider is chosen yet (D-09): Development logs the
/// code, other environments refuse with <see cref="VerificationUnavailableException"/> until a provider is added.
/// </summary>
public interface IVerificationCodeSender
{
    /// <summary>False when no code can be sent at all: the request is refused before anything is recorded.</summary>
    bool IsAvailable { get; }

    Task SendAsync(VerificationMessage message, CancellationToken cancellationToken);
}

/// <summary>No code can be sent in this environment (no provider configured, or the provider failed).</summary>
public sealed class VerificationUnavailableException : Exception
{
    public VerificationUnavailableException()
    {
    }

    public VerificationUnavailableException(string message)
        : base(message)
    {
    }

    public VerificationUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed record DeclarationItem(string Id, string TextMy, string TextEn);

/// <summary>One version of the advertiser declarations (draft wording pending legal review, D-19, K-77).</summary>
public sealed record DeclarationSet(int Version, DateOnly EffectiveFrom, IReadOnlyList<DeclarationItem> Items);

/// <summary>The versioned declaration texts.</summary>
public interface IDeclarationCatalog
{
    /// <summary>The newest version whose effective date has come.</summary>
    DeclarationSet Current(DateTimeOffset now);
}

public sealed record ContactView(
    Guid Id,
    ContactKind Kind,
    string Value,
    bool ShowOnListings,
    DateTimeOffset? VerifiedAt,
    bool CanVerify,
    DateTimeOffset? CodeExpiresAt,
    bool CanVerifyByWhatsApp)
{
    /// <summary><see cref="CanVerify"/> is also false while no code can be sent (D-09), so the app offers no check that must fail. <see cref="CanVerifyByWhatsApp"/>: by sending us a message (ADR-0033).</summary>
    public static ContactView From(ContactMethod contact, DateTimeOffset now, bool codesAvailable, bool whatsApp)
    {
        ArgumentNullException.ThrowIfNull(contact);
        return new ContactView(
            contact.Id,
            contact.Kind,
            contact.Value,
            contact.ShowOnListings,
            contact.VerifiedAt,
            contact.CanVerify && codesAvailable,
            contact.CodeExpiresAt is { } expires && expires > now ? expires : null,
            whatsApp && contact is { Kind: ContactKind.Whatsapp, IsVerified: false });
    }
}

public sealed record DeclarationStatus(int CurrentVersion, int? AcceptedVersion, DateTimeOffset? AcceptedAt)
{
    public bool UpToDate => AcceptedVersion == CurrentVersion;
}

/// <summary>
/// The caller's advertiser profile. <see cref="ContactVerified"/>: at least one contact is confirmed and shown, so ads that
/// offer it carry the badge (K-79). <see cref="ContactChecksAvailable"/> is false while no code can be sent (D-09): then
/// tenants see none of the unconfirmed contacts, only in-app chat. <see cref="ReadyToPublish"/> covers what the
/// profile contributes to INV-01 and INV-09 (current declarations accepted; agents have a CEA number).
/// </summary>
public sealed record AdvertiserView(
    AdvertiserKind Kind,
    string? CeaNumber,
    DeclarationStatus Declarations,
    bool EmailVerified,
    bool ContactVerified,
    IReadOnlyList<ContactView> Contacts,
    bool ReadyToPublish,
    bool ContactChecksAvailable,
    bool WhatsAppChecksAvailable);

public sealed record VerificationStarted(DateTimeOffset ExpiresAt, DateTimeOffset ResendAfter);

/// <summary>What the Listing module needs at publish time (INV-01 declarations, INV-09 CEA number), through Core.Api (ADR-0011).</summary>
public sealed record AdvertiserStandingView(AdvertiserKind Kind, bool HasCeaNumber, bool DeclarationsAccepted, bool ContactVerified, bool AccountClosing);

/// <summary>What tenants may see about an advertiser on a listing: the type, an agent's declared CEA number and the kinds of contact tenants can see.</summary>
public sealed record PublicAdvertiserView(AdvertiserKind Kind, string? CeaNumber, IReadOnlyList<ContactKind> VisibleContacts);
