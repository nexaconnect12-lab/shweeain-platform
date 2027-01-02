using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Application;

/// <summary>E-mails to staff about work that waits in the portal (configuration section <c>StaffNotices</c>, K-219).</summary>
public sealed class StaffNoticeOptions : IValidatableObject
{
    public const string SectionName = "StaffNotices";

    /// <summary>Who gets them. Empty: nobody, and nothing is checked.</summary>
    public string To { get; set; } = string.Empty;

    /// <summary>The address of the staff portal, for the link.</summary>
    public string PortalUrl { get; set; } = string.Empty;

    /// <summary>How often the queues are looked at; a report is told at the next look.</summary>
    [Range(1, 1440)] public int CheckMinutes { get; set; } = 10;

    /// <summary>At least this long between two e-mails, except for reports.</summary>
    [Range(0, 1440)] public int CollectMinutes { get; set; } = 60;

    /// <summary>One reminder about an item that still waits this long after the first e-mail.</summary>
    [Range(1, 720)] public int ReminderHours { get; set; } = 24;

    /// <summary>No e-mails from this hour on, except for reports. The same hour twice: no quiet time.</summary>
    [Range(0, 23)] public int QuietFromHour { get; set; } = 22;

    [Range(0, 23)] public int QuietUntilHour { get; set; } = 8;

    [Required] public string TimeZone { get; set; } = "Asia/Singapore";

    public bool Enabled => To.Length > 0;

    public bool IsQuiet(DateTimeOffset now)
    {
        var hour = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(TimeZone)).Hour;
        return QuietFromHour <= QuietUntilHour
            ? hour >= QuietFromHour && hour < QuietUntilHour
            : hour >= QuietFromHour || hour < QuietUntilHour;
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(TimeZone, out _))
        {
            yield return new ValidationResult("StaffNotices:TimeZone is not known.", [nameof(TimeZone)]);
        }

        if (Enabled && !MailAddress.TryCreate(To, out _))
        {
            yield return new ValidationResult("StaffNotices:To must be an e-mail address.", [nameof(To)]);
        }

        if (Enabled && !(Uri.TryCreate(PortalUrl, UriKind.Absolute, out var portal) && portal.Scheme == Uri.UriSchemeHttps))
        {
            yield return new ValidationResult("StaffNotices:PortalUrl must be an https address when StaffNotices:To is set.", [nameof(PortalUrl)]);
        }
    }
}

/// <param name="Urgent">A report with an urgent reason.</param>
public sealed record WaitingItem(WaitingKind Kind, Guid Id, bool Urgent = false);

/// <summary>How much of one kind waits, and how much of it staff hear about for the first time.</summary>
public sealed record WaitingCount(WaitingKind Kind, int Count, int New, int Urgent);

/// <param name="Reminder">Something was told before and still waits after <see cref="StaffNoticeOptions.ReminderHours"/>.</param>
public sealed record StaffNoticeSummary(IReadOnlyList<WaitingCount> Waiting, bool Reminder);

public interface IStaffNoticeRepository
{
    /// <summary>Waits until no other copy of the server is at it, for the rest of the transaction.</summary>
    Task TakeTurnAsync(CancellationToken cancellationToken);

    Task<List<StaffNotice>> AllAsync(CancellationToken cancellationToken);

    void Add(StaffNotice notice);

    void Remove(StaffNotice notice);
}

/// <summary>Decides when staff are told what waits. Several copies of the server take turns, so one e-mail goes out.</summary>
public sealed class StaffNoticeService(IStaffNoticeRepository notices, IAdminUnitOfWork unitOfWork, StaffNoticeOptions options, TimeProvider clock)
{
    private static readonly TimeSpan KeepGone = TimeSpan.FromDays(1);

    /// <param name="send">Sends the e-mail. When it throws, nothing is noted, and the next look tries again.</param>
    /// <returns>Whether an e-mail was sent.</returns>
    public Task<bool> RunOnceAsync(IReadOnlyList<WaitingItem> waiting, Func<StaffNoticeSummary, CancellationToken, Task> send, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(waiting);
        ArgumentNullException.ThrowIfNull(send);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            await notices.TakeTurnAsync(ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            var known = (await notices.AllAsync(ct).ConfigureAwait(false)).ToDictionary(n => (n.Kind, n.ItemId));
            DateTimeOffset? last = known.Count == 0 ? null : known.Values.Max(n => n.LastNoticeAt);

            var waitingKeys = waiting.Select(w => (w.Kind, w.Id)).ToHashSet();
            foreach (var (key, notice) in known.Where(k => !waitingKeys.Contains(k.Key)))
            {
                notice.MarkGone(now);
                if (notice.GoneAt <= now - KeepGone)
                {
                    notices.Remove(notice);
                }
            }

            var fresh = waiting.Where(w => !known.TryGetValue((w.Kind, w.Id), out var n) || n.GoneAt is not null).ToList();
            var overdue = known.Values.Where(n => n.GoneAt is null && n.RemindedAt is null && n.NotifiedAt <= now.AddHours(-options.ReminderHours)).ToList();
            var mayWrite = !options.IsQuiet(now) && (last is null || now - last >= TimeSpan.FromMinutes(options.CollectMinutes));
            if (!fresh.Any(w => w.Kind == WaitingKind.Report) && !(mayWrite && fresh.Count + overdue.Count > 0))
            {
                return false;
            }

            await send(Summary(waiting, fresh, overdue.Count > 0), ct).ConfigureAwait(false);
            foreach (var item in fresh)
            {
                if (known.TryGetValue((item.Kind, item.Id), out var notice))
                {
                    notice.NotifyAgain(now);
                }
                else
                {
                    notices.Add(new StaffNotice(item.Kind, item.Id, now));
                }
            }

            overdue.ForEach(n => n.Remind(now));
            return true;
        }, cancellationToken);
    }

    private static StaffNoticeSummary Summary(IReadOnlyList<WaitingItem> waiting, List<WaitingItem> fresh, bool reminder) => new(
        [.. waiting.GroupBy(w => w.Kind).OrderBy(g => g.Key)
            .Select(g => new WaitingCount(g.Key, g.Count(), fresh.Count(f => f.Kind == g.Key), g.Count(w => w.Urgent)))],
        reminder);
}
