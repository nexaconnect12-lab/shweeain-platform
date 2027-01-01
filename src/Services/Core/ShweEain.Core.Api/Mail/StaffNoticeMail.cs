using System.Globalization;
using Microsoft.Extensions.Options;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.Listing.Application;
using ShweEain.Wanted.Application;

namespace ShweEain.Core.Api.Mail;

/// <summary>Looks at the staff portal's queues and tells staff by e-mail what waits (K-219): numbers and a link, no names or texts.</summary>
internal sealed class StaffNoticeRun(
    ListingModerationService listings, WantedService wanted, IAdminRepository cases, IAppealRepository appeals, IFeedbackRepository feedback,
    StaffNoticeService notices, IMailSender mail, StaffNoticeOptions options)
{
    /// <summary>The queues are read oldest first; with more than this waiting, the newest are told once there is room.</summary>
    private const int Limit = 200;

    public async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!options.Enabled || !mail.Enabled)
        {
            return false;
        }

        List<WaitingItem> waiting =
        [
            .. (await listings.ListPendingReviewAsync(Limit, cancellationToken).ConfigureAwait(false)).Select(l => new WaitingItem(WaitingKind.Listing, l.ListingId)),
            .. (await wanted.ListPendingReviewAsync(cancellationToken, Limit).ConfigureAwait(false)).Select(w => new WaitingItem(WaitingKind.WantedRequest, w.Ad.Id)),
            .. (await cases.ListCasesAsync(CaseStatus.Open, null, null, Limit, cancellationToken).ConfigureAwait(false)).Select(c => new WaitingItem(WaitingKind.Report, c.Id, c.IsUrgent)),
            .. (await appeals.ListAsync(AppealStatus.Open, null, Limit, cancellationToken).ConfigureAwait(false)).Select(a => new WaitingItem(WaitingKind.Appeal, a.Id)),
            .. (await feedback.ListAsync(FeedbackStatus.New, null, Limit, cancellationToken).ConfigureAwait(false)).Select(f => new WaitingItem(WaitingKind.Feedback, f.Id)),
        ];
        return await notices.RunOnceAsync(waiting, (summary, ct) =>
        {
            var (subject, text) = StaffNoticeMail.Write(summary, options);
            return mail.SendAsync(options.To, subject, text, ct);
        }, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>In English, as the staff portal.</summary>
internal static class StaffNoticeMail
{
    public static (string Subject, string Text) Write(StaffNoticeSummary summary, StaffNoticeOptions options)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(options);
        var amounts = summary.Waiting.Select(w => Amount(w.Kind, w.Count)).ToList();
        var list = amounts.Count > 1 ? $"{string.Join(", ", amounts[..^1])} and {amounts[^1]}" : amounts[0];
        var subject = $"{(summary.Reminder ? "Reminder: " : string.Empty)}{list} waiting in the staff portal";
        var lines = summary.Waiting.Select(w => $"- {Amount(w.Kind, w.Count)}{Details(w)}");
        List<string> paragraphs = ["Hello,", "This is waiting in the staff portal:", string.Join('\n', lines)];
        if (summary.Reminder)
        {
            paragraphs.Add($"Some of it has been waiting for more than {(options.ReminderHours == 1 ? "1 hour" : $"{options.ReminderHours} hours")}.");
        }

        return (subject, string.Join("\n\n", [.. paragraphs, options.PortalUrl, "TohEain"]));
    }

    private static string Details(WaitingCount w)
    {
        List<string> details = [];
        if (w.New > 0)
        {
            details.Add($"{w.New.ToString(CultureInfo.InvariantCulture)} new");
        }

        if (w.Urgent > 0)
        {
            details.Add($"{w.Urgent.ToString(CultureInfo.InvariantCulture)} urgent");
        }

        return details.Count == 0 ? string.Empty : $" ({string.Join(", ", details)})";
    }

    private static string Amount(WaitingKind kind, int count)
    {
        var (one, many) = kind switch
        {
            WaitingKind.Listing => ("room ad", "room ads"),
            WaitingKind.WantedRequest => ("room request", "room requests"),
            WaitingKind.Report => ("report", "reports"),
            WaitingKind.Appeal => ("appeal", "appeals"),
            WaitingKind.Feedback => ("website message", "website messages"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        return $"{count.ToString(CultureInfo.InvariantCulture)} {(count == 1 ? one : many)}";
    }
}

internal sealed partial class StaffNoticeWorker(IServiceScopeFactory scopes, StaffNoticeOptions options, TimeProvider clock, ILogger<StaffNoticeWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.CheckMinutes), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (await scope.ServiceProvider.GetRequiredService<StaffNoticeRun>().RunOnceAsync(stoppingToken).ConfigureAwait(false))
                {
                    LogSent();
                }
            }
#pragma warning disable CA1031 // An unhandled exception here would stop the whole host.
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                LogFailed(ex);
            }
        }
    }

    [LoggerMessage(EventId = 2108, Level = LogLevel.Information, Message = "Staff were told by e-mail what waits in the portal.")]
    private partial void LogSent();

    [LoggerMessage(EventId = 2109, Level = LogLevel.Warning, Message = "Staff could not be told what waits in the portal; the next look tries again.")]
    private partial void LogFailed(Exception ex);
}

internal static class StaffNoticeSetup
{
    /// <summary>Call after the Admin, Listing and Wanted modules and the mail sender are registered.</summary>
    public static void AddStaffNotices(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<StaffNoticeOptions>().Bind(builder.Configuration.GetSection(StaffNoticeOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<StaffNoticeOptions>>().Value);
        builder.Services.AddScoped<StaffNoticeRun>();
        if (!string.IsNullOrEmpty(builder.Configuration[$"{StaffNoticeOptions.SectionName}:{nameof(StaffNoticeOptions.To)}"]))
        {
            builder.Services.AddHostedService<StaffNoticeWorker>();
        }
    }
}
