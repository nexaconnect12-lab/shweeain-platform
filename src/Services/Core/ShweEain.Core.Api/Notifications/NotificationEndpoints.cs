using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Core.Api.Listings;
using ShweEain.Core.Api.Profile;
using ShweEain.Notification.Application;
using ShweEain.Notification.Domain;

namespace ShweEain.Core.Api.Notifications;

/// <summary>
/// The in-app inbox, push preferences and push devices (API_DESIGN.md §13, Phase 16, ADR-0016). Signed-in users only
/// (<c>alerts.use</c>); every response is private (<c>no-store</c>).
/// </summary>
internal static class NotificationEndpoints
{
    public const string ReadPolicy = "notification-read";
    public const string WritePolicy = "notification-write";

    private const long MaxBodyBytes = 16 * 1024;
    private static readonly JsonSerializerOptions StrictJson = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static WebApplicationBuilder AddNotificationRateLimits(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.AddPolicy(ReadPolicy, c => DraftEndpoints.PerUser(c, "nr", c.RequestServices.GetRequiredService<NotificationOptions>().ReadsPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(WritePolicy, c => DraftEndpoints.PerUser(c, "nw", c.RequestServices.GetRequiredService<NotificationOptions>().WritesPerMinute, TimeSpan.FromMinutes(1)));
        });
        return builder;
    }

    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/notifications/v1").WithTags("Notifications").RequirePermission(Permissions.AlertsUse);
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context).ConfigureAwait(false);
        });
        group.MapGet("/inbox", InboxAsync).WithName("GetNotificationInbox").RequireRateLimiting(ReadPolicy);
        group.MapGet("/inbox/unread-count", async (ICurrentUser user, NotificationService s, CancellationToken ct) =>
            TypedResults.Ok(new UnreadCountResponse(await s.UnreadCountAsync(ProfileEndpoints.UserId(user), ct).ConfigureAwait(false))))
            .WithName("GetNotificationUnreadCount").RequireRateLimiting(ReadPolicy);
        group.MapPost("/inbox/{id:guid}/read", async Task<Results<NoContent, ProblemHttpResult>> (Guid id, ICurrentUser user, NotificationService s, CancellationToken ct) =>
            await s.MarkReadAsync(ProfileEndpoints.UserId(user), id, ct).ConfigureAwait(false)
                ? TypedResults.NoContent()
                : ProfileEndpoints.Problem(StatusCodes.Status404NotFound, "notification.not_found", "Notification not found."))
            .WithName("MarkNotificationRead").RequireRateLimiting(WritePolicy);
        group.MapPost("/inbox/read-all", async (ICurrentUser user, NotificationService s, CancellationToken ct) =>
        {
            await s.MarkAllReadAsync(ProfileEndpoints.UserId(user), ct).ConfigureAwait(false);
            return TypedResults.NoContent();
        }).WithName("MarkAllNotificationsRead").RequireRateLimiting(WritePolicy);
        group.MapGet("/preferences", async (ICurrentUser user, NotificationService s, CancellationToken ct) =>
            TypedResults.Ok(PreferenceResponse.From(await s.PreferencesAsync(ProfileEndpoints.UserId(user), ct).ConfigureAwait(false))))
            .WithName("GetNotificationPreferences").RequireRateLimiting(ReadPolicy);
        group.MapPut("/preferences", PreferencesAsync).WithName("ChangeNotificationPreferences").RequireRateLimiting(WritePolicy)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapPut("/devices", RegisterAsync).WithName("RegisterPushDevice").RequireRateLimiting(WritePolicy)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapPost("/devices/unregister", UnregisterAsync).WithName("UnregisterPushDevice").RequireRateLimiting(WritePolicy)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        return app;
    }

    private static async Task<IResult> InboxAsync(string? cursor, ICurrentUser user, NotificationService notifications, CancellationToken cancellationToken)
    {
        try
        {
            var page = await notifications.InboxAsync(ProfileEndpoints.UserId(user), cursor, cancellationToken).ConfigureAwait(false);
            return TypedResults.Ok(new InboxResponse([.. page.Items.Select(NotificationResponse.From)], page.NextCursor, page.UnreadCount));
        }
        catch (NotificationException e)
        {
            return Invalid(e.Code, "cursor", e.Message);
        }
    }

    private static async Task<IResult> PreferencesAsync(HttpRequest http, ICurrentUser user, NotificationService notifications, CancellationToken cancellationToken)
    {
        var (body, problem) = await ReadAsync<PreferenceBody>(http, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        var preference = await notifications.ChangePreferencesAsync(ProfileEndpoints.UserId(user), body!.PushEnabled, body.SavedSearchAlerts, body.WantedAlerts, body.ExpiryReminders, body.Messages, body.MessageText, cancellationToken).ConfigureAwait(false);
        return TypedResults.Ok(PreferenceResponse.From(preference));
    }

    private static async Task<IResult> RegisterAsync(HttpRequest http, ICurrentUser user, NotificationService notifications, CancellationToken cancellationToken)
    {
        var (body, problem) = await ReadAsync<DeviceBody>(http, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        if (!EnumText.TryParse<DevicePlatform>(body!.Platform, out var platform))
        {
            return Invalid("notification.validation_failed", "platform", "android or ios.");
        }

        if (!EnumText.TryParse<NotificationLanguage>(body.Language, out var language))
        {
            return Invalid("notification.validation_failed", "language", "my or en.");
        }

        try
        {
            await notifications.RegisterDeviceAsync(ProfileEndpoints.UserId(user), body.Token ?? string.Empty, platform, language, cancellationToken).ConfigureAwait(false);
            return TypedResults.NoContent();
        }
        catch (NotificationException e) when (e.Code == "notification.account_closing")
        {
            return ProfileEndpoints.Problem(StatusCodes.Status409Conflict, e.Code, e.Message);
        }
        catch (NotificationException e)
        {
            return Invalid(e.Code, "token", e.Message);
        }
    }

    private static async Task<IResult> UnregisterAsync(HttpRequest http, ICurrentUser user, NotificationService notifications, CancellationToken cancellationToken)
    {
        var (body, problem) = await ReadAsync<TokenBody>(http, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        if (string.IsNullOrEmpty(body!.Token))
        {
            return Invalid("notification.validation_failed", "token", "The push token.");
        }

        await notifications.UnregisterDeviceAsync(ProfileEndpoints.UserId(user), body.Token, cancellationToken).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    /// <summary>A small JSON object, read strictly (unknown fields refused), like the other write endpoints.</summary>
    private static async Task<(T? Body, IResult? Problem)> ReadAsync<T>(HttpRequest request, CancellationToken cancellationToken)
        where T : class
    {
        if (request.ContentLength > MaxBodyBytes)
        {
            return (null, Invalid("notification.validation_failed", "body", $"The body may be at most {MaxBodyBytes} bytes."));
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                return (null, Invalid("notification.validation_failed", "body", $"The body may be at most {MaxBodyBytes} bytes."));
            }

            buffer.Write(chunk, 0, read);
        }

        try
        {
            return buffer.Length > 0 && JsonSerializer.Deserialize<T>(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), StrictJson) is { } body
                ? (body, null)
                : (null, Invalid("notification.validation_failed", "body", "A JSON object is required."));
        }
        catch (JsonException e)
        {
            var field = string.IsNullOrEmpty(e.Path) || e.Path == "$" ? "body" : e.Path.TrimStart('$', '.');
            return (null, Invalid("notification.validation_failed", field, "An unknown field, a value of the wrong type, or JSON that is not valid."));
        }
    }

    private static ValidationProblem Invalid(string code, string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] }, title: "The request is not valid.",
            extensions: new Dictionary<string, object?> { ["code"] = code });

    private sealed record PreferenceBody(bool? PushEnabled, bool? SavedSearchAlerts, bool? WantedAlerts, bool? ExpiryReminders, bool? Messages, bool? MessageText);

    private sealed record DeviceBody(string? Token, string? Platform, string? Language);

    private sealed record TokenBody(string? Token);
}

internal sealed record UnreadCountResponse(int Count);

internal sealed record InboxResponse(IReadOnlyList<NotificationResponse> Items, string? NextCursor, int UnreadCount);

/// <summary>An inbox item. <c>data</c> holds IDs and names for the app to render in the reader's language.</summary>
internal sealed record NotificationResponse(Guid Id, string Kind, JsonElement Data, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt)
{
    public static NotificationResponse From(InboxNotification n)
    {
        using var data = JsonDocument.Parse(n.Data);
        return new(n.Id, NotificationTexts.Of(n.Kind), data.RootElement.Clone(), n.CreatedAt, n.ReadAt);
    }
}

internal sealed record PreferenceResponse(bool PushEnabled, bool SavedSearchAlerts, bool WantedAlerts, bool ExpiryReminders, bool Messages, bool MessageText)
{
    public static PreferenceResponse From(NotificationPreference p) => new(p.PushEnabled, p.SavedSearchAlerts, p.WantedAlerts, p.ExpiryReminders, p.Messages, p.MessageText);
}
