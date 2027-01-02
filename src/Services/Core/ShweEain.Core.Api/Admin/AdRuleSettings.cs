using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.Listing.Application;
using ShweEain.Wanted.Application;
using ShweEain.Wanted.Domain;

namespace ShweEain.Core.Api.Admin;

/// <summary>Configuration section <c>AdRules</c>.</summary>
public sealed class AdRuleOptions
{
    public const string SectionName = "AdRules";

    /// <summary>How often this instance looks for rules saved through another one.</summary>
    [Range(5, 3600)]
    public int RefreshSeconds { get; set; } = 60;
}

/// <summary>
/// The ad rules in force in this process (ADR-0023). Until an administrator saves some, they are the configured ones; after
/// that the saved rules replace the configured values. The Listing and Wanted modules keep reading their own options:
/// Core.Api hands them a copy with these rules, a fresh one for each request and each maintenance run.
/// </summary>
public sealed class AdRuleState(IOptions<ListingOptions> listing, IOptions<WantedOptions> wanted)
{
    private readonly Lock _gate = new();
    private volatile Snapshot _current = Snapshot.Of(0, Configured(listing.Value, wanted.Value), listing.Value, wanted.Value);

    /// <summary>The rules from the configuration.</summary>
    public AdRules Defaults { get; } = Configured(listing.Value, wanted.Value);

    /// <summary>Whether the saved rules were read at least once.</summary>
    public bool Loaded { get; private set; }

    public ListingOptions Listing => _current.Listing;

    public WantedOptions Wanted => _current.Wanted;

    /// <summary>Takes over the newest saved rules (null: none saved). An older version never replaces a newer one.</summary>
    public void Apply(AdRulesVersion? saved)
    {
        lock (_gate)
        {
            if (saved is not null && saved.Id > _current.Revision)
            {
                _current = Snapshot.Of(saved.Id, saved.Rules, listing.Value, wanted.Value);
            }

            Loaded = true;
        }
    }

    private static AdRules Configured(ListingOptions l, WantedOptions w) => new(
        l.ValidityDays,
        l.RepostCooldownHours,
        l.ExpiryReminderDays,
        l.ReviewMode switch { ListingReviewMode.All => AdReviewMode.All, ListingReviewMode.None => AdReviewMode.Off, _ => AdReviewMode.Flagged },
        l.ReviewFirstListing,
        l.MaxDrafts,
        l.MaxPhotos,
        w.ValidityDays,
        w.RepostCooldownHours,
        w.ReviewMode switch { WantedReviewMode.All => AdReviewMode.All, WantedReviewMode.None => AdReviewMode.Off, _ => AdReviewMode.Flagged },
        w.MaxOpenAds,
        l.DaysAfterMoveIn,
        l.MaxValidityDays,
        l.AvailabilityCheckDays,
        l.AvailabilityAnswerDays,
        w.DaysAfterMoveIn,
        w.MaxValidityDays);

    private sealed record Snapshot(long Revision, ListingOptions Listing, WantedOptions Wanted)
    {
        public static Snapshot Of(long revision, AdRules rules, ListingOptions listing, WantedOptions wanted) => new(
            revision,
            listing.With(o =>
            {
                o.ValidityDays = rules.ListingValidityDays;
                o.RepostCooldownHours = rules.ListingRepostHours;
                o.ExpiryReminderDays = rules.ListingReminderDays;
                o.ReviewMode = rules.ListingReview switch { AdReviewMode.All => ListingReviewMode.All, AdReviewMode.Off => ListingReviewMode.None, _ => ListingReviewMode.Flagged };
                o.ReviewFirstListing = rules.ListingReviewFirst;
                o.MaxDrafts = rules.ListingMaxDrafts;
                o.MaxPhotos = rules.ListingMaxPhotos;
                o.DaysAfterMoveIn = rules.ListingDaysAfterMoveIn;
                o.MaxValidityDays = rules.ListingMaxValidityDays;
                o.AvailabilityCheckDays = rules.ListingCheckDays;
                o.AvailabilityAnswerDays = rules.ListingAnswerDays;
            }),
            wanted.With(o =>
            {
                o.ValidityDays = rules.WantedValidityDays;
                o.RepostCooldownHours = rules.WantedRepostHours;
                o.ReviewMode = rules.WantedReview switch { AdReviewMode.All => WantedReviewMode.All, AdReviewMode.Off => WantedReviewMode.None, _ => WantedReviewMode.Flagged };
                o.MaxOpenAds = rules.WantedMaxOpenAds;
                o.DaysAfterMoveIn = rules.WantedDaysAfterMoveIn;
                o.MaxValidityDays = rules.WantedMaxValidityDays;
            }));
    }
}

/// <summary>Reads the saved rules at start and every <see cref="AdRuleOptions.RefreshSeconds"/>; until the first read succeeds, every few seconds.</summary>
internal sealed partial class AdRuleRefresher(IServiceScopeFactory scopes, AdRuleState state, IOptions<AdRuleOptions> options, TimeProvider clock, ILogger<AdRuleRefresher> logger) : BackgroundService
{
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    state.Apply(await scope.ServiceProvider.GetRequiredService<AdminService>().CurrentAdRulesAsync(stoppingToken).ConfigureAwait(false));
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    LogFailed(ex);
                }

                await Task.Delay(state.Loaded ? TimeSpan.FromSeconds(options.Value.RefreshSeconds) : FirstRetry, clock, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The saved ad rules could not be read; the last known ones stay in force until the next try.")]
    private partial void LogFailed(Exception ex);
}

/// <summary>Not ready before the saved rules were read: the configured ones could be laxer than what an administrator chose.</summary>
internal sealed class AdRuleHealthCheck(AdRuleState state) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(state.Loaded ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy());
}

internal static class AdRuleSettings
{
    /// <summary>Call after the Listing, Wanted and Admin modules are registered.</summary>
    public static WebApplicationBuilder AddAdRuleSettings(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<AdRuleOptions>().Bind(builder.Configuration.GetSection(AdRuleOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddSingleton<AdRuleState>();

        // Transient: singletons (counters, workers) may take the options too; they use only settings no administrator changes.
        builder.Services.Replace(ServiceDescriptor.Transient(sp => sp.GetRequiredService<AdRuleState>().Listing));
        builder.Services.Replace(ServiceDescriptor.Transient(sp => sp.GetRequiredService<AdRuleState>().Wanted));
        builder.Services.AddHostedService<AdRuleRefresher>();
        builder.Services.AddHealthChecks().AddCheck<AdRuleHealthCheck>("ad-rules", tags: [HealthCheckTags.Ready]);
        return builder;
    }
}
