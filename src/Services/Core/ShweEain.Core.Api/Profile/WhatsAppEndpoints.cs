using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.Profile.Application;

namespace ShweEain.Core.Api.Profile;

/// <summary>
/// Where Meta delivers messages to our WhatsApp number (ADR-0033). Public, because Meta calls it: only a body signed with
/// our app secret is read. Any answer but 200 makes Meta repeat the delivery, for up to seven days. Off: 404.
/// </summary>
internal static class WhatsAppEndpoints
{
    /// <summary>Meta sends at most 3 MB.</summary>
    private const int MaxBody = 3 * 1024 * 1024;

    public static IEndpointRouteBuilder MapWhatsAppEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/profile/v1/whatsapp").WithTags("Profile").ExcludeFromDescription();
        group.MapGet("/webhook", Verify).WithName("VerifyWhatsAppAddress").RequireRateLimiting(ProfileEndpoints.DataLinkPolicy);
        group.MapPost("/webhook", ReceiveAsync).WithName("ReceiveWhatsAppMessages").RequireRateLimiting(ProfileEndpoints.WhatsAppPolicy);
        return app;
    }

    /// <summary>Meta's check when the address is set up: our own word must come back, then its challenge is repeated.</summary>
    private static IResult Verify(HttpRequest request, WhatsAppOptions options) =>
        !options.Enabled
            ? TypedResults.NotFound()
            : request.Query["hub.mode"] == "subscribe" && Same(request.Query["hub.verify_token"].ToString(), options.VerifyToken)
                ? TypedResults.Text(request.Query["hub.challenge"].ToString(), "text/plain")
                : TypedResults.StatusCode(StatusCodes.Status403Forbidden);

    private static async Task<IResult> ReceiveAsync(HttpContext http, WhatsAppOptions options, WhatsAppCheckService checks, CancellationToken cancellationToken)
    {
        if (!options.Enabled)
        {
            return TypedResults.NotFound();
        }

        // Without a signature nothing is read at all.
        var signature = http.Request.Headers["X-Hub-Signature-256"].ToString();
        if (signature.Length != 71 || !signature.StartsWith("sha256=", StringComparison.Ordinal))
        {
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        }

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = MaxBody;
        }

        using var buffer = new MemoryStream();
        await http.Request.Body.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var body = buffer.ToArray();
        if (!Same(signature["sha256=".Length..], Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.AppSecret), body))))
        {
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        }

        foreach (var message in WhatsAppWebhookReader.Read(body, options.PhoneNumberId))
        {
            await checks.HandleAsync(message, CorrelationId.Get(http), cancellationToken).ConfigureAwait(false);
        }

        return TypedResults.Ok();
    }

    private static bool Same(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(a)), SHA256.HashData(Encoding.UTF8.GetBytes(b)));
}

/// <summary>
/// Reads the messages out of a delivery. Anything unknown is skipped, never an error: the body is signed, and refusing
/// what we do not understand (Meta adds kinds) would only make Meta send it again for days.
/// </summary>
internal static class WhatsAppWebhookReader
{
    public static IReadOnlyList<WhatsAppMessage> Read(ReadOnlyMemory<byte> body, string phoneNumberId)
    {
        var found = new List<WhatsAppMessage>();
        try
        {
            using var json = JsonDocument.Parse(body);
            foreach (var value in Items(json.RootElement, "entry").SelectMany(e => Items(e, "changes")).Select(c => Member(c, "value")))
            {
                if (Text(Member(value, "metadata"), "phone_number_id") != phoneNumberId)
                {
                    continue;
                }

                found.AddRange(Items(value, "messages").Select(Message).OfType<WhatsAppMessage>());
            }
        }
        catch (JsonException)
        {
            return [];
        }

        return found;
    }

    private static WhatsAppMessage? Message(JsonElement message)
    {
        var number = Digits(Text(message, "from"));
        var userId = Text(message, "from_user_id") is { Length: > 0 and <= 200 } id ? id : null;
        return Text(message, "type") switch
        {
            "text" when Text(Member(message, "text"), "body") is { } text => new WhatsAppMessage(number, userId, text, null),

            // Only the button "share my number" counts: a contact card picked by hand can be anybody's.
            "contacts" when Text(message, "origin") == "contact_request" && userId is not null
                && Items(message, "contacts").SelectMany(c => Items(c, "phones")).Select(p => Digits(Text(p, "wa_id"))).FirstOrDefault(n => n is not null) is { } shared =>
                new WhatsAppMessage(number, userId, null, shared),
            _ => null,
        };
    }

    private static string? Digits(string? value) => value is { Length: >= 8 and <= 15 } && value.All(char.IsAsciiDigit) ? value : null;

    private static JsonElement Member(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) ? value : default;

    private static string? Text(JsonElement parent, string name) => Member(parent, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static JsonElement[] Items(JsonElement parent, string name) =>
        Member(parent, name) is { ValueKind: JsonValueKind.Array } array ? [.. array.EnumerateArray()] : [];
}
