using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ShweEain.Location.Application;
using ShweEain.Location.Domain;

namespace ShweEain.Location.Infrastructure;

/// <summary>
/// Settings of the OneMap address search (configuration section <c>Location:OneMap</c>). Without an account the search
/// is off and only stored postal codes are known. The account is the owner's; its password is a secret.
/// </summary>
public sealed class OneMapOptions : IValidatableObject
{
    public const string SectionName = "Location:OneMap";

    public Uri? BaseUrl { get; set; }

    /// <summary>The country OneMap covers.</summary>
    public string CountryCode { get; set; } = "SG";

    public string? Email { get; set; }

    public string? Password { get; set; }

    [Range(1, 30)]
    public int TimeoutSeconds { get; set; } = 5;

    /// <summary>After a refused sign-in, no new attempt for this long: a wrong password must not lock the account.</summary>
    [Range(1, 3600)]
    public int SignInRetrySeconds { get; set; } = 60;

    /// <summary>
    /// New addresses asked for per day (of the country) by all members together (K-25, K-156). Stored addresses do not
    /// count and keep working when it is reached.
    /// </summary>
    [Range(1, 1_000_000)]
    public int SearchesPerDay { get; set; } = 500;

    /// <summary>
    /// How much of <see cref="SearchesPerDay"/> people searching by postal code may use, in percent; the rest stays for
    /// people posting ads. 0: searches know only stored codes.
    /// </summary>
    [Range(0, 100)]
    public int SearchersPercent { get; set; } = 40;

    public int SearchersPerDay => (int)((long)SearchesPerDay * SearchersPercent / 100);

    public bool IsEnabled => !string.IsNullOrWhiteSpace(Email) && !string.IsNullOrWhiteSpace(Password);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Email) != string.IsNullOrWhiteSpace(Password))
        {
            yield return new ValidationResult("Set both Location:OneMap:Email and Location:OneMap:Password, or neither.");
        }

        if (IsEnabled && BaseUrl is not { IsAbsoluteUri: true, Scheme: "https" })
        {
            yield return new ValidationResult("Location:OneMap:BaseUrl must be an https address.");
        }
    }
}

/// <summary>The access token (valid for three days), shared by all requests of this process.</summary>
internal sealed class OneMapToken : IDisposable
{
    public SemaphoreSlim Gate { get; } = new(1, 1);

    public string? Value { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset NextSignInAt { get; set; }

    public void Dispose() => Gate.Dispose();
}

internal sealed record OneMapAddress(string? Block, string Street, string? Building, GeoPoint Location);

internal sealed record OneMapAnswer(AddressSourceStatus Status, OneMapAddress? Address = null);

/// <summary>Client of the OneMap Search API (Singapore Land Authority). Postal codes and the account are never logged.</summary>
internal sealed partial class OneMapClient(HttpClient http, OneMapToken token, OneMapOptions options, TimeProvider clock, ILogger<OneMapClient> logger)
{
    private static readonly TimeSpan RenewBefore = TimeSpan.FromHours(1);

    public async Task<OneMapAnswer> SearchAsync(string postalCode, CancellationToken cancellationToken)
    {
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (await GetTokenAsync(cancellationToken).ConfigureAwait(false) is not { } value)
                {
                    return new OneMapAnswer(AddressSourceStatus.Unavailable);
                }

                using var request = new HttpRequestMessage(HttpMethod.Get,
                    new Uri($"/api/common/elastic/search?searchVal={Uri.EscapeDataString(postalCode)}&returnGeom=Y&getAddrDetails=Y&pageNum=1", UriKind.Relative));
                request.Headers.TryAddWithoutValidation("Authorization", value); // the bare token, as OneMap documents it
                using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    await ForgetAsync(value, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    LogRefused((int)response.StatusCode);
                    return new OneMapAnswer(AddressSourceStatus.Unavailable);
                }

                using var json = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken).ConfigureAwait(false);
                return Read(json!.RootElement, postalCode);
            }

            LogRefused((int)HttpStatusCode.Unauthorized);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or LocationDomainException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // The type only: the message could name the postal code.
            LogFailed(ex.GetType().Name);
        }

        return new OneMapAnswer(AddressSourceStatus.Unavailable);
    }

    private static OneMapAnswer Read(JsonElement root, string postalCode)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("The answer has no results.");
        }

        // The search also returns places that only mention the number.
        var matches = results.EnumerateArray().Where(r => Text(r, "POSTAL") == postalCode && Text(r, "ROAD_NAME") is not null).ToList();
        if (matches.Count == 0)
        {
            return new OneMapAnswer(AddressSourceStatus.NotFound);
        }

        // One postal code can have several entries: the building and the shops and offices in it, and nothing tells them
        // apart. The name is shown on ads, so it is only used when every entry agrees.
        var item = matches[0];
        var buildings = matches.Select(m => Text(m, "BUILDING")).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var building = buildings is [{ } name] ? AddressText.Title(name) : null;
        return new OneMapAnswer(AddressSourceStatus.Found, new OneMapAddress(
            Text(item, "BLK_NO"), AddressText.Title(Text(item, "ROAD_NAME")!), building,
            GeoPoint.Create(Number(item, "LATITUDE"), Number(item, "LONGITUDE"))));
    }

    /// <summary>A text field; OneMap writes <c>NIL</c> for "none".</summary>
    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString()!.Trim() is { Length: > 0 } text
            && !text.Equals("NIL", StringComparison.OrdinalIgnoreCase)
            ? text
            : null;

    private static double Number(JsonElement item, string name) =>
        double.TryParse(Text(item, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new JsonException($"The answer has no {name}.");

    private async Task<string?> GetTokenAsync(CancellationToken cancellationToken)
    {
        await token.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = clock.GetUtcNow();
            if (token.Value is not null && now < token.ExpiresAt - RenewBefore)
            {
                return token.Value;
            }

            if (now < token.NextSignInAt)
            {
                return null;
            }

            token.NextSignInAt = now.AddSeconds(options.SignInRetrySeconds);
            using var response = await http.PostAsJsonAsync(new Uri("/api/auth/post/getToken", UriKind.Relative),
                new { email = options.Email, password = options.Password }, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogSignInRefused((int)response.StatusCode, Reason(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)));
                return null;
            }

            using var json = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken).ConfigureAwait(false);
            if (Text(json!.RootElement, "access_token") is not { } value
                || !json.RootElement.TryGetProperty("expiry_timestamp", out var expiry)
                || !long.TryParse(expiry.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            {
                throw new JsonException("The sign-in answer has no token.");
            }

            token.Value = value;
            token.ExpiresAt = DateTimeOffset.FromUnixTimeSeconds(seconds);
            return value;
        }
        finally
        {
            token.Gate.Release();
        }
    }

    /// <summary>OneMap's reason, such as "User is not registered/confirmed in system.", without the account should it repeat it.</summary>
    private string Reason(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var text = json.RootElement.ValueKind == JsonValueKind.Object ? Text(json.RootElement, "error") : null;
            if (text is null)
            {
                return "no reason given";
            }

            text = text.Replace(options.Password!, "***", StringComparison.OrdinalIgnoreCase).Replace(options.Email!, "***", StringComparison.OrdinalIgnoreCase);
            return new string([.. text.Where(c => !char.IsControl(c)).Take(200)]);
        }
        catch (JsonException)
        {
            return "no reason given";
        }
    }

    /// <summary>Drops a refused token, unless another request has renewed it already.</summary>
    private async Task ForgetAsync(string refused, CancellationToken cancellationToken)
    {
        await token.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        if (token.Value == refused)
        {
            token.Value = null;
        }

        token.Gate.Release();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "OneMap refused the address search with status {Status}")]
    private partial void LogRefused(int status);

    [LoggerMessage(Level = LogLevel.Error, Message = "OneMap refused the sign-in with status {Status} ({Reason}); check Location:OneMap")]
    private partial void LogSignInRefused(int status, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The OneMap address search failed ({Error})")]
    private partial void LogFailed(string error);
}
