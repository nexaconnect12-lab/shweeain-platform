using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Hosting.Security;

namespace ShweEain.Core.Api.Admin;

/// <summary>The ad rules in the admin portal (ADR-0023, API_DESIGN §16), for <c>admin</c> and <c>super_admin</c> only.</summary>
internal static class SettingsEndpoints
{
    public static IEndpointRouteBuilder MapSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapAdminGroup("/settings", "Settings").RequirePermission(Permissions.SettingsManage);
        group.MapGet("/ad-rules", async (AdminService admin, AdRuleState state, CancellationToken ct) =>
            TypedResults.Ok(AdRulesResponse.From(await admin.CurrentAdRulesAsync(ct).ConfigureAwait(false), state.Defaults))).WithName("GetAdRules");
        group.MapPost("/ad-rules", SaveAsync).WithName("SaveAdRules").WithMetadata(new RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        return app;
    }

    private static Task<IResult> SaveAsync(AdRulesRequest body, ICurrentUser user, HttpContext http, AdminService admin, AdRuleState state, CancellationToken ct) =>
        AdminEndpoints.HandleAsync(async () =>
        {
            // A missing value is an error, never 0 or "no".
            if (body is not
                {
                    Revision: { } revision,
                    Listing: { ValidityDays: { } validity, RepostHours: { } repost, ReminderDays: { } reminder, ReviewFirstAd: { } first, MaxDrafts: { } drafts, MaxPhotos: { } photos } l,
                    Wanted: { ValidityDays: { } wantedValidity, RepostHours: { } wantedRepost, MaxOpenAds: { } open } w,
                }
                || AdminCodes.Parse<AdReviewMode>(l.Review ?? string.Empty) is not { } review || AdminCodes.Parse<AdReviewMode>(w.Review ?? string.Empty) is not { } wantedReview)
            {
                return AdminEndpoints.Invalid("rules", "revision and every rule are required; review is flagged or all.");
            }

            var rules = new AdRules(validity, repost, reminder, review, first, drafts, photos, wantedValidity, wantedRepost, wantedReview, open);
            var (saved, summary) = await admin.SaveAdRulesAsync(AdminEndpoints.Actor(user, http), state.Defaults, revision, rules, ct).ConfigureAwait(false);
            state.Apply(saved);
            return TypedResults.Ok(new AdRulesChangeResponse(summary));
        });
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ListingRules(int? ValidityDays, int? RepostHours, int? ReminderDays, string? Review, bool? ReviewFirstAd, int? MaxDrafts, int? MaxPhotos);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WantedRules(int? ValidityDays, int? RepostHours, string? Review, int? MaxOpenAds);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record AdRulesRequest(long? Revision, ListingRules? Listing, WantedRules? Wanted);

/// <summary><c>Summary</c> is null when the saved values were already the current ones.</summary>
internal sealed record AdRulesChangeResponse(string? Summary);

internal sealed record AdRuleLimits(AdRuleLimit ValidityDays, AdRuleLimit RepostHours, AdRuleLimit ReminderDays, AdRuleLimit MaxDrafts, AdRuleLimit MaxPhotos, AdRuleLimit MaxOpenAds);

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
            new ListingRules(r.ListingValidityDays, r.ListingRepostHours, r.ListingReminderDays, AdminCodes.Of(r.ListingReview), r.ListingReviewFirst, r.ListingMaxDrafts, r.ListingMaxPhotos),
            new WantedRules(r.WantedValidityDays, r.WantedRepostHours, AdminCodes.Of(r.WantedReview), r.WantedMaxOpenAds),
            new AdRuleLimits(AdRules.ValidityDays, AdRules.RepostHours, AdRules.ReminderDays, AdRules.MaxDrafts, AdRules.MaxPhotos, AdRules.MaxOpenAds));
    }
}
