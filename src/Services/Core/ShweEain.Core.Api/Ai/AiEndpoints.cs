using System.Text.Json;
using ShweEain.Admin.Application;
using ShweEain.Ai.Application;
using ShweEain.Ai.Domain;
using ShweEain.Ai.Infrastructure;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Core.Api.Listings;
using ShweEain.Core.Api.Profile;
using ShweEain.Listing.Application;
using ShweEain.Location.Application;
using ShweEain.Profile.Application;
using ShweEain.Reference.Application;

namespace ShweEain.Core.Api.Ai;

/// <summary>The limits an administrator saved, else the configured ones. Read for each request: these are few.</summary>
internal sealed class PortalAiLimits(AdminService admin, AiOptions options) : IAiLimits
{
    public async Task<AiLimits> CurrentAsync(CancellationToken cancellationToken) =>
        await admin.CurrentAiSettingsAsync(cancellationToken).ConfigureAwait(false) is { Settings: { } saved }
            ? new AiLimits(saved.Enabled, saved.MonthlyBudgetUsd, saved.RequestsPerDay)
            : new AiLimits(options.Enabled, options.MonthlyBudgetUsd, options.RequestsPerDay);
}

/// <summary>AI texts are screened by the same rules as listing text.</summary>
internal sealed class AiTextScreen : IAiTextScreen
{
    public bool HasContactDetails(params string?[] texts) => ListingContentScreen.Scan(texts).Count > 0;
}

/// <summary>Account deletion (FR-ACC-05): the requests stay for the month's cost, without the person.</summary>
internal sealed class AiAccountClosure(IAiRequestRepository requests) : IAccountClosureParticipant
{
    public Task OnDeletionRequestedAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task OnAccountDeletingAsync(Guid userId, CancellationToken cancellationToken) => requests.ForgetAsync(userId, cancellationToken);
}

/// <summary>
/// AI help with a room ad's text (API_DESIGN §17, ADR-0027): <c>/ai/v1</c>, for members who may post. The caller sends the
/// ad as it is on the screen; the answer is a proposal and changes nothing by itself.
/// </summary>
internal static class AiEndpoints
{
    private const string Policy = "ai-text";
    private const int MaxBodyBytes = DraftDocuments.MaxBytes + 1024;

    public static WebApplicationBuilder AddAiHelp(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddAiModule();
        builder.Services.AddScoped<IAiLimits, PortalAiLimits>();
        builder.Services.AddSingleton<IAiTextScreen, AiTextScreen>();
        builder.Services.AddScoped<IAccountClosureParticipant, AiAccountClosure>();
        builder.Services.AddRateLimiter(limiter => limiter.AddPolicy(Policy, c =>
            DraftEndpoints.PerUser(c, "ai", c.RequestServices.GetRequiredService<AiOptions>().RequestsPerMinute, TimeSpan.FromMinutes(1))));
        return builder;
    }

    public static IEndpointRouteBuilder MapAiEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/ai/v1").WithTags("AI help").RequirePermission(Permissions.ListingManage);
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context).ConfigureAwait(false);
        });
        group.MapGet("/status", async (ICurrentUser user, AiTextService ai, CancellationToken ct) =>
            TypedResults.Ok(await ai.AvailabilityAsync(ProfileEndpoints.UserId(user), ct).ConfigureAwait(false))).WithName("GetAiStatus");
        group.MapPost("/listing-text", GenerateAsync).WithName("GenerateListingText").RequireRateLimiting(Policy);
        return app;
    }

    private static async Task<IResult> GenerateAsync(
        HttpRequest request, ICurrentUser user, AiTextService ai, LocationService locations, IReferenceData reference, IProfileRepository profiles, CancellationToken cancellationToken)
    {
        var (task, target, doc, errors) = await ReadAsync(request, cancellationToken).ConfigureAwait(false);
        if (doc is null)
        {
            return TypedResults.ValidationProblem(errors, title: "The request is not valid.", extensions: new Dictionary<string, object?> { ["code"] = "ai.validation_failed" });
        }

        var userId = ProfileEndpoints.UserId(user);
        var address = doc.PostalCode is null ? null : (await locations.LookupPostalCodeAsync(doc.CountryCode, doc.PostalCode, cancellationToken).ConfigureAwait(false)).Address;
        var text = task == AiTask.Write ? AdText.None : new AdText(Text(doc.Text?.TitleMy), Text(doc.Text?.TitleEn), Text(doc.Text?.DescriptionMy), Text(doc.Text?.DescriptionEn));
        if (task != AiTask.Write)
        {
            var name = (await profiles.FindAsync(userId, lockForUpdate: false, cancellationToken).ConfigureAwait(false))?.DisplayName;
            string[] own = [.. new[] { text.TitleMy, text.TitleEn, text.DescriptionMy, text.DescriptionEn }.OfType<string>()];
            if (own.Any(t => ListingFacts.HasAddress(t, address)) || (name is { Length: >= 3 } && own.Any(t => AdTextRules.Mentions(t, name))))
            {
                return ProfileEndpoints.Problem(StatusCodes.Status422UnprocessableEntity, "ai.contact_details", "Remove your name, block, street and postal code from the text first.");
            }
        }

        var amenities = task == AiTask.Write ? await reference.GetAmenitiesAsync(cancellationToken).ConfigureAwait(false) : new Dictionary<int, AmenityDto>();
        var job = new AdTextJob(
            task,
            task == AiTask.Write ? ListingFacts.From(doc, address?.NearbyStations is [var nearest, ..] ? nearest : null, amenities) : [],
            text,
            target,
            task == AiTask.Write ? ListingFacts.NotOffered(doc, amenities) : []);
        try
        {
            var result = await ai.GenerateAsync(userId, job, cancellationToken).ConfigureAwait(false);
            return TypedResults.Ok(new ListingTextResponse(result.Text.TitleMy, result.Text.TitleEn, result.Text.DescriptionMy, result.Text.DescriptionEn, result.RemainingToday));
        }
        catch (AiDomainException ex)
        {
            return ProfileEndpoints.Problem(ex.Code switch
            {
                "ai.daily_limit" => StatusCodes.Status429TooManyRequests,
                "ai.unavailable" or "ai.budget_used" or "ai.busy" => StatusCodes.Status503ServiceUnavailable,
                "ai.no_answer" or "ai.answer_unusable" => StatusCodes.Status502BadGateway,
                _ => StatusCodes.Status422UnprocessableEntity,
            }, ex.Code, ex.Message);
        }
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static async Task<(AiTask Task, AdLanguage? Target, DraftDocument? Document, Dictionary<string, string[]> Errors)> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        using var json = await JsonBody.ReadObjectAsync(request, MaxBodyBytes, errors, cancellationToken).ConfigureAwait(false);
        if (json is null)
        {
            return (default, null, null, errors);
        }

        AiTask? task = null;
        AdLanguage? target = null;
        string? data = null;
        foreach (var member in json.RootElement.EnumerateObject())
        {
            var value = member.Value.ValueKind == JsonValueKind.String ? member.Value.GetString() : null;
            switch (member.Name)
            {
                case "task" when EnumText.TryParse<AiTask>(value, out var t):
                    task = t;
                    break;
                case "target" when EnumText.TryParse<AdLanguage>(value, out var l):
                    target = l;
                    break;
                case "data" when member.Value.ValueKind == JsonValueKind.Object:
                    data = member.Value.GetRawText();
                    break;
                default:
                    errors[member.Name] = ["Unknown field or value: task is write, translate or improve; target is my or en; data is the ad."];
                    break;
            }
        }

        if (task is null || data is null || (task == AiTask.Translate) != (target is not null))
        {
            errors.TryAdd("task", ["task and data are required, and target for a translation only."]);
        }

        if (errors.Count > 0)
        {
            return (default, null, null, errors);
        }

        var doc = DraftDocuments.Parse(data!, DraftEndpoints.StoredPhotos, out var documentErrors);
        return (task!.Value, target, doc, documentErrors);
    }
}

/// <summary>Only the texts that were asked for.</summary>
internal sealed record ListingTextResponse(string? TitleMy, string? TitleEn, string? DescriptionMy, string? DescriptionEn, int RemainingToday);
