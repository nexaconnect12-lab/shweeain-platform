using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShweEain.Listing.Application;

namespace ShweEain.Listing.Infrastructure;

/// <summary>
/// Unit numbers encrypted with ASP.NET Core Data Protection (authenticated encryption, rotating keys; INV-10). The key
/// ring lives where <c>DataProtection:KeysPath</c> points (Development: the per-user default). Production key storage
/// and protection of the key ring are open (KNOWN_ISSUES K-101).
/// </summary>
internal sealed partial class DataProtectionUnitNumberProtector(IDataProtectionProvider provider, ILogger<DataProtectionUnitNumberProtector> logger) : IUnitNumberProtector
{
    private readonly IDataProtector _protector = provider.CreateProtector("ShweEain.Listing.UnitNumber.v1");

    public byte[] Protect(string unitNumber) => _protector.Protect(Encoding.UTF8.GetBytes(unitNumber));

    public string? Unprotect(byte[] protectedValue)
    {
        try
        {
            return Encoding.UTF8.GetString(_protector.Unprotect(protectedValue));
        }
        catch (CryptographicException ex)
        {
            LogUnreadable(ex.GetType().Name);
            return null;
        }
    }

    // Never logs the value or the exception message.
    [LoggerMessage(Level = LogLevel.Warning, Message = "A stored unit number could not be decrypted ({Error}); is the Data Protection key ring missing?")]
    private partial void LogUnreadable(string error);
}

/// <summary>
/// Expires listings whose validity has ended (INV-05), raises expiry reminders (FR-LST-07), asks whether rooms are still
/// available and pauses the ads of those who do not answer, deletes stale wizard drafts
/// and old daily counts, every <c>Listing:MaintenanceIntervalMinutes</c>. Several instances may run: expiry and reminders
/// take each listing in its own transaction and skip ones changed meanwhile, and the deletions are idempotent.
/// </summary>
internal sealed partial class ListingMaintenanceWorker(IServiceScopeFactory scopes, ListingOptions options, TimeProvider clock, ILogger<ListingMaintenanceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.MaintenanceIntervalMinutes), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var listings = scope.ServiceProvider.GetRequiredService<ListingService>();
                var expired = await listings.ExpireDueAsync(stoppingToken).ConfigureAwait(false);
                var reminded = await listings.RemindOfExpiringAsync(stoppingToken).ConfigureAwait(false);
                var (asked, paused) = await listings.CheckAvailabilityAsync(stoppingToken).ConfigureAwait(false);
                var drafts = await listings.PurgeStaleDraftsAsync(stoppingToken).ConfigureAwait(false);
                var stats = await listings.PurgeOldStatsAsync(stoppingToken).ConfigureAwait(false);
                if (expired + reminded + asked + paused + drafts + stats > 0)
                {
                    LogRun(expired, reminded, asked, paused, drafts, stats);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogFailed(ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Listing maintenance: {Expired} listings expired, {Reminded} expiry reminders raised, {Asked} advertisers asked whether the room is still available, {Paused} listings paused without an answer, {Drafts} stale drafts and {Stats} old daily counts deleted.")]
    private partial void LogRun(int expired, int reminded, int asked, int paused, int drafts, int stats);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Listing maintenance failed; it runs again at the next interval.")]
    private partial void LogFailed(Exception ex);
}

/// <summary>
/// Writes the view and share counts collected by <see cref="ListingStatsRecorder"/> every
/// <c>Listing:StatsFlushSeconds</c>, and once more on shutdown. A failed write puts the counts back for the next try.
/// Runs in every process that counts (each holds its own counts in memory).
/// </summary>
internal sealed partial class ListingStatsFlusher(IServiceScopeFactory scopes, ListingStatsRecorder recorder, ListingOptions options, TimeProvider clock, ILogger<ListingStatsFlusher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.StatsFlushSeconds), clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await FlushAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);

        // The host's own token: the stopped loop's token is already cancelled, and the counts it drained were restored.
        try
        {
            await FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown timed out: the remaining counts are lost (approximate statistics, ADR-0014).
        }
    }

    internal async Task FlushAsync(CancellationToken cancellationToken)
    {
        var deltas = recorder.Drain();
        if (deltas.Count == 0)
        {
            return;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ListingService>().SaveStatsAsync(deltas, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutting down: put the counts back for the final write in StopAsync (code review M4).
            recorder.Restore(deltas);
            throw;
        }
        catch (Exception ex)
        {
            recorder.Restore(deltas);
            LogFailed(ex, deltas.Count);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Writing {Count} listing-day counts failed; they are kept for the next try.")]
    private partial void LogFailed(Exception ex, int count);
}
