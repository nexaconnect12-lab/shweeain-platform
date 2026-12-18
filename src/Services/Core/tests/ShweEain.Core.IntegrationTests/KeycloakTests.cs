using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Profile.Infrastructure;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// The checked-in realm (<c>infrastructure/keycloak/shweeain-realm.json</c>) in a real Keycloak (ADR-0004): the mobile
/// client's authorization code + PKCE flow, the access tokens the APIs accept, and the account-admin client that
/// account deletion uses. Uses the locally available image; nothing is downloaded when it is present.
/// </summary>
public sealed partial class KeycloakTests(KeycloakFixture keycloak) : IClassFixture<KeycloakFixture>
{
    private const string RedirectUri = "com.shweeain.app:/oauthredirect";

    [Fact]
    public async Task A_user_signs_in_with_PKCE_and_the_API_accepts_the_access_token_only()
    {
        var (userId, username, password) = await keycloak.CreateUserAsync();
        var tokens = await SignInAsync(username, password);

        var access = new JsonWebToken(tokens.GetProperty("access_token").GetString());
        Assert.Equal(userId.ToString(), access.Subject);
        Assert.Contains("shweeain-api", access.Audiences);
        Assert.Equal("Bearer", access.GetClaim("typ").Value);
        Assert.Equal(keycloak.Issuer, access.Issuer);
        Assert.Contains("user", KeycloakClaims.RealmRoles(access.GetClaim("realm_access").Value));

        await using var api = await StartApiAsync();
        using var client = api.GetTestClient();
        Assert.Equal($"{userId}|True", await GetOwnAsync(client, tokens.GetProperty("access_token").GetString()!, HttpStatusCode.OK));

        // The ID token of the same sign-in and a service-account token are refused.
        await GetOwnAsync(client, tokens.GetProperty("id_token").GetString()!, HttpStatusCode.Unauthorized);
        await GetOwnAsync(client, await keycloak.ClientCredentialsTokenAsync(), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_account_admin_client_signs_users_out_and_deletes_them()
    {
        var (userId, username, password) = await keycloak.CreateUserAsync();
        var tokens = await SignInAsync(username, password);
        var admin = keycloak.IdentityAdmin(keycloak.AccountAdminSecret);

        await admin.SignOutEverywhereAsync(userId, CancellationToken.None);
        using (var refresh = await keycloak.Http.PostAsync(keycloak.TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = "shweeain-mobile",
            ["refresh_token"] = tokens.GetProperty("refresh_token").GetString()!,
        })))
        {
            Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
        }

        await admin.DeleteUserAsync(userId, CancellationToken.None);
        Assert.False(await keycloak.UserExistsAsync(userId));

        // Deleting again (a retried run) is not an error.
        await admin.DeleteUserAsync(userId, CancellationToken.None);
    }

    [Fact]
    public async Task A_wrong_admin_client_secret_fails_loudly()
    {
        var (userId, _, _) = await keycloak.CreateUserAsync();
        await Assert.ThrowsAsync<IdentityProviderException>(() => keycloak.IdentityAdmin("wrong-secret-" + Guid.NewGuid()).DeleteUserAsync(userId, CancellationToken.None));
        Assert.True(await keycloak.UserExistsAsync(userId));
    }

    private static async Task<string> GetOwnAsync(HttpClient client, string token, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/own", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request);
        Assert.Equal(expected, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private async Task<WebApplication> StartApiAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:Authority"] = keycloak.Issuer,
            ["Auth:Audience"] = "shweeain-api",
            ["Auth:RequireHttpsMetadata"] = "false",
        });
        builder.AddShweEainAuthentication();
        var app = builder.Build();
        app.UseShweEainAuthentication();
        app.MapGet("/own", (ICurrentUser user) => $"{user.Id}|{user.EmailVerified}").RequirePermission(Permissions.ProfileManage);
        await app.StartAsync();
        return app;
    }

    /// <summary>The browser part of the mobile sign-in: login form, redirect with the code, then the PKCE code exchange.</summary>
    private async Task<JsonElement> SignInAsync(string username, string password)
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        using var browser = new HttpClient(new CookieJar(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }));

        var authorize = $"{keycloak.Issuer}/protocol/openid-connect/auth?client_id=shweeain-mobile&response_type=code&scope=openid"
            + $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}&code_challenge={challenge}&code_challenge_method=S256&state=s1";
        var page = await browser.GetStringAsync(new Uri(authorize));
        var action = WebUtility.HtmlDecode(FormAction().Match(page).Groups[1].Value);
        Assert.False(string.IsNullOrEmpty(action), "The login form was not found.");

        using var login = await browser.PostAsync(new Uri(action), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = username,
            ["password"] = password,
            ["credentialId"] = string.Empty,
        }));
        Assert.True(login.StatusCode == HttpStatusCode.Found, PageText(await login.Content.ReadAsStringAsync()));
        var location = login.Headers.Location!.ToString();
        Assert.StartsWith(RedirectUri, location, StringComparison.Ordinal);
        var code = Uri.UnescapeDataString(CodeParameter().Match(location).Groups[1].Value);

        // Without the verifier the code is refused (PKCE is enforced).
        using (var withoutVerifier = await keycloak.Http.PostAsync(keycloak.TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = "shweeain-mobile",
            ["code"] = code,
            ["redirect_uri"] = RedirectUri,
        })))
        {
            Assert.Equal(HttpStatusCode.BadRequest, withoutVerifier.StatusCode);
        }

        // A refused exchange spends the code; the browser's SSO session answers a new authorization request at once.
        using (var sso = await browser.GetAsync(new Uri(authorize)))
        {
            Assert.Equal(HttpStatusCode.Found, sso.StatusCode);
            location = sso.Headers.Location!.ToString();
        }

        code = Uri.UnescapeDataString(CodeParameter().Match(location).Groups[1].Value);
        using var exchange = await keycloak.Http.PostAsync(keycloak.TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = "shweeain-mobile",
            ["code"] = code,
            ["redirect_uri"] = RedirectUri,
            ["code_verifier"] = verifier,
        }));
        var raw = await exchange.Content.ReadAsStringAsync();
        Assert.True(exchange.IsSuccessStatusCode, raw);
        return JsonDocument.Parse(raw).RootElement.Clone();
    }

    /// <summary>
    /// Keeps cookies like a browser on <c>http://localhost</c>: Keycloak marks its login cookies <c>Secure</c>, which
    /// browsers still send to localhost but <see cref="CookieContainer"/> never sends over plain HTTP.
    /// </summary>
    private sealed class CookieJar(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        private readonly Dictionary<string, string> _cookies = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_cookies.Count > 0)
            {
                request.Headers.Add("Cookie", string.Join("; ", _cookies.Select(c => $"{c.Key}={c.Value}")));
            }

            var response = await base.SendAsync(request, cancellationToken);
            if (response.Headers.TryGetValues("Set-Cookie", out var values))
            {
                foreach (var cookie in values)
                {
                    var pair = cookie.Split(';', 2)[0];
                    var at = pair.IndexOf('=', StringComparison.Ordinal);
                    var (name, value) = (pair[..at].Trim(), pair[(at + 1)..].Trim());
                    if (value.Length == 0 || cookie.Contains("Max-Age=0", StringComparison.OrdinalIgnoreCase))
                    {
                        _cookies.Remove(name);
                    }
                    else
                    {
                        _cookies[name] = value;
                    }
                }
            }

            return response;
        }
    }

    /// <summary>The visible text of a Keycloak page, for assertion messages when the sign-in stops on an unexpected page.</summary>
    private static string PageText(string html) =>
        string.Join(' ', Regex.Replace(Regex.Replace(html, "(?s)<(script|style|head).*?</\\1>", " "), "<[^>]+>", " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [GeneratedRegex("action=\"([^\"]*/login-actions/authenticate[^\"]*)\"")]
    private static partial Regex FormAction();

    [GeneratedRegex("[?&]code=([^&]+)")]
    private static partial Regex CodeParameter();
}

/// <summary>One Keycloak container with the checked-in realm imported, for all tests of <see cref="KeycloakTests"/>.</summary>
public sealed class KeycloakFixture : IAsyncLifetime
{
    public const string Image = "quay.io/keycloak/keycloak:26.7.0";
    private const int HttpPort = 8080;

    private readonly string _adminPassword = "admin-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
    private IContainer? _container;

    public string AccountAdminSecret { get; } = "secret-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public HttpClient Http { get; } = new();

    public string BaseUrl => $"http://{_container!.Hostname}:{_container.GetMappedPublicPort(HttpPort)}";

    public string Issuer => BaseUrl + "/realms/shweeain";

    public Uri TokenEndpoint => new(Issuer + "/protocol/openid-connect/token");

    public async Task InitializeAsync()
    {
        _container = new ContainerBuilder(Image)
            .WithCommand("start-dev", "--import-realm")
            .WithEnvironment("KC_BOOTSTRAP_ADMIN_USERNAME", "admin")
            .WithEnvironment("KC_BOOTSTRAP_ADMIN_PASSWORD", _adminPassword)
            .WithEnvironment("SHWEEAIN_ACCOUNT_ADMIN_CLIENT_SECRET", AccountAdminSecret)
            .WithResourceMapping(
                File.ReadAllBytes(Path.Combine(DatabaseFixture.RepositoryRoot, "infrastructure", "keycloak", "shweeain-realm.json")),
                FilePath.Of("/opt/keycloak/data/import/shweeain-realm.json"))
            .WithPortBinding(HttpPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(HttpPort).ForPath("/realms/shweeain/.well-known/openid-configuration")))
            .Build();
        await _container.StartAsync();
    }

    public async Task DisposeAsync()
    {
        Http.Dispose();
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    internal KeycloakIdentityAdmin IdentityAdmin(string secret) => new(
        new HttpClient(),
        Options.Create(new KeycloakAdminOptions { BaseUrl = BaseUrl, Realm = "shweeain", ClientId = "shweeain-account-admin", ClientSecret = secret, RequireHttps = false }),
        new KeycloakAdminToken(),
        TimeProvider.System);

    public async Task<string> ClientCredentialsTokenAsync()
    {
        using var response = await Http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = "shweeain-account-admin",
            ["client_secret"] = AccountAdminSecret,
        }));
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("access_token").GetString()!;
    }

    /// <summary>Creates a synthetic, verified user with the bootstrap admin (the realm's default roles apply).</summary>
    public async Task<(Guid Id, string Username, string Password)> CreateUserAsync()
    {
        // The realm uses the e-mail address as the username (registrationEmailAsUsername).
        var username = "user-" + Guid.NewGuid().ToString("N")[..10] + "@example.test";
        var password = "Pw-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{BaseUrl}/admin/realms/shweeain/users"))
        {
            Content = JsonContent.Create(new
            {
                username,
                email = username,
                firstName = "Synthetic",
                lastName = "User",
                enabled = true,
                emailVerified = true,
                credentials = new[] { new { type = "password", value = password, temporary = false } },
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await MasterAdminTokenAsync());
        using var response = await Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (Guid.Parse(response.Headers.Location!.Segments[^1]), username, password);
    }

    public async Task<bool> UserExistsAsync(Guid id)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{BaseUrl}/admin/realms/shweeain/users/{id}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await MasterAdminTokenAsync());
        using var response = await Http.SendAsync(request);
        return response.StatusCode == HttpStatusCode.OK;
    }

    private async Task<string> MasterAdminTokenAsync()
    {
        using var response = await Http.PostAsync(new Uri($"{BaseUrl}/realms/master/protocol/openid-connect/token"), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = "admin-cli",
            ["username"] = "admin",
            ["password"] = _adminPassword,
        }));
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("access_token").GetString()!;
    }
}
