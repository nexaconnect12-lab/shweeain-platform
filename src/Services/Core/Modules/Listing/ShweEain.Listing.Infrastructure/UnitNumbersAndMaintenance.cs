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
/// Expires listings whose validity has ended (INV-05) and deletes stale wizard drafts, every
/// <c>Listing:MaintenanceIntervalMinutes</c>. Several instances may run: expiry takes each listing in its own transaction
/// and skips ones changed meanwhile, and draft deletion is idempotent.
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
                var drafts = await listings.PurgeStaleDraftsAsync(stoppingToken).ConfigureAwait(false);
                if (expired + drafts > 0)
                {
                    LogRun(expired, drafts);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogFailed(ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Listing maintenance: {Expired} listings expired, {Drafts} stale drafts deleted.")]
    private partial void LogRun(int expired, int drafts);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Listing maintenance failed; it runs again at the next interval.")]
    private partial void LogFailed(Exception ex);
}
