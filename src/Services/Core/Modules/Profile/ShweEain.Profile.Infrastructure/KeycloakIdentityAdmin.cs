using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using ShweEain.Profile.Application;

namespace ShweEain.Profile.Infrastructure;

/// <summary>
/// Keycloak Admin API access through the confidential client <c>shweeain-account-admin</c> (client credentials; its
/// service account may see, change, sign out and delete members, but on a server where
/// <c>infrastructure/keycloak/limit-account-admin.sh</c> ran it cannot give roles or touch staff accounts). Configuration
/// section <c>KeycloakAdmin</c>; the secret comes from user secrets or the environment, never from files in Git.
/// </summary>
public sealed class KeycloakAdminOptions : IValidatableObject
{
    public const string SectionName = "KeycloakAdmin";

    /// <summary>False only in tests that replace <see cref="IIdentityProviderAdmin"/>; deletions then fail instead of skipping Keycloak.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Keycloak's base URL without the realm, for example <c>http://localhost:58080</c>.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    [RegularExpression("^[a-z][a-z0-9-]{1,60}$")] public string Realm { get; set; } = "shweeain";

    [RegularExpression("^[a-z][a-z0-9-]{1,60}$")] public string ClientId { get; set; } = "shweeain-account-admin";

    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>Only a local development Keycloak may be reached over plain http.</summary>
    public bool RequireHttps { get; set; } = true;

    [Range(1, 120)] public int TimeoutSeconds { get; set; } = 10;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Enabled)
        {
            yield break;
        }

        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && (RequireHttps || uri.Scheme != Uri.UriSchemeHttp)))
        {
            yield return new ValidationResult("KeycloakAdmin:BaseUrl must be an absolute https URL (http only with RequireHttps = false).", [nameof(BaseUrl)]);
        }

        if (string.IsNullOrWhiteSpace(ClientSecret))
        {
            yield return new ValidationResult("KeycloakAdmin:ClientSecret is required (user secrets or environment).", [nameof(ClientSecret)]);
        }
    }
}

/// <summary>The admin access token, shared by all (transient) clients until shortly before it expires.</summary>
internal sealed class KeycloakAdminToken : IDisposable
{
    public SemaphoreSlim Gate { get; } = new(1, 1);

    public string? Value { get; set; }

    public DateTimeOffset Expires { get; set; }

    public void Dispose() => Gate.Dispose();
}

internal sealed class KeycloakIdentityAdmin(HttpClient http, IOptions<KeycloakAdminOptions> options, KeycloakAdminToken cache, TimeProvider clock) : IIdentityProviderAdmin, IIdentityAccountSwitch, IUnconfirmedAccounts
{
    private const int PageSize = 100;

    /// <summary>Part of every staff role in the realm file.</summary>
    private const string StaffRole = "staff";

    /// <summary>
    /// Reads the user and writes it back with <c>enabled</c> changed, so a declarative user profile keeps every other
    /// field (a partial representation is not relied on).
    /// </summary>
    public async Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken cancellationToken)
    {
        string body;
        using (var current = await SendAsync(HttpMethod.Get, $"users/{userId}", cancellationToken).ConfigureAwait(false))
        {
            if (current.StatusCode == HttpStatusCode.NotFound)
            {
                return;
            }

            EnsureSuccess(current, "read the user");
            var user = JsonNode.Parse(await current.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false))?.AsObject()
                ?? throw new IdentityProviderException("Keycloak returned no user.");
            if (user["enabled"]?.GetValue<bool>() == enabled)
            {
                return;
            }

            user["enabled"] = enabled;
            body = user.ToJsonString();
        }

        using var response = await SendAsync(HttpMethod.Put, $"users/{userId}", cancellationToken, () => new StringContent(body, Encoding.UTF8, "application/json")).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.NotFound)
        {
            await EnsureChangedAsync(response, userId, enabled ? "enable the user" : "disable the user", cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<string?> EmailAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, $"users/{userId}", cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        EnsureSuccess(response, "read the user");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return json.RootElement.TryGetProperty("emailVerified", out var verified) && verified.ValueKind == JsonValueKind.True
            && json.RootElement.TryGetProperty("email", out var email) ? email.GetString() : null;
    }

    public async Task<Guid?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, $"users?exact=true&briefRepresentation=true&email={Uri.EscapeDataString(email)}", cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, "search for a user");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        foreach (var user in json.RootElement.EnumerateArray())
        {
            // Compared here too: never the account of somebody with a similar address.
            if (user.TryGetProperty("email", out var found) && string.Equals(found.GetString(), email, StringComparison.OrdinalIgnoreCase))
            {
                return user.GetProperty("id").GetGuid();
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<string>?> RealmRolesAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, $"users/{userId}/role-mappings/realm/composite", cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        EnsureSuccess(response, "read the user's roles");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return [.. json.RootElement.EnumerateArray().Select(r => r.TryGetProperty("name", out var name) ? name.GetString() : null).OfType<string>()];
    }

    public async Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"users/{userId}", cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.NotFound)
        {
            await EnsureChangedAsync(response, userId, "delete the user", cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task SignOutEverywhereAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, $"users/{userId}/logout", cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.NotFound)
        {
            await EnsureChangedAsync(response, userId, "end the user's sessions", cancellationToken).ConfigureAwait(false);
        }
    }

    async Task<IReadOnlyList<Guid>> IUnconfirmedAccounts.ListAsync(DateTimeOffset registeredBefore, CancellationToken cancellationToken)
    {
        // The whole list before anything is deleted: a deletion would shift the pages.
        var found = new List<Guid>();
        for (var first = 0; ; first += PageSize)
        {
            using var response = await SendAsync(HttpMethod.Get, $"users?emailVerified=false&enabled=true&briefRepresentation=true&first={first}&max={PageSize}", cancellationToken).ConfigureAwait(false);
            EnsureSuccess(response, "list unconfirmed users");
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            found.AddRange(json.RootElement.EnumerateArray().Where(u => IsUnconfirmed(u, registeredBefore)).Select(u => u.GetProperty("id").GetGuid()));
            if (json.RootElement.GetArrayLength() < PageSize)
            {
                return found;
            }
        }
    }

    async Task<bool> IUnconfirmedAccounts.DeleteAsync(Guid userId, DateTimeOffset registeredBefore, CancellationToken cancellationToken)
    {
        var roles = await RealmRolesAsync(userId, cancellationToken).ConfigureAwait(false);
        if (roles is null || roles.Contains(StaffRole, StringComparer.Ordinal))
        {
            return false;
        }

        using (var response = await SendAsync(HttpMethod.Get, $"users/{userId}", cancellationToken).ConfigureAwait(false))
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return false;
            }

            EnsureSuccess(response, "read the user");
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            if (!IsUnconfirmed(json.RootElement, registeredBefore))
            {
                return false;
            }
        }

        await DeleteUserAsync(userId, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>Every field must be there and say so; anything missing keeps the account. Service accounts have no address.</summary>
    private static bool IsUnconfirmed(JsonElement user, DateTimeOffset registeredBefore) =>
        user.TryGetProperty("emailVerified", out var verified) && verified.ValueKind == JsonValueKind.False
        && user.TryGetProperty("enabled", out var enabled) && enabled.ValueKind == JsonValueKind.True
        && user.TryGetProperty("email", out var email) && !string.IsNullOrEmpty(email.GetString())
        && user.TryGetProperty("createdTimestamp", out var created) && created.TryGetInt64(out var milliseconds) && milliseconds > 0
        && DateTimeOffset.FromUnixTimeMilliseconds(milliseconds) < registeredBefore;

    /// <summary>Sends with the cached admin token, renewing it once on 401; the body is built afresh for each attempt.</summary>
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, CancellationToken cancellationToken, Func<HttpContent>? content = null)
    {
        var settings = options.Value;
        for (var attempt = 1; ; attempt++)
        {
            var token = await TokenAsync(settings, attempt > 1, cancellationToken).ConfigureAwait(false);
            using var request = new HttpRequestMessage(method, new Uri($"{Base(settings)}/admin/realms/{settings.Realm}/{path}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Content = content?.Invoke();
            var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 1)
            {
                // The cached token was revoked or expired early: fetch a new one once.
                response.Dispose();
                continue;
            }

            return response;
        }
    }

    private async Task<string> TokenAsync(KeycloakAdminOptions settings, bool renew, CancellationToken cancellationToken)
    {
        await cache.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!renew && cache.Value is not null && clock.GetUtcNow() < cache.Expires)
            {
                return cache.Value;
            }

            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = settings.ClientId,
                ["client_secret"] = settings.ClientSecret,
            });
            using var response = await http.PostAsync(new Uri($"{Base(settings)}/realms/{settings.Realm}/protocol/openid-connect/token"), form, cancellationToken).ConfigureAwait(false);
            EnsureSuccess(response, "obtain an admin token");
            var body = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken).ConfigureAwait(false)
                ?? throw new IdentityProviderException("Keycloak returned an empty token response.");
            if (string.IsNullOrEmpty(body.AccessToken))
            {
                throw new IdentityProviderException("Keycloak returned no access token.");
            }

            cache.Value = body.AccessToken;
            cache.Expires = clock.GetUtcNow().AddSeconds(Math.Max(0, body.ExpiresIn - 30));
            return cache.Value;
        }
        finally
        {
            cache.Gate.Release();
        }
    }

    private static string Base(KeycloakAdminOptions settings) => settings.BaseUrl.TrimEnd('/');

    /// <summary>A refusal about a staff account is by design (T-90) and has its own exception; any other one is a fault.</summary>
    private async Task EnsureChangedAsync(HttpResponseMessage response, Guid userId, string action, CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.Forbidden
            && await RealmRolesAsync(userId, cancellationToken).ConfigureAwait(false) is { } roles && roles.Contains(StaffRole, StringComparer.Ordinal))
        {
            throw new StaffAccountProtectedException($"Keycloak refused to {action}: staff accounts are changed on the server only.");
        }

        EnsureSuccess(response, action);
    }

    /// <summary>Only the status code is reported: Keycloak error bodies can echo request data.</summary>
    private static void EnsureSuccess(HttpResponseMessage response, string action)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new IdentityProviderException($"Keycloak refused to {action}: HTTP {(int)response.StatusCode}.");
        }
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}

/// <summary>Used when <see cref="KeycloakAdminOptions.Enabled"/> is false: every call fails, so nothing is silently skipped.</summary>
internal sealed class DisabledIdentityProviderAdmin : IIdentityProviderAdmin, IIdentityAccountSwitch
{
    public Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken cancellationToken) => throw new IdentityProviderException("Keycloak administration is disabled (KeycloakAdmin:Enabled = false).");

    public Task<string?> EmailAsync(Guid userId, CancellationToken cancellationToken) => throw new IdentityProviderException("Keycloak administration is disabled (KeycloakAdmin:Enabled = false).");

    public Task<Guid?> FindByEmailAsync(string email, CancellationToken cancellationToken) => throw new IdentityProviderException("Keycloak administration is disabled (KeycloakAdmin:Enabled = false).");

    public Task<IReadOnlyList<string>?> RealmRolesAsync(Guid userId, CancellationToken cancellationToken) => throw new IdentityProviderException("Keycloak administration is disabled (KeycloakAdmin:Enabled = false).");

    public Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken) => throw new IdentityProviderException("Keycloak administration is disabled (KeycloakAdmin:Enabled = false).");

    public Task SignOutEverywhereAsync(Guid userId, CancellationToken cancellationToken) => throw new IdentityProviderException("Keycloak administration is disabled (KeycloakAdmin:Enabled = false).");
}

public class IdentityProviderException : Exception
{
    public IdentityProviderException()
    {
    }

    public IdentityProviderException(string message)
        : base(message)
    {
    }

    public IdentityProviderException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Keycloak refuses changes to staff accounts by design (<c>limit-account-admin.sh</c>): trying again does not help.</summary>
public sealed class StaffAccountProtectedException : IdentityProviderException
{
    public StaffAccountProtectedException()
    {
    }

    public StaffAccountProtectedException(string message)
        : base(message)
    {
    }

    public StaffAccountProtectedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
