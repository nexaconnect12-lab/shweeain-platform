using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Moderation;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Messaging.Application;
using ShweEain.Messaging.Domain;
using ShweEain.Profile.Application;
using ShweEain.Profile.Domain;
using ShweEain.Profile.Infrastructure;

namespace ShweEain.Core.Api.Profile;

/// <summary>
/// The signed-in user's own profile (API_DESIGN.md §6, Phase 11): <c>/profile/v1/me</c>, blocks, account deletion and
/// "sign out of all devices". Every endpoint needs a valid access token with <c>profile.manage</c>; the user is always
/// the token's <c>sub</c>, never an ID from the request. Responses carry no account IDs.
/// </summary>
internal static class ProfileEndpoints
{
    /// <summary>A profile update is a few hundred bytes; anything far larger is refused before parsing.</summary>
    internal const int MaxBodyBytes = 16 * 1024;

    public static IEndpointRouteBuilder MapProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/profile/v1/me").WithTags("Profile").RequirePermission(Permissions.ProfileManage);
        group.MapGet("/", GetAsync).WithName("GetMyProfile");
        group.MapPatch("/", UpdateAsync).WithName("UpdateMyProfile").RequireRateLimiting(WritePolicy);
        group.MapGet("/terms", (ICurrentUser user, ProfileService profiles, CancellationToken ct) =>
            HandleAsync(async () => TypedResults.Ok(TermsResponse.From(await profiles.GetTermsAsync(UserId(user), ct).ConfigureAwait(false))))).WithName("GetMyTerms");
        group.MapPost("/terms", AcceptTermsAsync).WithName("AcceptTerms").RequireRateLimiting(WritePolicy);
        group.MapGet("/blocks", ListBlocksAsync).WithName("ListMyBlocks");
        group.MapPost("/blocks", BlockAsync).WithName("BlockAdvertiser").RequireRateLimiting(WritePolicy);
        group.MapDelete("/blocks/{blockId:guid}", UnblockAsync).WithName("Unblock").RequireRateLimiting(WritePolicy);
        group.MapPost("/deletion", RequestDeletionAsync).WithName("RequestAccountDeletion").RequireRateLimiting(SensitivePolicy).RequireRecentSignIn();
        group.MapDelete("/deletion", CancelDeletionAsync).WithName("CancelAccountDeletion").RequireRateLimiting(WritePolicy);
        group.MapPost("/sessions/revoke", RevokeSessionsAsync).WithName("SignOutEverywhere").RequireRateLimiting(SensitivePolicy);
        app.MapGet("/profile/v1/account-policy", (IOptions<ProfileOptions> profile, IOptions<RecentSignInOptions> recent) =>
            TypedResults.Ok(new AccountPolicyResponse(profile.Value.DeletionGraceDays, Math.Max(profile.Value.DeletionGraceDays, profile.Value.DeletionHoldMaxDays), recent.Value.MaxAgeMinutes)))
            .WithName("GetAccountPolicy").WithTags("Profile").RequirePermission(Permissions.ProfileManage);
        return app;
    }

    public const string ExportPolicy = "profile-export";
    public const string WritePolicy = "profile-write";
    public const string SensitivePolicy = "profile-sensitive";
    public const string CodePolicy = "profile-code";
    public const string DataLinkPolicy = "profile-data-link";
    public const string WhatsAppPolicy = "profile-whatsapp";

    /// <summary>
    /// Per-user limits (the token's subject; the client IP for requests without one, which the permission check then
    /// refuses): profile writes per minute and account-level actions (deletion, sign out everywhere) per hour.
    /// </summary>
    public static WebApplicationBuilder AddProfileRateLimits(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<ProfileRateLimitOptions>()
            .Bind(builder.Configuration.GetSection(ProfileRateLimitOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(WritePolicy, context => Window(context, "w", Limits(context).WritesPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(SensitivePolicy, context => Window(context, "s", Limits(context).SensitivePerHour, TimeSpan.FromHours(1)));
            limiter.AddPolicy(ExportPolicy, context => Window(context, "x", Limits(context).ExportsPerDay, TimeSpan.FromDays(1)));
            limiter.AddPolicy(DataLinkPolicy, context => Window(context, "l", Limits(context).DataLinkCallsPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(WhatsAppPolicy, context =>
            {
                var limits = Limits(context);
                return RateLimitPartition.Get($"wa:{ClientAddress.Key(context.Connection.RemoteIpAddress)}", _ => RateLimiter.CreateChained(
                    new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions { PermitLimit = limits.WhatsAppDeliveriesPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }),
                    new ConcurrencyLimiter(new ConcurrencyLimiterOptions { PermitLimit = limits.WhatsAppDeliveriesAtOnce, QueueLimit = 0 })));
            });
            limiter.AddPolicy(CodePolicy, context => Window(context, "c", Limits(context).CodeRequestsPerHour, TimeSpan.FromHours(1)));
        });
        return builder;
    }

    private static ProfileRateLimitOptions Limits(HttpContext context) => context.RequestServices.GetRequiredService<IOptions<ProfileRateLimitOptions>>().Value;

    private static RateLimitPartition<string> Window(HttpContext context, string policy, int permits, TimeSpan window)
    {
        var subject = context.User.FindFirst(KeycloakClaims.Subject)?.Value;
        var key = subject is not null ? $"{policy}:u:{subject}" : $"{policy}:ip:{ClientAddress.Key(context.Connection.RemoteIpAddress)}";
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window, QueueLimit = 0 });
    }

    private static Task<IResult> GetAsync(ICurrentUser user, ProfileService profiles, CancellationToken cancellationToken) =>
        HandleAsync(async () => TypedResults.Ok(ProfileResponse.From(await profiles.GetAsync(UserId(user), cancellationToken).ConfigureAwait(false))));

    private static async Task<IResult> UpdateAsync(HttpRequest request, ICurrentUser user, ProfileService profiles, TermsGate terms, OffensiveWords words, CancellationToken cancellationToken)
    {
        var (update, errors) = await ProfileUpdateReader.ReadAsync(request, cancellationToken).ConfigureAwait(false);
        if (update is null)
        {
            return TypedResults.ValidationProblem(errors, title: "The profile update is not valid.", extensions: new Dictionary<string, object?> { ["code"] = "profile.invalid_request" });
        }

        // The name is the only part others see; settings never need the terms.
        if (update is { SetDisplayName: true, DisplayName: not null } && !await terms.AcceptedAsync(UserId(user), cancellationToken).ConfigureAwait(false))
        {
            return TermsGate.Refusal();
        }

        if (update.SetDisplayName && words.IsOffensive(update.DisplayName))
        {
            return Problem(StatusCodes.Status400BadRequest, "profile.display_name_offensive", "The display name has a word that is not allowed.");
        }

        return await HandleAsync(async () => TypedResults.Ok(ProfileResponse.From(await profiles.UpdateAsync(UserId(user), update, cancellationToken).ConfigureAwait(false)))).ConfigureAwait(false);
    }

    /// <summary>Exactly <c>{ "version": n }</c>, the version the person was shown: 409 <c>profile.terms_outdated</c> for any other than the current.</summary>
    private static async Task<IResult> AcceptTermsAsync(HttpRequest request, ICurrentUser user, ProfileService profiles, CancellationToken cancellationToken)
    {
        var (body, errors) = await AdvertiserRequestReader.ReadAsync(request, AdvertiserRequestReader.Accept, cancellationToken).ConfigureAwait(false);
        if (body is null || AdvertiserRequestReader.RequiredInt(body, "version", errors) is not { } version)
        {
            return TypedResults.ValidationProblem(errors, title: "The request is not valid.", extensions: new Dictionary<string, object?> { ["code"] = "profile.invalid_request" });
        }

        return await HandleAsync(async () => TypedResults.Ok(TermsResponse.From(await profiles.AcceptTermsAsync(UserId(user), version, cancellationToken).ConfigureAwait(false)))).ConfigureAwait(false);
    }

    /// <summary>
    /// The caller's blocks, each with a conversation the two people had, so the caller can tell who it is: there are no
    /// names in TohEain. It shows only what the caller's own conversation list shows, never an account ID (T-35).
    /// </summary>
    private static Task<IResult> ListBlocksAsync(ICurrentUser user, ProfileService profiles, IProfileRepository repository, IMessagingRepository messaging, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            var blocks = await profiles.ListBlocksAsync(UserId(user), cancellationToken).ConfigureAwait(false);
            var others = (await repository.ListBlocksAsync(UserId(user), cancellationToken).ConfigureAwait(false)).ToDictionary(b => b.Id, b => b.BlockedUserId);
            var conversations = (await messaging.ListConversationsWithAsync(UserId(user), others.Values, cancellationToken).ConfigureAwait(false))
                .ToLookup(c => c.OtherThan(UserId(user)));
            return TypedResults.Ok(new BlockListResponse([.. blocks.Select(block =>
            {
                var had = others.TryGetValue(block.BlockId, out var other) ? conversations[other] : [];
                var conversation = had.FirstOrDefault(c => c.SubjectId == block.ListingId) ?? had.FirstOrDefault();
                return BlockResponse.From(block) with { Conversation = conversation is null ? null : BlockConversationResponse.From(conversation, UserId(user)) };
            })]));
        });

    private static async Task<IResult> BlockAsync(HttpContext http, ICurrentUser user, ProfileService profiles, CancellationToken cancellationToken)
    {
        var (listingId, errors) = await ProfileUpdateReader.ReadBlockAsync(http.Request, cancellationToken).ConfigureAwait(false);
        if (listingId is not { } id)
        {
            return TypedResults.ValidationProblem(errors, title: "The block request is not valid.", extensions: new Dictionary<string, object?> { ["code"] = "profile.invalid_request" });
        }

        return await HandleAsync(async () =>
        {
            var block = await profiles.BlockAdvertiserAsync(UserId(user), id, CorrelationId.Get(http), cancellationToken).ConfigureAwait(false);
            return TypedResults.Created($"/profile/v1/me/blocks/{block.BlockId}", BlockResponse.From(block));
        }).ConfigureAwait(false);
    }

    private static Task<IResult> UnblockAsync(Guid blockId, HttpContext http, ICurrentUser user, ProfileService profiles, CancellationToken cancellationToken) =>
        HandleAsync(async () => await profiles.UnblockAsync(UserId(user), blockId, CorrelationId.Get(http), cancellationToken).ConfigureAwait(false)
            ? TypedResults.NoContent()
            : Problem(StatusCodes.Status404NotFound, "profile.block_not_found", "Block not found."));

    private static Task<IResult> RequestDeletionAsync(ICurrentUser user, HttpContext http, ProfileService profiles, AdminService admin, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            var view = await profiles.RequestDeletionAsync(UserId(user), cancellationToken).ConfigureAwait(false);
            await AuditOwnAsync(admin, user, http, AuditActions.DeletionRequested, cancellationToken).ConfigureAwait(false);
            return TypedResults.Accepted("/profile/v1/me", ProfileResponse.From(view));
        });

    private static Task<IResult> CancelDeletionAsync(ICurrentUser user, HttpContext http, ProfileService profiles, AdminService admin, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            var view = await profiles.CancelDeletionAsync(UserId(user), cancellationToken).ConfigureAwait(false);
            await AuditOwnAsync(admin, user, http, AuditActions.DeletionCancelled, cancellationToken).ConfigureAwait(false);
            return TypedResults.Ok(ProfileResponse.From(view));
        });

    /// <summary>Account-level actions a member takes on their own account go to the audit log too (K-55, SECURITY_ARCHITECTURE §6).</summary>
    internal static async Task AuditOwnAsync(AdminService admin, ICurrentUser user, HttpContext http, string action, CancellationToken cancellationToken) =>
        await admin.AuditAsync(new AuditRecord(UserId(user), user.Roles, action, "account", UserId(user).ToString(), CorrelationId: CorrelationId.Get(http)), cancellationToken).ConfigureAwait(false);

    private static async Task<IResult> RevokeSessionsAsync(ICurrentUser user, HttpContext http, IIdentityProviderAdmin identity, AdminService admin, CancellationToken cancellationToken)
    {
        try
        {
            await identity.SignOutEverywhereAsync(UserId(user), cancellationToken).ConfigureAwait(false);
            await AuditOwnAsync(admin, user, http, AuditActions.SessionsRevoked, cancellationToken).ConfigureAwait(false);
            return TypedResults.NoContent();
        }
        catch (StaffAccountProtectedException)
        {
            return Problem(StatusCodes.Status409Conflict, "profile.staff_account", "Staff accounts are signed out by an administrator on the server.");
        }
        catch (Exception ex) when (ex is IdentityProviderException or HttpRequestException
                                   || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Keycloak refused, failed or timed out: the sessions may still be active, so the client must not report success.
            return Problem(StatusCodes.Status502BadGateway, "profile.identity_provider_unavailable", "Signing out everywhere failed; try again.");
        }
    }

    /// <summary>The policy already required a valid <c>sub</c>; a missing one here is a programming error.</summary>
    internal static Guid UserId(ICurrentUser user) => user.Id ?? throw new InvalidOperationException("Authenticated request without a user ID.");

    internal static async Task<IResult> HandleAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (ProfileDomainException ex)
        {
            return ex.Code switch
            {
                "profile.listing_not_found" or "profile.contact_not_found" or "profile.advertiser_required" => Problem(StatusCodes.Status404NotFound, ex.Code, ex.Message),
                "profile.account_deleted" => Problem(StatusCodes.Status410Gone, ex.Code, ex.Message),
                "profile.block_limit" or "profile.no_deletion_pending" or "profile.deletion_in_progress"
                    or "profile.contact_limit" or "profile.contact_exists" or "profile.contact_already_verified" or "profile.declarations_outdated" or "profile.terms_outdated"
                    => Problem(StatusCodes.Status409Conflict, ex.Code, ex.Message),
                "profile.code_cooldown" or "profile.code_limit" => Problem(StatusCodes.Status429TooManyRequests, ex.Code, ex.Message),
                _ => Problem(StatusCodes.Status400BadRequest, ex.Code, ex.Message),
            };
        }
        catch (ProfileConflictException)
        {
            return Problem(StatusCodes.Status409Conflict, "profile.concurrent_change", "The profile was changed at the same time; try again.");
        }
        catch (VerificationUnavailableException)
        {
            // No provider (D-09) or it failed: nothing was counted, the client may offer to try later.
            return Problem(StatusCodes.Status503ServiceUnavailable, "profile.verification_unavailable", "Codes cannot be sent at the moment; try again later.");
        }
    }

    internal static ProblemHttpResult Problem(int status, string code, string title) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });
}

/// <summary>
/// Reads a PATCH body strictly: only known members, each with the right JSON type; <c>displayName: null</c> clears the
/// name, an absent member leaves it unchanged. Unknown members are refused so a typo never looks like success.
/// </summary>
internal static class ProfileUpdateReader
{
    private static readonly HashSet<string> Members = new(StringComparer.Ordinal) { "displayName", "language", "appearance", "notifications", "marketingConsent" };
    private static readonly HashSet<string> NotificationMembers = new(StringComparer.Ordinal) { "savedSearchAlerts", "messages", "listingReminders" };

    /// <summary>
    /// Reads a JSON object body of at most <see cref="ProfileEndpoints.MaxBodyBytes"/>, in chunks: reading stops at
    /// the limit even without a Content-Length (chunked requests), so a large body is never buffered.
    /// </summary>
    public static async Task<JsonDocument?> ReadObjectAsync(HttpRequest request, Dictionary<string, string[]> errors, CancellationToken cancellationToken)
    {
        var tooLarge = $"The body may be at most {ProfileEndpoints.MaxBodyBytes} bytes.";
        if (request.ContentLength is > ProfileEndpoints.MaxBodyBytes)
        {
            errors["body"] = [tooLarge];
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > ProfileEndpoints.MaxBodyBytes)
            {
                errors["body"] = [tooLarge];
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(buffer.GetBuffer().AsMemory(0, (int)buffer.Length));
        }
        catch (JsonException)
        {
            errors["body"] = ["The body is not valid JSON."];
            return null;
        }

        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            doc.Dispose();
            errors["body"] = ["The body must be a JSON object."];
            return null;
        }

        return doc;
    }

    /// <summary>A block request: exactly <c>{ "listingId": "&lt;uuid&gt;" }</c>; other members are refused.</summary>
    public static async Task<(Guid? ListingId, Dictionary<string, string[]> Errors)> ReadBlockAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        using var doc = await ReadObjectAsync(request, errors, cancellationToken).ConfigureAwait(false);
        if (doc is null)
        {
            return (null, errors);
        }

        Guid? listingId = null;
        foreach (var member in doc.RootElement.EnumerateObject())
        {
            if (member.Name != "listingId")
            {
                errors[member.Name] = ["Unknown field."];
            }
            else if (member.Value.ValueKind == JsonValueKind.String && member.Value.TryGetGuid(out var id) && id != Guid.Empty)
            {
                listingId = id;
            }
            else
            {
                errors["listingId"] = ["Must be a listing ID."];
            }
        }

        if (listingId is null && !errors.ContainsKey("listingId"))
        {
            errors["listingId"] = ["A listing ID is required."];
        }

        return errors.Count > 0 ? (null, errors) : (listingId, errors);
    }

    public static async Task<(ProfileUpdate? Update, Dictionary<string, string[]> Errors)> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var doc = await ReadObjectAsync(request, errors, cancellationToken).ConfigureAwait(false);
        if (doc is null)
        {
            return (null, errors);
        }

        using (doc)
        {
            var root = doc.RootElement;

            bool setName = false;
            string? name = null;
            Language? language = null;
            Appearance? appearance = null;
            NotificationPatch? notifications = null;
            bool? marketing = null;
            foreach (var member in root.EnumerateObject())
            {
                var value = member.Value;
                switch (member.Name)
                {
                    case "displayName" when value.ValueKind is JsonValueKind.String or JsonValueKind.Null:
                        (setName, name) = (true, value.ValueKind == JsonValueKind.Null ? null : value.GetString());
                        break;
                    case "language" when value.ValueKind == JsonValueKind.String && EnumText.TryParse<Language>(value.GetString(), out var l):
                        language = l;
                        break;
                    case "appearance" when value.ValueKind == JsonValueKind.String && EnumText.TryParse<Appearance>(value.GetString(), out var a):
                        appearance = a;
                        break;
                    case "marketingConsent" when value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                        marketing = value.GetBoolean();
                        break;
                    case "notifications" when value.ValueKind == JsonValueKind.Object:
                        notifications = ReadNotifications(value, errors);
                        break;
                    case var known when Members.Contains(known):
                        errors[known] = [known switch
                        {
                            "language" => "Must be \"my\" or \"en\".",
                            "appearance" => "Must be \"system\", \"light\" or \"dark\".",
                            "displayName" => "Must be a string or null.",
                            "marketingConsent" => "Must be true or false.",
                            _ => "Must be an object.",
                        }];
                        break;
                    default:
                        errors[member.Name] = ["Unknown field."];
                        break;
                }
            }

            return errors.Count > 0 ? (null, errors) : (new ProfileUpdate(setName, name, language, appearance, notifications, marketing), errors);
        }
    }

    private static NotificationPatch? ReadNotifications(JsonElement value, Dictionary<string, string[]> errors)
    {
        bool? saved = null, messages = null, reminders = null;
        foreach (var member in value.EnumerateObject())
        {
            if (!NotificationMembers.Contains(member.Name))
            {
                errors["notifications." + member.Name] = ["Unknown field."];
                continue;
            }

            if (member.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                errors["notifications." + member.Name] = ["Must be true or false."];
                continue;
            }

            var flag = member.Value.GetBoolean();
            switch (member.Name)
            {
                case "savedSearchAlerts": saved = flag; break;
                case "messages": messages = flag; break;
                default: reminders = flag; break;
            }
        }

        return new NotificationPatch(saved, messages, reminders);
    }
}

internal sealed record NotificationsResponse(bool SavedSearchAlerts, bool Messages, bool ListingReminders);

/// <summary>listingsHidden false: hiding the user's listings failed and is retried automatically (or by repeating the request).</summary>
internal sealed record DeletionResponse(DateTimeOffset RequestedAt, DateTimeOffset ScheduledFor, bool ListingsHidden);

/// <summary>The caller's own profile. No account ID, e-mail or role is included.</summary>
internal sealed record ProfileResponse(
    string? DisplayName,
    string Language,
    string Appearance,
    NotificationsResponse Notifications,
    bool MarketingConsent,
    DateTimeOffset? MarketingConsentAt,
    DeletionResponse? Deletion,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static ProfileResponse From(ProfileView view) => new(
        view.DisplayName,
        EnumText.ToText(view.Language),
        EnumText.ToText(view.Appearance),
        new NotificationsResponse(view.Notifications.SavedSearchAlerts, view.Notifications.Messages, view.Notifications.ListingReminders),
        view.MarketingConsentAt is not null,
        view.MarketingConsentAt,
        view.Deletion is { } d ? new DeletionResponse(d.RequestedAt, d.ScheduledFor, d.ListingsHidden) : null,
        view.CreatedAt,
        view.UpdatedAt);
}

internal sealed record BlockResponse(Guid BlockId, Guid? ListingId, DateTimeOffset CreatedAt)
{
    /// <summary>In the list only: the conversation about the blocked listing, else the latest one; null when none is left.</summary>
    public BlockConversationResponse? Conversation { get; init; }

    public static BlockResponse From(BlockView view) => new(view.BlockId, view.ListingId, view.CreatedAt);
}

internal sealed record BlockConversationResponse(Guid Id, string Role, string SubjectKind, string? TitleEn, string? TitleMy)
{
    public static BlockConversationResponse From(Conversation conversation, Guid userId) => new(
        conversation.Id,
        conversation.StarterId == userId ? "starter" : "owner",
        EnumText.ToText(conversation.SubjectKind),
        conversation.TitleEn,
        conversation.TitleMy);
}

internal sealed record BlockListResponse(IReadOnlyList<BlockResponse> Items);

/// <summary>Per-user rate limits of the profile API (section <c>ProfileRateLimits</c>).</summary>
internal sealed record AccountPolicyResponse(int DeletionGraceDays, int DeletionMaxDays, int RecentSignInMinutes);

public sealed class ProfileRateLimitOptions
{
    public const string SectionName = "ProfileRateLimits";

    /// <summary>Profile updates, blocks and unblocks per user and minute.</summary>
    [Range(1, 10_000)] public int WritesPerMinute { get; set; } = 30;

    /// <summary>Deletion requests, cancellations and "sign out everywhere" per user and hour (each can call Keycloak or touch every listing).</summary>
    [Range(1, 1_000)] public int SensitivePerHour { get; set; } = 10;

    /// <summary>Verification code requests and code checks per user and hour (on top of the per-contact limits).</summary>
    [Range(1, 1_000)] public int CodeRequestsPerHour { get; set; } = 30;

    /// <summary>Data exports per user and day (each reads every module and all photos).</summary>
    [Range(1, 100)] public int ExportsPerDay { get; set; } = 5;

    /// <summary>Calls with a data link per address and minute. The website calls for everybody, so this is one limit for all its visitors.</summary>
    [Range(1, 10_000)] public int DataLinkCallsPerMinute { get; set; } = 60;

    /// <summary>
    /// Deliveries to the WhatsApp address per sender address. A delivery can have 3 MB and is read before its signature
    /// can be checked (T-116). Meta repeats a refused one later, so a busy minute loses nothing.
    /// </summary>
    [Range(1, 100_000)] public int WhatsAppDeliveriesPerMinute { get; set; } = 300;

    [Range(1, 1_000)] public int WhatsAppDeliveriesAtOnce { get; set; } = 10;
}

/// <summary>The terms of use on this server (requiredVersion 0: none) and what the caller accepted.</summary>
internal sealed record TermsResponse(int RequiredVersion, int? AcceptedVersion, DateTimeOffset? AcceptedAt)
{
    public static TermsResponse From(TermsView view) => new(view.RequiredVersion, view.AcceptedVersion, view.AcceptedAt);
}
