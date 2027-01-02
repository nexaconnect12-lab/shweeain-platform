using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.Ai.Application;
using ShweEain.Listing.Application;
using ShweEain.Messaging.Application;
using ShweEain.Wanted.Application;

namespace ShweEain.Core.Api.Retention;

/// <summary>How long personal data is kept (section <c>Retention</c>, ADR-0019, DATABASE_DESIGN.md §6).</summary>
internal sealed class RetentionOptions
{
    public const string SectionName = "Retention";

    /// <summary>Runs the retention job in this process.</summary>
    public bool Enabled { get; set; } = true;

    [Range(1, 1440)] public int IntervalMinutes { get; set; } = 60;

    [Range(1, 5000)] public int BatchSize { get; set; } = 200;

    /// <summary>Listings and room requests the person deleted.</summary>
    [Range(1, 3650)] public int DeletedAdDays { get; set; } = 90;

    /// <summary>Listings and room requests that ended and have not changed since.</summary>
    [Range(30, 3650)] public int EndedAdDays { get; set; } = 365;

    /// <summary>Conversations after their last message.</summary>
    [Range(30, 3650)] public int ConversationDays { get; set; } = 365;

    [Range(30, 3650)] public int ContactRevealDays { get; set; } = 365;

    /// <summary>Report cases after they close, with the message text copied as evidence. At least a year; the database checks that too.</summary>
    [Range(365, 3650)] public int ClosedCaseDays { get; set; } = 730;

    /// <summary>Appeals after they were decided. At least a year; the database checks that too.</summary>
    [Range(365, 3650)] public int ClosedAppealDays { get; set; } = 730;

    /// <summary>Suspensions after they were lifted or the account was deleted. At least a year; the database checks that too.</summary>
    [Range(365, 3650)] public int SuspensionDays { get; set; } = 730;

    /// <summary>Records of AI help (who, when, cost; never the texts). Longer than a month, because they carry the month's cost.</summary>
    [Range(32, 3650)] public int AiRequestDays { get; set; } = 90;

    /// <summary>Feedback from the website, with its screenshot. The website's privacy notice and form name the period too.</summary>
    [Range(1, 3650)] public int FeedbackDays { get; set; } = 180;

    /// <summary>Errors inside the app, after they were last seen. The privacy notice names the period too.</summary>
    [Range(1, 3650)] public int AppErrorDays { get; set; } = 90;
}

/// <summary>What one run erased.</summary>
internal sealed record RetentionResult(int Listings, int Requests, int Conversations, int Reveals, int Cases, int Suspensions, int Appeals, int BlockedIdentities, int AiRequests, int Feedback, int AppErrors, IReadOnlyList<Exception> Failures)
{
    public int Total => Listings + Requests + Conversations + Reveals + Cases + Suspensions + Appeals + BlockedIdentities + AiRequests + Feedback + AppErrors;
}

/// <summary>
/// Erases personal data past its period across the modules. Every step is idempotent and independent: one failing does
/// not stop the others, and the next run picks up what is left. Cases go first, because they hold ads. Photos of erased
/// listings are deleted by the Media clean-up.
/// </summary>
internal sealed class RetentionRun(
    ListingService listings,
    WantedService wanted,
    IMessagingRetention messaging,
    AdminRetentionService admin,
    IAiRequestRepository ai,
    IOptions<RetentionOptions> settings,
    TimeProvider clock)
{
    public async Task<RetentionResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        var options = settings.Value;
        var now = clock.GetUtcNow();
        var (deleted, ended) = (TimeSpan.FromDays(options.DeletedAdDays), TimeSpan.FromDays(options.EndedAdDays));
        var failures = new List<Exception>();

        async Task<int> StepAsync(Func<Task<int>> step)
        {
            try
            {
                return await step().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                failures.Add(ex);
                return 0;
            }
        }

        var cases = await StepAsync(() => EraseCasesAsync(now.AddDays(-options.ClosedCaseDays), options.BatchSize, cancellationToken)).ConfigureAwait(false);
        var suspensions = await StepAsync(() => admin.EraseSuspensionsAsync(now.AddDays(-options.SuspensionDays), cancellationToken)).ConfigureAwait(false);
        var appeals = await StepAsync(() => admin.EraseAppealsAsync(now.AddDays(-options.ClosedAppealDays), cancellationToken)).ConfigureAwait(false);
        var identities = await StepAsync(() => admin.EraseBlockedIdentitiesAsync(cancellationToken)).ConfigureAwait(false);
        var ads = await StepAsync(() => listings.EraseEndedAsync(deleted, ended, options.BatchSize, cancellationToken)).ConfigureAwait(false);
        var requests = await StepAsync(() => wanted.EraseEndedAsync(deleted, ended, options.BatchSize, cancellationToken)).ConfigureAwait(false);
        var conversations = await StepAsync(() => EraseConversationsAsync(now.AddDays(-options.ConversationDays), options.BatchSize, cancellationToken)).ConfigureAwait(false);
        var reveals = await StepAsync(() => messaging.EraseRevealsBeforeAsync(now.AddDays(-options.ContactRevealDays), cancellationToken)).ConfigureAwait(false);
        var help = await StepAsync(() => ai.EraseBeforeAsync(now.AddDays(-options.AiRequestDays), cancellationToken)).ConfigureAwait(false);
        var feedback = await StepAsync(() => admin.EraseFeedbackAsync(now.AddDays(-options.FeedbackDays), cancellationToken)).ConfigureAwait(false);
        var appErrors = await StepAsync(() => admin.EraseAppErrorsAsync(now.AddDays(-options.AppErrorDays), cancellationToken)).ConfigureAwait(false);
        return new RetentionResult(ads, requests, conversations, reveals, cases, suspensions, appeals, identities, help, feedback, appErrors, failures);
    }

    /// <summary>The copied message text (Messaging) goes before the case that leads to it, so a failure never orphans it.</summary>
    private async Task<int> EraseCasesAsync(DateTimeOffset closedBefore, int batchSize, CancellationToken cancellationToken)
    {
        var total = 0;
        while (true)
        {
            var batch = await admin.ListExpiredCasesAsync(closedBefore, batchSize, cancellationToken).ConfigureAwait(false);
            if (batch.Count == 0)
            {
                return total;
            }

            await messaging.EraseReportsAsync([.. batch.SelectMany(c => c.SourceReportIds)], cancellationToken).ConfigureAwait(false);
            var erased = await admin.EraseCasesAsync([.. batch.Select(c => c.CaseId)], closedBefore, cancellationToken).ConfigureAwait(false);
            total += erased;
            if (erased == 0 || batch.Count < batchSize)
            {
                return total;
            }
        }
    }

    private async Task<int> EraseConversationsAsync(DateTimeOffset idleSince, int batchSize, CancellationToken cancellationToken)
    {
        var total = 0;
        int erased;
        do
        {
            erased = await messaging.EraseConversationsIdleSinceAsync(idleSince, batchSize, cancellationToken).ConfigureAwait(false);
            total += erased;
        }
        while (erased == batchSize);
        return total;
    }
}

internal sealed partial class RetentionWorker(IServiceScopeFactory scopes, IOptions<RetentionOptions> options, TimeProvider clock, ILogger<RetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.IntervalMinutes), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await RunAsync(stoppingToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // An unhandled exception here would stop the whole host.
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                LogFailed(ex);
            }
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<RetentionRun>().RunOnceAsync(cancellationToken).ConfigureAwait(false);
        if (result.Total > 0)
        {
            LogRun(result.Listings, result.Requests, result.Conversations, result.Reveals, result.Cases, result.Suspensions, result.Appeals, result.BlockedIdentities, result.AiRequests, result.Feedback, result.AppErrors);
        }

        foreach (var failure in result.Failures)
        {
            LogFailed(failure);
        }
    }

    [LoggerMessage(EventId = 2101, Level = LogLevel.Information, Message = "Retention erased {Listings} listings, {Requests} room requests, {Conversations} conversations, {Reveals} contact reveals, {Cases} report cases, {Suspensions} suspensions, {Appeals} appeals, {Identities} blocked identities, {AiRequests} AI help records, {Feedback} feedback entries and {AppErrors} app errors.")]
    private partial void LogRun(int listings, int requests, int conversations, int reveals, int cases, int suspensions, int appeals, int identities, int aiRequests, int feedback, int appErrors);

    [LoggerMessage(EventId = 2102, Level = LogLevel.Error, Message = "A retention step failed; it runs again at the next interval.")]
    private partial void LogFailed(Exception ex);
}

/// <summary>Admin → Listing: a listing with a report case, open or closed, is kept until the case is erased.</summary>
internal sealed class ListingReportHolds(IAdminRetention cases) : IListingRetentionHolds
{
    public Task<IReadOnlySet<Guid>> HeldAsync(IReadOnlyCollection<Guid> listingIds, CancellationToken cancellationToken) =>
        cases.SubjectsWithCasesAsync(ReportSubjectKind.Listing, listingIds, cancellationToken);
}

/// <summary>Admin → Wanted: the same for room requests.</summary>
internal sealed class WantedReportHolds(IAdminRetention cases) : IWantedRetentionHolds
{
    public Task<IReadOnlySet<Guid>> HeldAsync(IReadOnlyCollection<Guid> adIds, CancellationToken cancellationToken) =>
        cases.SubjectsWithCasesAsync(ReportSubjectKind.WantedRequest, adIds, cancellationToken);
}
