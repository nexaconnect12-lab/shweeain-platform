using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Application;

/// <summary>Recognising people who deleted a suspended account (section <c>BlockedIdentity</c>, K-142, ADR-0019).</summary>
public sealed class BlockedIdentityOptions : IValidatableObject
{
    public const string SectionName = "BlockedIdentity";
    public const int MinKeyBytes = 32;

    /// <summary>
    /// Secret HMAC key, Base64, at least 32 random bytes (user secrets or environment, never a file in Git). Without it
    /// nothing is stored and nobody is recognised. Changing it makes the stored codes useless.
    /// </summary>
    public string? Key { get; set; }

    /// <summary>How long the code of an e-mail address is kept.</summary>
    [Range(1, 3650)] public int RetentionDays { get; set; } = 730;

    public bool Enabled => !string.IsNullOrWhiteSpace(Key);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Enabled && !(TryKey(Key!, out var bytes) && bytes.Length >= MinKeyBytes))
        {
            yield return new ValidationResult($"BlockedIdentity:Key must be Base64 of at least {MinKeyBytes} random bytes.", [nameof(Key)]);
        }
    }

    /// <summary>
    /// The code of an address: HMAC-SHA-256, in hex, of its lower-case form without a "+tag" and, for Gmail, without dots,
    /// because those variants reach the same mailbox.
    /// </summary>
    public string HashOf(string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        if (!Enabled)
        {
            throw new InvalidOperationException("BlockedIdentity:Key is not set.");
        }

        return Convert.ToHexStringLower(HMACSHA256.HashData(Convert.FromBase64String(Key!), Encoding.UTF8.GetBytes(Normalise(email))));
    }

    private static string Normalise(string email)
    {
        var address = email.Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        var at = address.LastIndexOf('@');
        if (at <= 0)
        {
            return address;
        }

        var (local, domain) = (address[..at], address[(at + 1)..]);
        if (local.IndexOf('+', StringComparison.Ordinal) is > 0 and var plus)
        {
            local = local[..plus];
        }

        if (domain is "gmail.com" or "googlemail.com")
        {
            (local, domain) = (local.Replace(".", string.Empty, StringComparison.Ordinal), "gmail.com");
        }

        return $"{local}@{domain}";
    }

    private static bool TryKey(string value, out byte[] key)
    {
        try
        {
            key = Convert.FromBase64String(value);
            return true;
        }
        catch (FormatException)
        {
            key = [];
            return false;
        }
    }
}

/// <summary>A closed case past its retention, with Messaging's reports it refers to.</summary>
public sealed record ExpiredCase(Guid CaseId, IReadOnlyList<Guid> SourceReportIds);

/// <summary>The verified e-mail address of an account, from the identity provider (adapter in Core.Api). Never log or store it.</summary>
public interface IAccountEmails
{
    Task<string?> FindAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Retention and account closure in schema <c>admin</c>. Each call is its own statement or joins the current transaction.</summary>
public interface IAdminRetention
{
    /// <summary>Which of the subjects have a case, open or closed, about them or a conversation about them. Cases are erased after their period, and with them the hold.</summary>
    Task<IReadOnlySet<Guid>> SubjectsWithCasesAsync(ReportSubjectKind kind, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken);

    /// <summary>Whether an urgent case against the person is still open (it delays their account deletion, ADR-0020).</summary>
    Task<bool> HasOpenUrgentCaseAsync(Guid reportedUserId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExpiredCase>> CasesClosedBeforeAsync(DateTimeOffset before, int limit, CancellationToken cancellationToken);

    /// <summary>Erases closed cases and their reports. The database refuses cases closed less than a year ago.</summary>
    Task<int> EraseCasesAsync(IReadOnlyCollection<Guid> caseIds, DateTimeOffset closedBefore, CancellationToken cancellationToken);

    /// <summary>Erases suspensions lifted, or whose account was deleted, before the time (at least a year ago).</summary>
    Task<int> EraseSuspensionsAsync(DateTimeOffset endedBefore, CancellationToken cancellationToken);

    /// <summary>Erases appeals decided before the time. The database refuses those decided less than a year ago.</summary>
    Task<int> EraseAppealsAsync(DateTimeOffset closedBefore, CancellationToken cancellationToken);

    Task<int> EraseBlockedIdentitiesAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Erases feedback written before the time, done or not, with its screenshot.</summary>
    Task<int> EraseFeedbackAsync(DateTimeOffset writtenBefore, CancellationToken cancellationToken);

    /// <summary>Erases errors of the app that were last seen before the time.</summary>
    Task<int> EraseAppErrorsAsync(DateTimeOffset lastSeenBefore, CancellationToken cancellationToken);

    Task BlockIdentityAsync(BlockedIdentity identity, CancellationToken cancellationToken);

    Task<SuspensionReason?> FindBlockedIdentityAsync(string emailHash, DateTimeOffset now, CancellationToken cancellationToken);

    Task ForgetIdentityAsync(string emailHash, CancellationToken cancellationToken);

    Task<bool> IsScreenedAsync(Guid userId, CancellationToken cancellationToken);

    Task MarkScreenedAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Account deletion: dates the person's active suspension, forgets that they were screened, closes their open appeals
    /// and clears what they wrote in them.
    /// </summary>
    Task CloseAccountAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}

internal static class AuditLog
{
    /// <summary>Appends to the hash chain inside the current transaction.</summary>
    public static async Task<AuditEntry> AppendAsync(IAdminRepository repository, AuditRecord record, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await repository.LockAuditAsync(cancellationToken).ConfigureAwait(false);
        var previous = await repository.LastAuditAsync(cancellationToken).ConfigureAwait(false);
        var entry = AuditEntry.Append(previous, record, now);
        repository.Add(entry);
        return entry;
    }
}

/// <summary>Remembers the e-mail code of accounts deleted while suspended, and forgets it when staff lift a suspension.</summary>
public sealed class BlockedIdentities(
    IAdminRepository repository,
    IAdminRetention retention,
    IAdminUnitOfWork unitOfWork,
    IAccountEmails emails,
    BlockedIdentityOptions options,
    TimeProvider clock)
{
    /// <summary>
    /// Runs before the account is deleted at the identity provider, so the address can still be read; a failure stops the
    /// deletion, which is retried. The person's reports stay without them as the reporter.
    /// </summary>
    public async Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Read first and used only if a suspension is found under the lock that suspending takes too.
        var email = options.Enabled ? await emails.FindAsync(userId, cancellationToken).ConfigureAwait(false) : null;
        await unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockAsync(userId, ct).ConfigureAwait(false);
            var suspension = await repository.FindActiveSuspensionAsync(userId, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            if (suspension is { AccountDeletedAt: null } && !string.IsNullOrWhiteSpace(email))
            {
                await retention.BlockIdentityAsync(new BlockedIdentity(options.HashOf(email), suspension.Reason, now, now.AddDays(options.RetentionDays)), ct).ConfigureAwait(false);
            }

            await retention.CloseAccountAsync(userId, now, ct).ConfigureAwait(false);
            return await repository.ForgetReporterAsync(userId, ct).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Staff lifted the suspension: the address is no longer blocked.</summary>
    public async Task ForgetAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (options.Enabled && await emails.FindAsync(userId, cancellationToken).ConfigureAwait(false) is { Length: > 0 } email)
        {
            await retention.ForgetIdentityAsync(options.HashOf(email), cancellationToken).ConfigureAwait(false);
        }
    }

    internal async Task<(bool Known, SuspensionReason? Reason)> MatchAsync(Guid userId, CancellationToken cancellationToken) =>
        await emails.FindAsync(userId, cancellationToken).ConfigureAwait(false) is { Length: > 0 } email
            ? (true, await retention.FindBlockedIdentityAsync(options.HashOf(email), clock.GetUtcNow(), cancellationToken).ConfigureAwait(false))
            : (false, null);
}

/// <summary>Compares each account once with the blocked identities, before its first change (Core.Api middleware).</summary>
public sealed class AccountScreening(BlockedIdentities identities, IAdminRetention retention, AdminService admin, BlockedIdentityOptions options, TimeProvider clock)
{
    public bool Enabled => options.Enabled;

    /// <summary>
    /// Suspends the account when its address is blocked. Returns whether it is now screened for good (false: the identity
    /// provider does not know the account). Throws when the check could not be made; nothing is marked then.
    /// </summary>
    public async Task<bool> ScreenAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await retention.IsScreenedAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        var (known, reason) = await identities.MatchAsync(userId, cancellationToken).ConfigureAwait(false);
        if (!known)
        {
            return false;
        }

        if (reason is { } blocked)
        {
            await admin.SuspendReturningAsync(userId, blocked, cancellationToken).ConfigureAwait(false);
        }

        await retention.MarkScreenedAsync(userId, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return true;
    }
}

/// <summary>Erases administration records past their period; what was erased (numbers only) is audited.</summary>
public sealed class AdminRetentionService(IAdminRepository repository, IAdminRetention retention, IAdminUnitOfWork unitOfWork, TimeProvider clock)
{
    public Task<IReadOnlyList<ExpiredCase>> ListExpiredCasesAsync(DateTimeOffset closedBefore, int limit, CancellationToken cancellationToken) =>
        retention.CasesClosedBeforeAsync(closedBefore, limit, cancellationToken);

    public Task<int> EraseCasesAsync(IReadOnlyCollection<Guid> caseIds, DateTimeOffset closedBefore, CancellationToken cancellationToken) =>
        AuditedAsync("cases", ct => retention.EraseCasesAsync(caseIds, closedBefore, ct), cancellationToken);

    public Task<int> EraseSuspensionsAsync(DateTimeOffset endedBefore, CancellationToken cancellationToken) =>
        AuditedAsync("suspensions", ct => retention.EraseSuspensionsAsync(endedBefore, ct), cancellationToken);

    public Task<int> EraseAppealsAsync(DateTimeOffset closedBefore, CancellationToken cancellationToken) =>
        AuditedAsync("appeals", ct => retention.EraseAppealsAsync(closedBefore, ct), cancellationToken);

    public Task<int> EraseBlockedIdentitiesAsync(CancellationToken cancellationToken) =>
        AuditedAsync("blocked_identities", ct => retention.EraseBlockedIdentitiesAsync(clock.GetUtcNow(), ct), cancellationToken);

    public Task<int> EraseFeedbackAsync(DateTimeOffset writtenBefore, CancellationToken cancellationToken) =>
        AuditedAsync("feedback", ct => retention.EraseFeedbackAsync(writtenBefore, ct), cancellationToken);

    public Task<int> EraseAppErrorsAsync(DateTimeOffset lastSeenBefore, CancellationToken cancellationToken) =>
        AuditedAsync("app_errors", ct => retention.EraseAppErrorsAsync(lastSeenBefore, ct), cancellationToken);

    private Task<int> AuditedAsync(string target, Func<CancellationToken, Task<int>> erase, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var erased = await erase(ct).ConfigureAwait(false);
            if (erased > 0)
            {
                var record = new AuditRecord(SystemActor.Id, [SystemActor.Role], AuditActions.RecordsErased, "retention", target, Details: erased.ToString(CultureInfo.InvariantCulture));
                await AuditLog.AppendAsync(repository, record, clock.GetUtcNow(), ct).ConfigureAwait(false);
            }

            return erased;
        }, cancellationToken);
}
