using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ShweEain.Profile.Domain;

/// <summary>Who is advertising (DOMAIN_MODEL.md §4). Stored and sent as <c>owner</c>, <c>authorised_tenant</c>, <c>agent</c>.</summary>
public enum AdvertiserKind
{
    Owner = 0,
    AuthorisedTenant = 1,
    Agent = 2,
}

/// <summary>A way tenants can reach the advertiser outside the app. In-app chat needs no details (Phase 17).</summary>
public enum ContactKind
{
    Phone = 0,
    Whatsapp = 1,
    Telegram = 2,
    Viber = 3,
}

/// <summary>
/// The advertiser capability of an account (FR-ACC-04, FR-TEN-03). A declaration is the advertiser's own statement and
/// never proof of ownership or authorisation (agreement §8); the CEA number of an agent is declared, not checked
/// against the register (C-05, K-76). Verification of contacts lives on <see cref="ContactMethod"/>.
/// </summary>
public sealed class AdvertiserProfile
{
    private AdvertiserProfile()
    {
    }

    public Guid UserId { get; private set; }

    public AdvertiserKind Kind { get; private set; }

    /// <summary>Normalised CEA registration number; only for agents, required for them (INV-09).</summary>
    public string? CeaNumber { get; private set; }

    /// <summary>Version of the declarations last accepted; null = never.</summary>
    public int? DeclarationsVersion { get; private set; }

    public DateTimeOffset? DeclarationsAcceptedAt { get; private set; }

    /// <summary>First time a request carried a token with a verified e-mail address (Keycloak verifies it).</summary>
    public DateTimeOffset? EmailVerifiedAt { get; private set; }

    /// <summary>
    /// Codes sent to any of this advertiser's contacts in the current day window. Kept here, not on the contact, so
    /// removing and adding a contact again does not reset it (Phase 12 security review H1).
    /// </summary>
    public int CodeSendCount { get; private set; }

    public DateTimeOffset? CodeSendWindowStartedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static AdvertiserProfile Create(Guid userId, AdvertiserKind kind, string? ceaNumber, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ProfileDomainException("profile.user_required", "A user ID is required.");
        }

        var profile = new AdvertiserProfile { UserId = userId, CreatedAt = now };
        profile.Change(kind, ceaNumber, now);
        return profile;
    }

    /// <summary>Sets the advertiser type. Agents must give a CEA number; for other types it is cleared.</summary>
    /// <returns>True when the type changed (the search index shows the type).</returns>
    public bool Change(AdvertiserKind kind, string? ceaNumber, DateTimeOffset now)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ProfileDomainException("profile.advertiser_type_invalid", "Unknown advertiser type.");
        }

        string? cea = null;
        if (kind == AdvertiserKind.Agent)
        {
            cea = CeaNumbers.Normalize(ceaNumber)
                ?? throw new ProfileDomainException("profile.cea_number_required", "Property agents must give their CEA registration number.");
        }
        else if (!string.IsNullOrWhiteSpace(ceaNumber))
        {
            // Refused rather than dropped, so a wrong type choice is not silently "saved".
            throw new ProfileDomainException("profile.cea_number_not_applicable", "Only property agents give a CEA registration number.");
        }

        var changed = Kind != kind || CreatedAt == now;
        Kind = kind;
        CeaNumber = cea;
        UpdatedAt = now;
        return changed;
    }

    /// <summary>Records acceptance of <paramref name="version"/>, which must be the version in force.</summary>
    public void AcceptDeclarations(int version, int currentVersion, DateTimeOffset now)
    {
        if (version != currentVersion)
        {
            throw new ProfileDomainException("profile.declarations_outdated", "These declarations are no longer current; read and accept the current ones.");
        }

        DeclarationsVersion = version;
        DeclarationsAcceptedAt = now;
        UpdatedAt = now;
    }

    public bool HasAcceptedDeclarations(int currentVersion) => DeclarationsVersion == currentVersion;

    /// <summary>Counts one code sent to any contact; refused when the day's codes for this advertiser are used up.</summary>
    public void CountCodeSend(DateTimeOffset now, int maxPerDay)
    {
        if (CodeSendWindowStartedAt is not { } window || now >= window + TimeSpan.FromDays(1))
        {
            CodeSendWindowStartedAt = now;
            CodeSendCount = 0;
        }

        if (CodeSendCount >= maxPerDay)
        {
            throw new ProfileDomainException("profile.code_limit", "Too many codes today; try again tomorrow.");
        }

        CodeSendCount++;
        UpdatedAt = now;
    }

    /// <summary>Returns true the first time only.</summary>
    public bool MarkEmailVerified(DateTimeOffset now)
    {
        if (EmailVerifiedAt is not null)
        {
            return false;
        }

        EmailVerifiedAt = now;
        UpdatedAt = now;
        return true;
    }
}

/// <summary>One stored acceptance of a declaration version (kept as a record of what the advertiser agreed to).</summary>
public sealed class DeclarationAcceptance
{
    private DeclarationAcceptance()
    {
    }

    public Guid UserId { get; private set; }

    public int Version { get; private set; }

    public DateTimeOffset AcceptedAt { get; private set; }

    public static DeclarationAcceptance Create(Guid userId, int version, DateTimeOffset now) =>
        new() { UserId = userId, Version = version, AcceptedAt = now };
}

/// <summary>How a code check ended.</summary>
public enum CodeCheck
{
    Verified = 0,
    Wrong = 1,
    Expired = 2,
    NoCode = 3,
    TooManyAttempts = 4,
}

/// <summary>Limits of the one-time-code flow (from configuration, <c>Advertiser</c> section).</summary>
public sealed record VerificationRules(TimeSpan CodeLifetime, TimeSpan ResendCooldown, int MaxSendsPerDay, int MaxAttempts);

/// <summary>
/// A phone number or messaging account the advertiser offers to tenants (table <c>contact_channel</c>). The value
/// cannot change: a new number is a new contact, so a verification always belongs to the value it was made for.
/// Only a hash of the current code is stored.
/// </summary>
public sealed class ContactMethod
{
    private ContactMethod()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public ContactKind Kind { get; private set; }

    /// <summary>E.164 for phone, WhatsApp and Viber (<c>+6591234567</c>); a lower-case user name for Telegram.</summary>
    public string Value { get; private set; } = string.Empty;

    /// <summary>The advertiser's consent to show this contact to tenants (PDPA purpose, C-06).</summary>
    public bool ShowOnListings { get; private set; }

    public DateTimeOffset? VerifiedAt { get; private set; }

    public byte[]? CodeHash { get; private set; }

    public byte[]? CodeSalt { get; private set; }

    public DateTimeOffset? CodeExpiresAt { get; private set; }

    public int CodeAttempts { get; private set; }

    public DateTimeOffset? CodeSentAt { get; private set; }

    /// <summary>Marks the code of a check by message; no code a person can type begins like this.</summary>
    private const string MessagePrefix = "message:";

    /// <summary>Codes sent since <see cref="SendWindowStartedAt"/> (a rolling day).</summary>
    public int SendCount { get; private set; }

    public DateTimeOffset? SendWindowStartedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsVerified => VerifiedAt is not null;

    /// <summary>Telegram has no code channel yet (a bot would be needed), so it stays unverified.</summary>
    public bool CanVerify => Kind != ContactKind.Telegram;

    /// <summary>
    /// Whether tenants may see this contact on an ad that offers its kind: confirmed with a code, and shown with the
    /// advertiser's consent. The one rule for revealing contacts and for the "contact verified" badge (K-79).
    /// </summary>
    public bool VisibleToTenants => ShowOnListings && IsVerified;

    public static ContactMethod Create(Guid id, Guid userId, ContactKind kind, string value, bool showOnListings, string defaultCallingCode, DateTimeOffset now)
    {
        if (id == Guid.Empty || userId == Guid.Empty)
        {
            throw new ProfileDomainException("profile.contact_invalid", "Contact and user IDs are required.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ProfileDomainException("profile.contact_kind_invalid", "Unknown contact type.");
        }

        return new ContactMethod
        {
            Id = id,
            UserId = userId,
            Kind = kind,
            Value = ContactValues.Normalize(kind, value, defaultCallingCode),
            ShowOnListings = showOnListings,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void SetShowOnListings(bool show, DateTimeOffset now)
    {
        ShowOnListings = show;
        UpdatedAt = now;
    }

    /// <summary>
    /// Starts a verification: stores a hash of <paramref name="code"/> and returns when the next code may be sent.
    /// Refused while the resend cooldown runs or when the day's sends are used up.
    /// </summary>
    public DateTimeOffset StartVerification(string code, DateTimeOffset now, VerificationRules rules)
    {
        EnsureCanSend(now, rules);
        SetCode(code, now, rules.CodeLifetime);
        return now + rules.ResendCooldown;
    }

    /// <summary>
    /// Starts a check by message: the person sends <paramref name="code"/> to us from this WhatsApp number, which costs
    /// nothing, so there is a daily limit but no waiting time. The person sees this code in the app, so it must never
    /// work in <see cref="Confirm"/>: it is stored under another prefix and only <see cref="ConfirmByMessage"/> takes it.
    /// </summary>
    public void StartMessageCheck(string code, DateTimeOffset now, TimeSpan lifetime, int maxPerDay)
    {
        if (Kind != ContactKind.Whatsapp)
        {
            throw new ProfileDomainException("profile.contact_not_verifiable", "Only WhatsApp numbers can be confirmed with a message.");
        }

        if (IsVerified)
        {
            throw new ProfileDomainException("profile.contact_already_verified", "This contact is already verified.");
        }

        EnsureBelowDailyLimit(now, maxPerDay);
        SetCode(MessagePrefix + code, now, lifetime);
    }

    /// <summary>
    /// Confirms the contact when <paramref name="code"/> came in a message from its number. The caller must have the
    /// number from WhatsApp itself. Attempts are not counted: whoever sends from this number may confirm it.
    /// </summary>
    public bool ConfirmByMessage(string code, DateTimeOffset now)
    {
        if (Kind != ContactKind.Whatsapp || IsVerified || CodeHash is null || CodeSalt is null || now >= CodeExpiresAt
            || !VerificationCodes.IsWellFormed(code) || !CryptographicOperations.FixedTimeEquals(Hash(CodeSalt, MessagePrefix + code), CodeHash))
        {
            return false;
        }

        VerifiedAt = now;
        ClearCode(now);
        return true;
    }

    private void SetCode(string code, DateTimeOffset now, TimeSpan lifetime)
    {
        if (SendWindowStartedAt is not { } window || now >= window + TimeSpan.FromDays(1))
        {
            SendWindowStartedAt = now;
            SendCount = 0;
        }

        CodeSalt = RandomNumberGenerator.GetBytes(16);
        CodeHash = Hash(CodeSalt, code);
        CodeExpiresAt = now + lifetime;
        CodeAttempts = 0;
        CodeSentAt = now;
        SendCount++;
        UpdatedAt = now;
    }

    /// <summary>Throws when no code may be sent now (checked before anything is recorded or sent).</summary>
    public void EnsureCanSend(DateTimeOffset now, VerificationRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (!CanVerify)
        {
            throw new ProfileDomainException("profile.contact_not_verifiable", "This contact type cannot be verified yet.");
        }

        if (IsVerified)
        {
            throw new ProfileDomainException("profile.contact_already_verified", "This contact is already verified.");
        }

        if (CodeSentAt is { } sent && now < sent + rules.ResendCooldown)
        {
            throw new ProfileDomainException("profile.code_cooldown", "A code was sent a moment ago; wait before asking for another.");
        }

        EnsureBelowDailyLimit(now, rules.MaxSendsPerDay);
    }

    private void EnsureBelowDailyLimit(DateTimeOffset now, int maxPerDay)
    {
        var windowOpen = SendWindowStartedAt is { } window && now < window + TimeSpan.FromDays(1);
        if (windowOpen && SendCount >= maxPerDay)
        {
            throw new ProfileDomainException("profile.code_limit", "Too many codes for this contact today; try again tomorrow.");
        }
    }

    /// <summary>Checks a code. A wrong code counts an attempt; after the last allowed attempt the code is void.</summary>
    public CodeCheck Confirm(string? code, DateTimeOffset now, VerificationRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (CodeHash is null || CodeSalt is null || CodeExpiresAt is null)
        {
            return CodeCheck.NoCode;
        }

        if (CodeAttempts >= rules.MaxAttempts)
        {
            return CodeCheck.TooManyAttempts;
        }

        if (now >= CodeExpiresAt)
        {
            ClearCode(now);
            return CodeCheck.Expired;
        }

        if (code is null || !VerificationCodes.IsWellFormed(code) || !CryptographicOperations.FixedTimeEquals(Hash(CodeSalt, code), CodeHash))
        {
            CodeAttempts++;
            UpdatedAt = now;
            return CodeAttempts >= rules.MaxAttempts ? CodeCheck.TooManyAttempts : CodeCheck.Wrong;
        }

        VerifiedAt = now;
        ClearCode(now);
        return CodeCheck.Verified;
    }

    /// <summary>
    /// Voids the current code after the provider refused it. The send still counts (cooldown and daily limit), so a
    /// failing provider cannot be used to get around the limits.
    /// </summary>
    public void CancelCode(DateTimeOffset now) => ClearCode(now);

    private void ClearCode(DateTimeOffset now)
    {
        CodeHash = null;
        CodeSalt = null;
        CodeExpiresAt = null;
        CodeAttempts = 0;
        UpdatedAt = now;
    }

    private byte[] Hash(byte[] salt, string code) =>
        SHA256.HashData([.. salt, .. Id.ToByteArray(), .. Encoding.ASCII.GetBytes(code)]);
}

/// <summary>Six-digit one-time codes from a cryptographic random source.</summary>
public static class VerificationCodes
{
    public const int Length = 6;

    public static string Create() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    public static bool IsWellFormed(string code) => code.Length == Length && code.All(char.IsAsciiDigit);
}

/// <summary>CEA registration numbers (C-05): salesperson <c>R123456A</c> or agency licence <c>L1234567A</c>.</summary>
public static partial class CeaNumbers
{
    /// <summary>Upper-cases and removes spaces; null when blank. Throws when the format is wrong.</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var compact = string.Concat(value.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        if (!Pattern().IsMatch(compact))
        {
            throw new ProfileDomainException("profile.cea_number_invalid", "A CEA registration number looks like R123456A (salesperson) or L1234567A (agency).");
        }

        return compact;
    }

    [GeneratedRegex("^(R[0-9]{6}|L[0-9]{7})[A-Z]$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}

/// <summary>Normalises contact values so the same number or account is stored once.</summary>
public static partial class ContactValues
{
    /// <summary>
    /// Phone kinds: spaces, dashes, dots and brackets are removed; a number without <c>+</c> of exactly 8 digits gets
    /// the default calling code (Singapore, 65, from configuration); the result must be <c>+</c> and 8 to 15 digits.
    /// Telegram: a user name of 5 to 32 letters, digits or underscores, with or without <c>@</c>, stored in lower case.
    /// </summary>
    public static string Normalize(ContactKind kind, string? value, string defaultCallingCode)
    {
        var text = value?.Trim() ?? string.Empty;
        if (kind == ContactKind.Telegram)
        {
            var name = text.StartsWith('@') ? text[1..] : text;
            if (!TelegramName().IsMatch(name))
            {
                throw new ProfileDomainException("profile.contact_value_invalid", "A Telegram user name has 5 to 32 letters, digits or underscores.");
            }

            return name.ToLowerInvariant();
        }

        var compact = string.Concat(text.Where(c => c is not (' ' or '-' or '.' or '(' or ')')));
        if (!compact.StartsWith('+') && compact.Length == 8 && compact.All(char.IsAsciiDigit))
        {
            compact = "+" + defaultCallingCode + compact;
        }

        if (!E164().IsMatch(compact))
        {
            throw new ProfileDomainException("profile.contact_value_invalid", "Enter the number with its country code, for example +65 9123 4567.");
        }

        return compact;
    }

    [GeneratedRegex("^\\+[1-9][0-9]{7,14}$", RegexOptions.CultureInvariant)]
    private static partial Regex E164();

    [GeneratedRegex("^[A-Za-z0-9_]{5,32}$", RegexOptions.CultureInvariant)]
    private static partial Regex TelegramName();
}
