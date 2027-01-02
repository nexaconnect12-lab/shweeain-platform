using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using ShweEain.Notification.Application;
using ShweEain.Notification.Domain;

namespace ShweEain.Notification.Infrastructure;

/// <summary>
/// Push delivery (section <c>Push</c>, ADR-0016). Off by default: the owner creates the Firebase project and sets
/// <c>Push:Enabled</c>, <c>Push:Fcm:ProjectId</c> and <c>Push:Fcm:CredentialsFile</c> (a service-account key file, a
/// secret kept out of the repository). FCM delivers to iOS through APNs once an APNs key is added in Firebase.
/// </summary>
public sealed class PushOptions
{
    public const string SectionName = "Push";

    public bool Enabled { get; set; }

    public FcmOptions Fcm { get; set; } = new();
}

public sealed class FcmOptions
{
    [RegularExpression("^[a-z0-9-]{4,40}$")] public string? ProjectId { get; set; }

    /// <summary>Path of the service-account JSON key. Never commit it; mount it as a secret.</summary>
    public string? CredentialsFile { get; set; }

    [Range(1, 60)] public int TimeoutSeconds { get; set; } = 10;
}

/// <summary>Push is not configured: nothing is sent and pushes are settled as <see cref="PushStatus.Off"/>.</summary>
internal sealed class DisabledPushSender : IPushSender
{
    public bool Enabled => false;

    public Task<PushResult> SendAsync(PushMessage message, CancellationToken cancellationToken) => Task.FromResult(PushResult.Failed);
}

/// <summary>The service-account key fields the FCM sender needs.</summary>
internal sealed record ServiceAccountKey(
    [property: JsonPropertyName("client_email")] string ClientEmail,
    [property: JsonPropertyName("private_key")] string PrivateKey,
    [property: JsonPropertyName("token_uri")] string TokenUri);

/// <summary>
/// Firebase Cloud Messaging HTTP v1. An OAuth access token is obtained with a signed JWT (service-account flow) and
/// reused until shortly before it expires. The token endpoint must be Google's, so a tampered key file cannot send the
/// signed assertion elsewhere.
/// </summary>
internal sealed partial class FcmPushSender : IPushSender, IDisposable
{
    internal const string Scope = "https://www.googleapis.com/auth/firebase.messaging";
    internal static readonly Uri TokenEndpoint = new("https://oauth2.googleapis.com/token");

    private readonly HttpClient _http;
    private readonly ServiceAccountKey _key;
    private readonly RSA _rsa;
    private readonly Uri _send;
    private readonly TimeProvider _clock;
    private readonly ILogger<FcmPushSender> _logger;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _accessTokenExpires;

    public FcmPushSender(HttpClient http, ServiceAccountKey key, string projectId, TimeProvider clock, ILogger<FcmPushSender> logger)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!Uri.TryCreate(key.TokenUri, UriKind.Absolute, out var tokenUri) || tokenUri != TokenEndpoint)
        {
            throw new InvalidOperationException("The service-account key's token_uri must be " + TokenEndpoint + ".");
        }

        (_http, _key, _clock, _logger) = (http, key, clock, logger);
        _rsa = RSA.Create();
        _rsa.ImportFromPem(key.PrivateKey);
        _send = new Uri($"https://fcm.googleapis.com/v1/projects/{projectId}/messages:send");
    }

    public bool Enabled => true;

    public async Task<PushResult> SendAsync(PushMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        try
        {
            var token = await AccessTokenAsync(cancellationToken).ConfigureAwait(false);
            using var request = new HttpRequestMessage(HttpMethod.Post, _send)
            {
                Content = JsonContent.Create(new
                {
                    message = new
                    {
                        // The app registers by Firebase installation ID; FCM's registration tokens are deprecated.
                        fid = message.Token,
                        notification = Shown(message),
                        data = message.Data,
                        android = new { priority = "high" },
                        apns = Apple(message),
                    },
                }),
            };
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return PushResult.Sent;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (IsInvalidToken(response.StatusCode, body))
            {
                return PushResult.InvalidToken;
            }

            LogRefused(_logger, (int)response.StatusCode);
            return PushResult.Failed;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !cancellationToken.IsCancellationRequested)
        {
            LogUnreachable(_logger, ex);
            return PushResult.Failed;
        }
    }

    /// <summary>The phone loads the picture itself; without one it shows the text alone.</summary>
    private static Dictionary<string, string> Shown(PushMessage message)
    {
        var shown = new Dictionary<string, string>(StringComparer.Ordinal) { ["title"] = message.Title, ["body"] = message.Body };
        if (message.Picture is { } picture)
        {
            shown["image"] = picture;
        }

        return shown;
    }

    /// <summary>
    /// An iPhone hands a notification marked as mutable to the app's extension, which loads the picture; an app without
    /// one shows the text alone.
    /// </summary>
    private static Dictionary<string, object> Apple(PushMessage message)
    {
        var aps = new Dictionary<string, object>(StringComparer.Ordinal) { ["sound"] = "default" };
        var apns = new Dictionary<string, object>(StringComparer.Ordinal) { ["payload"] = new { aps } };
        if (message.Picture is { } picture)
        {
            aps["mutable-content"] = 1;
            apns["fcm_options"] = new { image = picture };
        }

        return apns;
    }

    /// <summary>
    /// True only when FCM says the token itself is no good: error code UNREGISTERED, or INVALID_ARGUMENT about the
    /// registration token. Any other 404 (a wrong project ID, an outage) is a failure, so devices are never wiped by a
    /// configuration mistake.
    /// </summary>
    internal static bool IsInvalidToken(HttpStatusCode status, string body)
    {
        if (status is not (HttpStatusCode.NotFound or HttpStatusCode.BadRequest))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            var message = error.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() ?? string.Empty : string.Empty;
            if (!error.TryGetProperty("details", out var details) || details.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (var detail in details.EnumerateArray())
            {
                var code = detail.ValueKind == JsonValueKind.Object && detail.TryGetProperty("errorCode", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
                if (code == "UNREGISTERED"
                    || (code == "INVALID_ARGUMENT" && status == HttpStatusCode.BadRequest && message.Contains("registration token", StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }

            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task<string> AccessTokenAsync(CancellationToken cancellationToken)
    {
        await _tokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = _clock.GetUtcNow();
            if (_accessToken is not null && now < _accessTokenExpires)
            {
                return _accessToken;
            }

            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = Assertion(now),
            });
            using var response = await _http.PostAsync(TokenEndpoint, content, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var grant = await response.Content.ReadFromJsonAsync<TokenGrant>(cancellationToken).ConfigureAwait(false)
                ?? throw new HttpRequestException("Empty token response.");
            _accessToken = grant.AccessToken;
            _accessTokenExpires = now.AddSeconds(Math.Max(60, grant.ExpiresIn - 300));
            return _accessToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    /// <summary>RS256 JWT for the OAuth 2.0 service-account flow, valid for one hour.</summary>
    internal string Assertion(DateTimeOffset now)
    {
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
        var claims = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = _key.ClientEmail,
            scope = Scope,
            aud = TokenEndpoint.ToString(),
            iat = now.ToUnixTimeSeconds(),
            exp = now.AddHours(1).ToUnixTimeSeconds(),
        }));
        var unsigned = header + "." + claims;
        var signature = _rsa.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return unsigned + "." + Base64Url(signature);
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public void Dispose()
    {
        _rsa.Dispose();
        _tokenLock.Dispose();
    }

    private sealed record TokenGrant([property: JsonPropertyName("access_token")] string AccessToken, [property: JsonPropertyName("expires_in")] int ExpiresIn);

    [LoggerMessage(Level = LogLevel.Warning, Message = "FCM refused a push (HTTP {Status}).")]
    private static partial void LogRefused(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "FCM could not be reached.")]
    private static partial void LogUnreachable(ILogger logger, Exception exception);
}
