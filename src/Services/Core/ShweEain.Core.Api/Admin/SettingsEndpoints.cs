using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.Ai.Application;
using ShweEain.BuildingBlocks.Hosting.Security;

namespace ShweEain.Core.Api.Admin;

/// <summary>The ad rules (ADR-0023) and AI help (ADR-0027) in the admin portal (API_DESIGN §16), for <c>admin</c> and <c>super_admin</c> only.</summary>
internal static class SettingsEndpoints
{
    public static IEndpointRouteBuilder MapSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapAdminGroup("/settings", "Settings").RequirePermission(Permissions.SettingsManage);
        group.MapGet("/ad-rules", async (AdminService admin, AdRuleState state, CancellationToken ct) =>
            TypedResults.Ok(AdRulesResponse.From(await admin.CurrentAdRulesAsync(ct).ConfigureAwait(false), state.Defaults))).WithName("GetAdRules");
        group.MapPost("/ad-rules", SaveAsync).WithName("SaveAdRules").WithMetadata(new RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        group.MapGet("/ai", GetAiAsync).WithName("GetAiSettings");
        group.MapPost("/ai", SaveAiAsync).WithName("SaveAiSettings").WithMetadata(new RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        return app;
    }

    private static async Task<IResult> GetAiAsync(AdminService admin, AiTextService ai, IAiTextProvider provider, AiOptions options, CancellationToken ct)
    {
        var saved = await admin.CurrentAiSettingsAsync(ct).ConfigureAwait(false);
        var s = saved?.Settings ?? Defaults(options);
        var usage = await ai.UsageThisMonthAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(new AiSettingsResponse(saved?.Id ?? 0, saved?.ChangedAt, saved?.ChangedBy, s.Enabled, s.MonthlyBudgetUsd, s.RequestsPerDay,
            new AiSettingsLimits(AiSettings.MonthlyBudget, AiSettings.DailyRequests),
            new AiServiceInfo(provider.IsConfigured, options.Provider == AiOptions.SampleProvider, options.Model),
            new AiMonthUsage(usage.Requests, Math.Ceiling(usage.CostMicros / 10_000m) / 100m)));
    }

    private static Task<IResult> SaveAiAsync(AiSettingsRequest body, ICurrentUser user, HttpContext http, AdminService admin, AiOptions options, CancellationToken ct) =>
        AdminEndpoints.HandleAsync(async () => body is { Revision: { } revision, Enabled: { } enabled, MonthlyBudgetUsd: { } budget, RequestsPerDay: { } daily }
            ? TypedResults.Ok(new AdRulesChangeResponse(await admin.SaveAiSettingsAsync(AdminEndpoints.Actor(user, http), Defaults(options), revision, new AiSettings(enabled, budget, daily), ct).ConfigureAwait(false)))
            : AdminEndpoints.Invalid("settings", "revision, enabled, monthlyBudgetUsd and requestsPerDay are required."));

    private static AiSettings Defaults(AiOptions o) => new(o.Enabled, o.MonthlyBudgetUsd, o.RequestsPerDay);

    private static Task<IResult> SaveAsync(AdRulesRequest body, ICurrentUser user, HttpContext http, AdminService admin, AdRuleState state, CancellationToken ct) =>
        AdminEndpoints.HandleAsync(async () =>
        {
            // A missing value is an error, never 0 or "no".
            if (body is not
                {
                    Revision: { } revision,
                    Listing: { ValidityDays: { } validity, RepostHours: { } repost, ReminderDays: { } reminder, ReviewFirstAd: { } first, MaxDrafts: { } drafts, MaxPhotos: { } photos,
                        DaysAfterMoveIn: { } after, MaxDays: { } most, CheckDays: { } check, AnswerDays: { } answer } l,
                    Wanted: { ValidityDays: { } wantedValidity, RepostHours: { } wantedRepost, MaxOpenAds: { } open, DaysAfterMoveIn: { } wantedAfter, MaxDays: { } wantedMost } w,
                }
                || AdminCodes.Parse<AdReviewMode>(l.Review ?? string.Empty) is not { } review || AdminCodes.Parse<AdReviewMode>(w.Review ?? string.Empty) is not { } wantedReview)
            {
                return AdminEndpoints.Invalid("rules", "revision and every rule are required; review is flagged or all.");
            }

            var rules = new AdRules(validity, repost, reminder, review, first, drafts, photos, wantedValidity, wantedRepost, wantedReview, open, after, most, check, answer, wantedAfter, wantedMost);
            var (saved, summary) = await admin.SaveAdRulesAsync(AdminEndpoints.Actor(user, http), state.Defaults, revision, rules, ct).ConfigureAwait(false);
            state.Apply(saved);
            return TypedResults.Ok(new AdRulesChangeResponse(summary));
        });
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ListingRules(int? ValidityDays, int? RepostHours, int? ReminderDays, string? Review, bool? ReviewFirstAd, int? MaxDrafts, int? MaxPhotos, int? DaysAfterMoveIn, int? MaxDays, int? CheckDays, int? AnswerDays);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WantedRules(int? ValidityDays, int? RepostHours, string? Review, int? MaxOpenAds, int? DaysAfterMoveIn, int? MaxDays);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record AdRulesRequest(long? Revision, ListingRules? Listing, WantedRules? Wanted);

/// <summary><c>Summary</c> is null when the saved values were already the current ones.</summary>
internal sealed record AdRulesChangeResponse(string? Summary);

internal sealed record AdRuleLimits(
    AdRuleLimit ValidityDays, AdRuleLimit RepostHours, AdRuleLimit ReminderDays, AdRuleLimit MaxDrafts, AdRuleLimit MaxPhotos, AdRuleLimit MaxOpenAds,
    AdRuleLimit DaysAfterMoveIn, AdRuleLimit MaxDays, AdRuleLimit CheckDays, AdRuleLimit AnswerDays);

/// <summary>Revision 0 with no change time: nobody saved rules yet, these are the server's configured ones.</summary>
internal sealed record AdRulesResponse(long Revision, DateTimeOffset? ChangedAt, Guid? ChangedBy, ListingRules Listing, WantedRules Wanted, AdRuleLimits Limits)
{
    public static AdRulesResponse From(AdRulesVersion? saved, AdRules defaults)
    {
        var r = saved?.Rules ?? defaults;
        return new AdRulesResponse(
            saved?.Id ?? 0,
            saved?.ChangedAt,
            saved?.ChangedBy,
            new ListingRules(r.ListingValidityDays, r.ListingRepostHours, r.ListingReminderDays, AdminCodes.Of(r.ListingReview), r.ListingReviewFirst, r.ListingMaxDrafts, r.ListingMaxPhotos,
                r.ListingDaysAfterMoveIn, r.ListingMaxValidityDays, r.ListingCheckDays, r.ListingAnswerDays),
            new WantedRules(r.WantedValidityDays, r.WantedRepostHours, AdminCodes.Of(r.WantedReview), r.WantedMaxOpenAds, r.WantedDaysAfterMoveIn, r.WantedMaxValidityDays),
            new AdRuleLimits(AdRules.ValidityDays, AdRules.RepostHours, AdRules.ReminderDays, AdRules.MaxDrafts, AdRules.MaxPhotos, AdRules.MaxOpenAds,
                AdRules.DaysAfterMoveIn, AdRules.MaxValidityDays, AdRules.CheckDays, AdRules.AnswerDays));
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record AiSettingsRequest(long? Revision, bool? Enabled, int? MonthlyBudgetUsd, int? RequestsPerDay);

internal sealed record AiSettingsLimits(AdRuleLimit MonthlyBudgetUsd, AdRuleLimit RequestsPerDay);

/// <summary><c>Configured</c>: the server has a key, or uses sample texts (<c>Sample</c>, development only).</summary>
internal sealed record AiServiceInfo(bool Configured, bool Sample, string Model);

/// <summary>This calendar month; the cost includes requests still running and is rounded up to a cent.</summary>
internal sealed record AiMonthUsage(int Requests, decimal CostUsd);

internal sealed record AiSettingsResponse(
    long Revision, DateTimeOffset? ChangedAt, Guid? ChangedBy, bool Enabled, int MonthlyBudgetUsd, int RequestsPerDay, AiSettingsLimits Limits, AiServiceInfo Service, AiMonthUsage ThisMonth);
