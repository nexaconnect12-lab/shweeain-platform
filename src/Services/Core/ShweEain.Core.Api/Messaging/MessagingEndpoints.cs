using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Core.Api.Listings;
using ShweEain.Core.Api.Profile;
using ShweEain.Messaging.Application;
using ShweEain.Messaging.Domain;

namespace ShweEain.Core.Api.Messaging;

/// <summary>
/// Conversations, reports and contact reveals (API_DESIGN.md §15, Phase 17, ADR-0017). Signed-in users only
/// (<c>messaging.use</c>); every response is private (<c>no-store</c>). Message text and contact values are never logged.
/// </summary>
internal static class MessagingEndpoints
{
    public const string ReadPolicy = "messaging-read";
    public const string SendPolicy = "messaging-send";
    public const string WritePolicy = "messaging-write";
    public const string RevealPolicy = "messaging-reveal";
    public const string ConnectPolicy = "messaging-connect";

    private const long MaxBodyBytes = 32 * 1024;
    private static readonly JsonSerializerOptions StrictJson = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static WebApplicationBuilder AddMessagingRateLimits(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.AddPolicy(ReadPolicy, c => DraftEndpoints.PerUser(c, "mr", Options(c).ReadsPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(SendPolicy, c => DraftEndpoints.PerUser(c, "ms", Options(c).MessagesPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(WritePolicy, c => DraftEndpoints.PerUser(c, "mw", Options(c).WritesPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(RevealPolicy, c => DraftEndpoints.PerUser(c, "mc", Options(c).RevealsPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(ConnectPolicy, c => DraftEndpoints.PerUser(c, "mh", Options(c).HubConnectsPerMinute, TimeSpan.FromMinutes(1)));
        });
        return builder;
    }

    public static IEndpointRouteBuilder MapMessagingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/messaging/v1").WithTags("Messaging").RequirePermission(Permissions.MessagingUse);
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context).ConfigureAwait(false);
        });
        group.MapGet("/conversations", ListAsync).WithName("ListConversations").RequireRateLimiting(ReadPolicy);
        group.MapGet("/unread-count", async (ICurrentUser user, MessagingService s, CancellationToken ct) =>
            TypedResults.Ok(new MessagingUnreadResponse(await s.UnreadTotalAsync(ProfileEndpoints.UserId(user), ct).ConfigureAwait(false))))
            .WithName("GetMessagingUnreadCount").RequireRateLimiting(ReadPolicy);
        group.MapPost("/conversations", StartAsync).WithName("StartConversation").RequireTerms().RequireRateLimiting(SendPolicy)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapGet("/conversations/about", AboutAsync).WithName("FindConversation").RequireRateLimiting(ReadPolicy);
        group.MapGet("/conversations/{id:guid}/messages", MessagesAsync).WithName("ListMessages").RequireRateLimiting(ReadPolicy);
        group.MapPost("/conversations/{id:guid}/messages", SendAsync).WithName("SendMessage").RequireTerms().RequireRateLimiting(SendPolicy)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapPut("/conversations/{id:guid}/messages/{messageId:guid}", EditAsync).WithName("EditMessage").RequireTerms().RequireRateLimiting(SendPolicy)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapDelete("/conversations/{id:guid}/messages/{messageId:guid}", (Guid id, Guid messageId, ICurrentUser user, MessagingService s, CancellationToken ct) =>
            HandleAsync(async () =>
            {
                await s.DeleteMessageAsync(ProfileEndpoints.UserId(user), id, messageId, ct).ConfigureAwait(false);
                return TypedResults.NoContent();
            }))
            .WithName("DeleteMessage").RequireRateLimiting(WritePolicy);
        group.MapPut("/conversations/{id:guid}/messages/{messageId:guid}/reaction", ReactAsync).WithName("ReactToMessage").RequireTerms().RequireRateLimiting(WritePolicy)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapPost("/conversations/{id:guid}/messages/{messageId:guid}/hide", (Guid id, Guid messageId, ICurrentUser user, MessagingService s, CancellationToken ct) =>
            HandleAsync(async () =>
            {
                await s.HideMessageAsync(ProfileEndpoints.UserId(user), id, messageId, ct).ConfigureAwait(false);
                return TypedResults.NoContent();
            }))
            .WithName("HideMessage").RequireRateLimiting(WritePolicy);
        foreach (var on in new[] { true, false })
        {
            string[] method = [on ? HttpMethods.Put : HttpMethods.Delete];
            group.MapMethods("/conversations/{id:guid}/messages/{messageId:guid}/star", method, (Guid id, Guid messageId, ICurrentUser user, MessagingService s, CancellationToken ct) =>
                HandleAsync(async () =>
                {
                    await s.StarAsync(ProfileEndpoints.UserId(user), id, messageId, on, ct).ConfigureAwait(false);
                    return TypedResults.NoContent();
                }))
                .WithName(on ? "StarMessage" : "UnstarMessage").RequireRateLimiting(WritePolicy);
            group.MapMethods("/conversations/{id:guid}/pin", method, (Guid id, ICurrentUser user, MessagingService s, CancellationToken ct) =>
                HandleAsync(async () =>
                {
                    await s.PinAsync(ProfileEndpoints.UserId(user), id, on, ct).ConfigureAwait(false);
                    return TypedResults.NoContent();
                }))
                .WithName(on ? "PinConversation" : "UnpinConversation").RequireRateLimiting(WritePolicy);
        }

        group.MapGet("/starred", (string? cursor, ICurrentUser user, MessagingService s, CancellationToken ct) =>
            HandleAsync(async () =>
            {
                var page = await s.StarredAsync(ProfileEndpoints.UserId(user), cursor, ct).ConfigureAwait(false);
                return TypedResults.Ok(new StarredListResponse([.. page.Items.Select(StarredResponse.From)], page.NextCursor));
            }))
            .WithName("ListStarredMessages").RequireRateLimiting(ReadPolicy);
        group.MapPost("/conversations/{id:guid}/read", MarkReadAsync).WithName("MarkConversationRead").RequireRateLimiting(WritePolicy)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapPost("/conversations/{id:guid}/hide", async Task<Results<NoContent, ProblemHttpResult>> (Guid id, ICurrentUser user, MessagingService s, CancellationToken ct) =>
            await s.HideAsync(ProfileEndpoints.UserId(user), id, ct).ConfigureAwait(false) ? TypedResults.NoContent() : NotFound())
            .WithName("HideConversation").RequireRateLimiting(WritePolicy);
        group.MapPost("/conversations/{id:guid}/block", (Guid id, ICurrentUser user, MessagingService s, CancellationToken ct) =>
            HandleAsync(async () => await s.BlockAsync(ProfileEndpoints.UserId(user), id, ct).ConfigureAwait(false) ? TypedResults.NoContent() : NotFound()))
            .WithName("BlockConversationParticipant").RequireRateLimiting(WritePolicy);
        group.MapPost("/conversations/{id:guid}/report", ReportAsync).WithName("ReportConversation").RequireRateLimiting(WritePolicy)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapPost("/listings/{listingId:guid}/contact", RevealAsync).WithName("RevealListingContact").RequireRateLimiting(RevealPolicy);
        return app;
    }

    private static MessagingOptions Options(HttpContext context) => context.RequestServices.GetRequiredService<MessagingOptions>();

    private static Task<IResult> ListAsync(string? cursor, ICurrentUser user, MessagingService messaging, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            var page = await messaging.ListAsync(ProfileEndpoints.UserId(user), cursor, cancellationToken).ConfigureAwait(false);
            return TypedResults.Ok(new ConversationListResponse([.. page.Items.Select(ConversationResponse.From)], page.NextCursor));
        });

    private static async Task<IResult> StartAsync(HttpRequest http, ICurrentUser user, MessagingService messaging, CancellationToken cancellationToken)
    {
        var (body, problem) = await ReadAsync<StartBody>(http, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        if (!EnumText.TryParse<SubjectKind>(body!.SubjectKind, out var kind))
        {
            return Invalid("messaging.validation_failed", "subjectKind", "listing or wanted_request.");
        }

        if (body.SubjectId is not { } subjectId || subjectId == Guid.Empty)
        {
            return Invalid("messaging.validation_failed", "subjectId", "The listing or request ID.");
        }

        return await HandleAsync(async () =>
        {
            var started = await messaging.StartAsync(ProfileEndpoints.UserId(user), user.EmailVerified, kind, subjectId, body.Body, cancellationToken).ConfigureAwait(false);
            var response = new StartResponse(ConversationResponse.From(started.Conversation), MessageResponse.From(started.Message));
            return started.Created
                ? TypedResults.Created($"/messaging/v1/conversations/{started.Conversation.Id}/messages", response)
                : TypedResults.Ok(response);
        }).ConfigureAwait(false);
    }

    /// <summary>Lets the app open the conversation the caller already has about an ad instead of an empty page.</summary>
    private static async Task<IResult> AboutAsync(string? subjectKind, Guid? subjectId, ICurrentUser user, MessagingService messaging, CancellationToken cancellationToken)
    {
        if (!EnumText.TryParse<SubjectKind>(subjectKind, out var kind))
        {
            return Invalid("messaging.validation_failed", "subjectKind", "listing or wanted_request.");
        }

        if (subjectId is not { } id || id == Guid.Empty)
        {
            return Invalid("messaging.validation_failed", "subjectId", "The listing or request ID.");
        }

        return TypedResults.Ok(new StartedConversationResponse(await messaging.FindStartedAsync(ProfileEndpoints.UserId(user), kind, id, cancellationToken).ConfigureAwait(false)));
    }

    private static Task<IResult> MessagesAsync(Guid id, long? before, ICurrentUser user, MessagingService messaging, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            if (before is <= 0)
            {
                return Invalid("messaging.validation_failed", "before", "A message sequence number of 1 or more.");
            }

            var page = await messaging.GetMessagesAsync(ProfileEndpoints.UserId(user), id, before, cancellationToken).ConfigureAwait(false);
            return page is null
                ? NotFound()
                : TypedResults.Ok(new MessageListResponse(ConversationResponse.From(page.Conversation), [.. page.Items.Select(MessageResponse.From)], page.NextBeforeSeq));
        });

    private static async Task<IResult> SendAsync(Guid id, HttpRequest http, ICurrentUser user, MessagingService messaging, CancellationToken cancellationToken)
    {
        var (body, problem) = await ReadAsync<SendBody>(http, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        return await HandleAsync(async () =>
        {
            var (conversation, message) = await messaging.SendAsync(ProfileEndpoints.UserId(user), id, body!.Body, body.ReplyToId, cancellationToken).ConfigureAwait(false);
            return TypedResults.Created($"/messaging/v1/conversations/{id}/messages", new SendResponse(ConversationResponse.From(conversation), MessageResponse.From(message)));
        }).ConfigureAwait(false);
    }

    private static async Task<IResult> EditAsync(Guid id, Guid messageId, HttpRequest http, ICurrentUser user, MessagingService messaging, CancellationToken cancellationToken)
    {
        var (body, problem) = await ReadAsync<EditBody>(http, cancellationToken).ConfigureAwait(false);
        return problem ?? await HandleAsync(async () =>
            TypedResults.Ok(MessageResponse.From(await messaging.EditAsync(ProfileEndpoints.UserId(user), id, messageId, body!.Body, cancellationToken).ConfigureAwait(false)))).ConfigureAwait(false);
    }

    private static async Task<IResult> ReactAsync(Guid id, Guid messageId, HttpRequest http, ICurrentUser user, MessagingService messaging, CancellationToken cancellationToken)
    {
        var (body, problem) = await ReadAsync<ReactionBody>(http, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        MessageReaction? reaction = null;
        if (body!.Reaction is { } text)
        {
            if (!EnumText.TryParse<MessageReaction>(text, out var parsed))
            {
                return Invalid("messaging.validation_failed", "reaction", "like, love, laugh, wow, sad, thanks, or null to remove it.");
            }

            reaction = parsed;
        }

        return await HandleAsync(async () =>
        {
            await messaging.ReactAsync(ProfileEndpoints.UserId(user), id, messageId, reaction, cancellationToken).ConfigureAwait(false);
            return TypedResults.NoContent();
        }).ConfigureAwait(false);
    }

    private static async Task<IResult> MarkReadAsync(Guid id, HttpRequest http, ICurrentUser user, MessagingService messaging, CancellationToken cancellationToken)
    {
        var (body, problem) = await ReadAsync<ReadBody>(http, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        if (body!.Seq is not { } seq || seq < 0)
        {
            return Invalid("messaging.validation_failed", "seq", "The sequence number of the newest message read.");
        }

        return await messaging.MarkReadAsync(ProfileEndpoints.UserId(user), id, seq, cancellationToken).ConfigureAwait(false)
            ? TypedResults.NoContent()
            : NotFound();
    }

    private static async Task<IResult> ReportAsync(Guid id, HttpRequest http, ICurrentUser user, MessagingService messaging, CancellationToken cancellationToken)
    {
        var (body, problem) = await ReadAsync<ReportBody>(http, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        if (!EnumText.TryParse<ReportReason>(body!.Reason, out var reason))
        {
            return Invalid("messaging.validation_failed", "reason", "spam, scam, harassment, danger or other.");
        }

        return await HandleAsync(async () =>
            await messaging.ReportAsync(ProfileEndpoints.UserId(user), id, body.MessageId, reason, body.Details, body.Block ?? false, cancellationToken).ConfigureAwait(false)
                ? TypedResults.NoContent()
                : NotFound()).ConfigureAwait(false);
    }

    private static Task<IResult> RevealAsync(Guid listingId, ICurrentUser user, MessagingService messaging, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            var result = await messaging.RevealContactAsync(ProfileEndpoints.UserId(user), user.EmailVerified, listingId, cancellationToken).ConfigureAwait(false);
            return TypedResults.Ok(new ContactRevealResponse([.. result.Channels.Select(c => new ContactChannelResponse(c.Kind, c.Value))]));
        });

    /// <summary>Maps Messaging domain errors to problem responses.</summary>
    private static async Task<IResult> HandleAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (MessagingDomainException e)
        {
            return e.Code switch
            {
                "messaging.not_found" or "messaging.message_not_found" or "messaging.subject_unavailable" => ProfileEndpoints.Problem(StatusCodes.Status404NotFound, e.Code, e.Message),
                "messaging.blocked" or "messaging.account_closing" or "messaging.email_unverified" => ProfileEndpoints.Problem(StatusCodes.Status403Forbidden, e.Code, e.Message),
                "messaging.daily_limit" => ProfileEndpoints.Problem(StatusCodes.Status429TooManyRequests, e.Code, e.Message),
                "messaging.chat_not_offered" or "messaging.own_subject" or "messaging.conflict" or "messaging.block_limit" or "messaging.edit_closed" or "messaging.pin_limit" => ProfileEndpoints.Problem(StatusCodes.Status409Conflict, e.Code, e.Message),
                "messaging.invalid_cursor" => Invalid(e.Code, "cursor", e.Message),
                _ => Invalid(e.Code, e.Code.StartsWith("messaging.message", StringComparison.Ordinal) ? "body" : "details", e.Message),
            };
        }
    }

    private static ProblemHttpResult NotFound() =>
        ProfileEndpoints.Problem(StatusCodes.Status404NotFound, "messaging.not_found", "Conversation not found.");

    /// <summary>A small JSON object, read strictly (unknown fields refused), like the other write endpoints.</summary>
    private static async Task<(T? Body, IResult? Problem)> ReadAsync<T>(HttpRequest request, CancellationToken cancellationToken)
        where T : class
    {
        if (request.ContentLength > MaxBodyBytes)
        {
            return (null, Invalid("messaging.validation_failed", "body", $"The body may be at most {MaxBodyBytes} bytes."));
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                return (null, Invalid("messaging.validation_failed", "body", $"The body may be at most {MaxBodyBytes} bytes."));
            }

            buffer.Write(chunk, 0, read);
        }

        try
        {
            return buffer.Length > 0 && JsonSerializer.Deserialize<T>(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), StrictJson) is { } body
                ? (body, null)
                : (null, Invalid("messaging.validation_failed", "body", "A JSON object is required."));
        }
        catch (JsonException e)
        {
            var field = string.IsNullOrEmpty(e.Path) || e.Path == "$" ? "body" : e.Path.TrimStart('$', '.');
            return (null, Invalid("messaging.validation_failed", field, "An unknown field, a value of the wrong type, or JSON that is not valid."));
        }
    }

    private static ValidationProblem Invalid(string code, string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] }, title: "The request is not valid.",
            extensions: new Dictionary<string, object?> { ["code"] = code });

    private sealed record StartBody(string? SubjectKind, Guid? SubjectId, string? Body);

    private sealed record SendBody(string? Body, Guid? ReplyToId);

    private sealed record EditBody(string? Body);

    private sealed record ReactionBody(string? Reaction);

    private sealed record ReadBody(long? Seq);

    private sealed record ReportBody(string? Reason, Guid? MessageId, string? Details, bool? Block);
}

internal sealed record MessagingUnreadResponse(long Count);

/// <summary>Null when the caller has not started a conversation about it.</summary>
internal sealed record StartedConversationResponse(Guid? ConversationId);

/// <summary>A conversation as the caller sees it; <c>role</c> is <c>starter</c> or <c>owner</c>. No user IDs.</summary>
internal sealed record ConversationResponse(
    Guid Id,
    string SubjectKind,
    Guid SubjectId,
    string Role,
    string? TitleEn,
    string? TitleMy,
    DateTimeOffset LastMessageAt,
    string? LastMessage,
    bool LastMessageMine,
    bool LastMessageDeleted,
    long Unread,
    long LastSeq,
    long OtherReadSeq,
    bool Pinned,
    bool? CanSend)
{
    public static ConversationResponse From(ConversationView c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new(c.Id, EnumText.ToText(c.SubjectKind), c.SubjectId, c.Role, c.TitleEn, c.TitleMy, c.LastMessageAt, c.LastMessage, c.LastMessageMine, c.LastMessageDeleted, c.Unread, c.LastSeq, c.OtherReadSeq, c.Pinned, c.CanSend);
    }
}

/// <summary>
/// The answered message; <c>body</c> is its beginning, null when the caller deleted it for themselves or
/// (<c>deleted</c>) its sender for everyone.
/// </summary>
internal sealed record QuoteResponse(Guid Id, bool Mine, string? Body, bool Deleted);

/// <summary><c>body</c> is empty when <c>deleted</c>: a text, because apps from before this expect one.</summary>
internal sealed record MessageResponse(
    Guid Id,
    Guid ConversationId,
    long Seq,
    bool Mine,
    string Body,
    DateTimeOffset SentAt,
    QuoteResponse? ReplyTo,
    string? MyReaction,
    string? OtherReaction,
    bool Edited,
    bool Deleted,
    DateTimeOffset? EditableUntil,
    bool Starred)
{
    public static string? Text(MessageReaction? reaction) => reaction is { } r ? EnumText.ToText(r) : null;

    public static MessageResponse From(MessageView m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return new(m.Id, m.ConversationId, m.Seq, m.Mine, m.Body, m.SentAt, m.ReplyTo is { } q ? new QuoteResponse(q.Id, q.Mine, q.Body, q.Deleted) : null,
            Text(m.MyReaction), Text(m.OtherReaction), m.Edited, m.Deleted, m.EditableUntil, m.Starred);
    }
}

internal sealed record ConversationListResponse(IReadOnlyList<ConversationResponse> Items, string? NextCursor);

/// <summary>A message the caller marked with a star; <c>role</c> and the titles are its conversation's.</summary>
internal sealed record StarredResponse(string SubjectKind, string Role, string? TitleEn, string? TitleMy, MessageResponse Message)
{
    public static StarredResponse From(StarredView s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return new(EnumText.ToText(s.SubjectKind), s.Role, s.TitleEn, s.TitleMy, MessageResponse.From(s.Message));
    }
}

internal sealed record StarredListResponse(IReadOnlyList<StarredResponse> Items, string? NextCursor);

internal sealed record MessageListResponse(ConversationResponse Conversation, IReadOnlyList<MessageResponse> Items, long? NextBeforeSeq);

internal sealed record StartResponse(ConversationResponse Conversation, MessageResponse Message);

internal sealed record SendResponse(ConversationResponse Conversation, MessageResponse Message);

internal sealed record ContactChannelResponse(string Kind, string Value);

internal sealed record ContactRevealResponse(IReadOnlyList<ContactChannelResponse> Channels);
