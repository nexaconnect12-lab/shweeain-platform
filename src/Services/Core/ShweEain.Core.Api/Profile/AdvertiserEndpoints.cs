using System.Text.Json;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Profile.Application;
using ShweEain.Profile.Domain;

namespace ShweEain.Core.Api.Profile;

/// <summary>
/// Advertiser onboarding of the signed-in user (API_DESIGN.md §9, Phase 12): advertiser type and CEA number,
/// declarations, and contacts with one-time-code verification. Same rules as <see cref="ProfileEndpoints"/>: a valid
/// token with <c>profile.manage</c>, the user is the token's subject, bodies are read strictly. Responses never contain
/// a code that was sent somewhere (only the one the person sends to us, <see cref="StartWhatsAppCheckAsync"/>). The current declarations are public, so they can be read before signing in.
/// </summary>
internal static class AdvertiserEndpoints
{
    public static IEndpointRouteBuilder MapAdvertiserEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/profile/v1").WithTags("Profile").MapGet("/declarations/current", GetDeclarations).WithName("GetCurrentDeclarations");

        var me = app.MapGroup("/profile/v1/me").WithTags("Profile").RequirePermission(Permissions.ProfileManage);
        me.MapGet("/advertiser", GetAsync).WithName("GetMyAdvertiserProfile");
        me.MapPut("/advertiser", SetupAsync).WithName("SetUpAdvertiserProfile").RequireRateLimiting(ProfileEndpoints.WritePolicy);
        me.MapPost("/advertiser/declarations", AcceptAsync).WithName("AcceptDeclarations").RequireRateLimiting(ProfileEndpoints.WritePolicy);
        me.MapPost("/contacts", AddContactAsync).WithName("AddContact").RequireRateLimiting(ProfileEndpoints.WritePolicy);
        me.MapPatch("/contacts/{contactId:guid}", UpdateContactAsync).WithName("UpdateContact").RequireRateLimiting(ProfileEndpoints.WritePolicy);
        me.MapDelete("/contacts/{contactId:guid}", RemoveContactAsync).WithName("RemoveContact").RequireRateLimiting(ProfileEndpoints.WritePolicy);
        me.MapPost("/contacts/{contactId:guid}/verification", StartVerificationAsync).WithName("SendVerificationCode").RequireRateLimiting(ProfileEndpoints.CodePolicy);
        me.MapPost("/contacts/{contactId:guid}/verification/confirm", ConfirmAsync).WithName("ConfirmVerificationCode").RequireRateLimiting(ProfileEndpoints.CodePolicy);
        me.MapPost("/contacts/{contactId:guid}/whatsapp-check", StartWhatsAppCheckAsync).WithName("StartWhatsAppCheck").RequireRateLimiting(ProfileEndpoints.CodePolicy);
        return app;
    }

    private static Microsoft.AspNetCore.Http.HttpResults.Ok<DeclarationsResponse> GetDeclarations(AdvertiserService advertisers) =>
        TypedResults.Ok(DeclarationsResponse.From(advertisers.CurrentDeclarations()));

    /// <summary>404 <c>profile.advertiser_required</c> until the user has chosen an advertiser type.</summary>
    private static Task<IResult> GetAsync(ICurrentUser user, AdvertiserService advertisers, CancellationToken cancellationToken) =>
        ProfileEndpoints.HandleAsync(async () =>
            await advertisers.GetAsync(ProfileEndpoints.UserId(user), user.EmailVerified, cancellationToken).ConfigureAwait(false) is { } view
                ? TypedResults.Ok(AdvertiserResponse.From(view))
                : ProfileEndpoints.Problem(StatusCodes.Status404NotFound, "profile.advertiser_required", "No advertiser profile yet."));

    private static async Task<IResult> SetupAsync(HttpContext http, ICurrentUser user, AdvertiserService advertisers, CancellationToken cancellationToken)
    {
        var (body, errors) = await AdvertiserRequestReader.ReadAsync(http.Request, AdvertiserRequestReader.Setup, cancellationToken).ConfigureAwait(false);
        if (body is null || !AdvertiserRequestReader.TryAdvertiserType(body, errors, out var kind))
        {
            return Invalid(errors);
        }

        var cea = AdvertiserRequestReader.OptionalString(body, "ceaNumber", errors);
        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        return await ProfileEndpoints.HandleAsync(async () => TypedResults.Ok(AdvertiserResponse.From(
            await advertisers.SetupAsync(ProfileEndpoints.UserId(user), kind, cea, user.EmailVerified, CorrelationId.Get(http), cancellationToken).ConfigureAwait(false)))).ConfigureAwait(false);
    }

    private static async Task<IResult> AcceptAsync(HttpContext http, ICurrentUser user, AdvertiserService advertisers, CancellationToken cancellationToken)
    {
        var (body, errors) = await AdvertiserRequestReader.ReadAsync(http.Request, AdvertiserRequestReader.Accept, cancellationToken).ConfigureAwait(false);
        if (body is null || AdvertiserRequestReader.RequiredInt(body, "version", errors) is not { } version)
        {
            return Invalid(errors);
        }

        return await ProfileEndpoints.HandleAsync(async () => TypedResults.Ok(AdvertiserResponse.From(
            await advertisers.AcceptDeclarationsAsync(ProfileEndpoints.UserId(user), version, user.EmailVerified, CorrelationId.Get(http), cancellationToken).ConfigureAwait(false)))).ConfigureAwait(false);
    }

    private static async Task<IResult> AddContactAsync(HttpRequest request, ICurrentUser user, AdvertiserService advertisers, CancellationToken cancellationToken)
    {
        var (body, errors) = await AdvertiserRequestReader.ReadAsync(request, AdvertiserRequestReader.AddContact, cancellationToken).ConfigureAwait(false);
        if (body is null)
        {
            return Invalid(errors);
        }

        var kindOk = AdvertiserRequestReader.TryContactKind(body, errors, out var kind);
        var value = AdvertiserRequestReader.RequiredString(body, "value", errors);
        var show = AdvertiserRequestReader.RequiredBool(body, "showOnListings", errors);
        if (!kindOk || value is null || show is null || errors.Count > 0)
        {
            return Invalid(errors);
        }

        return await ProfileEndpoints.HandleAsync(async () =>
        {
            var contact = await advertisers.AddContactAsync(ProfileEndpoints.UserId(user), kind, value, show.Value, user.EmailVerified, cancellationToken).ConfigureAwait(false);
            return TypedResults.Created($"/profile/v1/me/contacts/{contact.Id}", ContactResponse.From(contact));
        }).ConfigureAwait(false);
    }

    private static async Task<IResult> UpdateContactAsync(Guid contactId, HttpRequest request, ICurrentUser user, AdvertiserService advertisers, CancellationToken cancellationToken)
    {
        var (body, errors) = await AdvertiserRequestReader.ReadAsync(request, AdvertiserRequestReader.UpdateContact, cancellationToken).ConfigureAwait(false);
        if (body is null || AdvertiserRequestReader.RequiredBool(body, "showOnListings", errors) is not { } show)
        {
            return Invalid(errors);
        }

        return await ProfileEndpoints.HandleAsync(async () =>
            await advertisers.UpdateContactAsync(ProfileEndpoints.UserId(user), contactId, show, user.EmailVerified, cancellationToken).ConfigureAwait(false) is { } contact
                ? TypedResults.Ok(ContactResponse.From(contact))
                : ContactNotFound()).ConfigureAwait(false);
    }

    private static Task<IResult> RemoveContactAsync(Guid contactId, HttpContext http, ICurrentUser user, AdvertiserService advertisers, CancellationToken cancellationToken) =>
        ProfileEndpoints.HandleAsync(async () =>
            await advertisers.RemoveContactAsync(ProfileEndpoints.UserId(user), contactId, user.EmailVerified, CorrelationId.Get(http), cancellationToken).ConfigureAwait(false)
                ? TypedResults.NoContent()
                : ContactNotFound());

    private static Task<IResult> StartVerificationAsync(Guid contactId, ICurrentUser user, AdvertiserService advertisers, CancellationToken cancellationToken) =>
        ProfileEndpoints.HandleAsync(async () =>
        {
            var started = await advertisers.StartVerificationAsync(ProfileEndpoints.UserId(user), contactId, user.EmailVerified, cancellationToken).ConfigureAwait(false);
            return TypedResults.Accepted((string?)null, new VerificationResponse(started.ExpiresAt, started.ResendAfter));
        });

    /// <summary>The number to write to and the code for the message (ADR-0033); the message from the number confirms it.</summary>
    private static Task<IResult> StartWhatsAppCheckAsync(Guid contactId, ICurrentUser user, AdvertiserService advertisers, CancellationToken cancellationToken) =>
        ProfileEndpoints.HandleAsync(async () => TypedResults.Ok(
            await advertisers.StartWhatsAppCheckAsync(ProfileEndpoints.UserId(user), contactId, user.EmailVerified, cancellationToken).ConfigureAwait(false)));

    private static async Task<IResult> ConfirmAsync(Guid contactId, HttpContext http, ICurrentUser user, AdvertiserService advertisers, CancellationToken cancellationToken)
    {
        var (body, errors) = await AdvertiserRequestReader.ReadAsync(http.Request, AdvertiserRequestReader.Confirm, cancellationToken).ConfigureAwait(false);
        if (body is null || AdvertiserRequestReader.RequiredString(body, "code", errors) is not { } code || errors.Count > 0)
        {
            return Invalid(errors);
        }

        return await ProfileEndpoints.HandleAsync(async () => TypedResults.Ok(ContactResponse.From(
            await advertisers.ConfirmVerificationAsync(ProfileEndpoints.UserId(user), contactId, code, user.EmailVerified, CorrelationId.Get(http), cancellationToken).ConfigureAwait(false)))).ConfigureAwait(false);
    }

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult ContactNotFound() => ProfileEndpoints.Problem(StatusCodes.Status404NotFound, "profile.contact_not_found", "Contact not found.");

    private static Microsoft.AspNetCore.Http.HttpResults.ValidationProblem Invalid(Dictionary<string, string[]> errors) =>
        TypedResults.ValidationProblem(errors, title: "The request is not valid.", extensions: new Dictionary<string, object?> { ["code"] = "profile.invalid_request" });
}

/// <summary>Strict JSON bodies of the advertiser API: known members only, each of the right type.</summary>
internal static class AdvertiserRequestReader
{
    public static readonly HashSet<string> Setup = new(StringComparer.Ordinal) { "advertiserType", "ceaNumber" };
    public static readonly HashSet<string> Accept = new(StringComparer.Ordinal) { "version" };
    public static readonly HashSet<string> AddContact = new(StringComparer.Ordinal) { "kind", "value", "showOnListings" };
    public static readonly HashSet<string> UpdateContact = new(StringComparer.Ordinal) { "showOnListings" };
    public static readonly HashSet<string> Confirm = new(StringComparer.Ordinal) { "code" };

    private const int MaxStringLength = 100;

    /// <summary>The body's members (cloned, so the document can be released), or null with errors.</summary>
    public static async Task<(Dictionary<string, JsonElement>? Body, Dictionary<string, string[]> Errors)> ReadAsync(
        HttpRequest request, HashSet<string> allowed, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        using var doc = await ProfileUpdateReader.ReadObjectAsync(request, errors, cancellationToken).ConfigureAwait(false);
        if (doc is null)
        {
            return (null, errors);
        }

        var body = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var member in doc.RootElement.EnumerateObject())
        {
            if (!allowed.Contains(member.Name))
            {
                errors[member.Name] = ["Unknown field."];
            }
            else
            {
                body[member.Name] = member.Value.Clone();
            }
        }

        return errors.Count > 0 ? (null, errors) : (body, errors);
    }

    public static bool TryAdvertiserType(Dictionary<string, JsonElement> body, Dictionary<string, string[]> errors, out AdvertiserKind kind)
    {
        kind = default;
        if (body.TryGetValue("advertiserType", out var v) && v.ValueKind == JsonValueKind.String && EnumText.TryParse(v.GetString(), out kind))
        {
            return true;
        }

        errors["advertiserType"] = ["Must be \"owner\", \"authorised_tenant\" or \"agent\"."];
        return false;
    }

    public static bool TryContactKind(Dictionary<string, JsonElement> body, Dictionary<string, string[]> errors, out ContactKind kind)
    {
        kind = default;
        if (body.TryGetValue("kind", out var v) && v.ValueKind == JsonValueKind.String && EnumText.TryParse(v.GetString(), out kind))
        {
            return true;
        }

        errors["kind"] = ["Must be \"phone\", \"whatsapp\", \"telegram\" or \"viber\"."];
        return false;
    }

    public static string? RequiredString(Dictionary<string, JsonElement> body, string name, Dictionary<string, string[]> errors)
    {
        if (body.TryGetValue(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 and <= MaxStringLength } s)
        {
            return s;
        }

        errors[name] = [$"Must be a string of 1 to {MaxStringLength} characters."];
        return null;
    }

    /// <summary>Absent or null → null.</summary>
    public static string? OptionalString(Dictionary<string, JsonElement> body, string name, Dictionary<string, string[]> errors)
    {
        if (!body.TryGetValue(name, out var v) || v.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (v.ValueKind == JsonValueKind.String && v.GetString() is { Length: <= MaxStringLength } s)
        {
            return s;
        }

        errors[name] = [$"Must be a string of at most {MaxStringLength} characters, or null."];
        return null;
    }

    public static bool? RequiredBool(Dictionary<string, JsonElement> body, string name, Dictionary<string, string[]> errors)
    {
        if (body.TryGetValue(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return v.GetBoolean();
        }

        errors[name] = ["Must be true or false."];
        return null;
    }

    public static int? RequiredInt(Dictionary<string, JsonElement> body, string name, Dictionary<string, string[]> errors)
    {
        if (body.TryGetValue(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) && i > 0)
        {
            return i;
        }

        errors[name] = ["Must be a positive whole number."];
        return null;
    }
}

internal sealed record DeclarationItemResponse(string Id, TextPair Text);

internal sealed record TextPair(string My, string En);

/// <summary>The declarations in force. Draft wording (K-77).</summary>
internal sealed record DeclarationsResponse(int Version, DateOnly EffectiveFrom, IReadOnlyList<DeclarationItemResponse> Items)
{
    public static DeclarationsResponse From(DeclarationSet set) =>
        new(set.Version, set.EffectiveFrom, [.. set.Items.Select(i => new DeclarationItemResponse(i.Id, new TextPair(i.TextMy, i.TextEn)))]);
}

/// <summary>A contact of the caller. <c>codeExpiresAt</c> is set while a sent code can still be entered.</summary>
internal sealed record ContactResponse(Guid Id, string Kind, string Value, bool ShowOnListings, bool Verified, DateTimeOffset? VerifiedAt, bool CanVerify, DateTimeOffset? CodeExpiresAt, bool CanVerifyByWhatsApp)
{
    public static ContactResponse From(ContactView view) =>
        new(view.Id, EnumText.ToText(view.Kind), view.Value, view.ShowOnListings, view.VerifiedAt is not null, view.VerifiedAt, view.CanVerify, view.CodeExpiresAt, view.CanVerifyByWhatsApp);
}

internal sealed record DeclarationStatusResponse(int CurrentVersion, int? AcceptedVersion, DateTimeOffset? AcceptedAt, bool UpToDate);

/// <summary>
/// The caller's advertiser profile. <c>ceaNumberStatus</c> is always <c>declared</c>: the number is format-checked,
/// not checked against the CEA register (K-76).
/// </summary>
internal sealed record AdvertiserResponse(
    string AdvertiserType,
    string? CeaNumber,
    string? CeaNumberStatus,
    DeclarationStatusResponse Declarations,
    bool EmailVerified,
    bool ContactVerified,
    IReadOnlyList<ContactResponse> Contacts,
    bool ReadyToPublish,
    bool ContactChecksAvailable,
    bool WhatsAppChecksAvailable)
{
    public static AdvertiserResponse From(AdvertiserView view) => new(
        EnumText.ToText(view.Kind),
        view.CeaNumber,
        view.CeaNumber is null ? null : "declared",
        new DeclarationStatusResponse(view.Declarations.CurrentVersion, view.Declarations.AcceptedVersion, view.Declarations.AcceptedAt, view.Declarations.UpToDate),
        view.EmailVerified,
        view.ContactVerified,
        [.. view.Contacts.Select(ContactResponse.From)],
        view.ReadyToPublish,
        view.ContactChecksAvailable,
        view.WhatsAppChecksAvailable);
}

internal sealed record VerificationResponse(DateTimeOffset ExpiresAt, DateTimeOffset ResendAfter);
