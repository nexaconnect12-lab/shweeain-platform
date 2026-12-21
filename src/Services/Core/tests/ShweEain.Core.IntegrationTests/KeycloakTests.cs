using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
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
    private const string AdminRedirectUri = "http://localhost:3001/auth/callback";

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
    public async Task The_account_admin_client_reads_roles_and_disables_and_enables_a_user_keeping_their_details()
    {
        var (userId, username, _) = await keycloak.CreateUserAsync();
        await keycloak.AssignRealmRoleAsync(userId, "support");
        var admin = keycloak.IdentityAdmin(keycloak.AccountAdminSecret);

        var roles = await admin.RealmRolesAsync(userId, CancellationToken.None);
        Assert.Contains("user", roles!);
        Assert.Contains("support", roles!);
        Assert.Null(await admin.RealmRolesAsync(Guid.NewGuid(), CancellationToken.None));

        await admin.SetEnabledAsync(userId, false, CancellationToken.None);
        var disabled = await keycloak.UserAsync(userId);
        Assert.False(disabled.GetProperty("enabled").GetBoolean());
        Assert.Equal(username, disabled.GetProperty("email").GetString());
        Assert.Equal("Synthetic", disabled.GetProperty("firstName").GetString());
        Assert.True(disabled.GetProperty("emailVerified").GetBoolean());

        await admin.SetEnabledAsync(userId, true, CancellationToken.None);
        Assert.True((await keycloak.UserAsync(userId)).GetProperty("enabled").GetBoolean());
        await admin.SetEnabledAsync(Guid.NewGuid(), false, CancellationToken.None); // unknown users are ignored
    }

    [Fact]
    public async Task A_wrong_admin_client_secret_fails_loudly()
    {
        var (userId, _, _) = await keycloak.CreateUserAsync();
        await Assert.ThrowsAsync<IdentityProviderException>(() => keycloak.IdentityAdmin("wrong-secret-" + Guid.NewGuid()).DeleteUserAsync(userId, CancellationToken.None));
        Assert.True(await keycloak.UserExistsAsync(userId));
    }

    [Fact]
    public async Task The_admin_portal_client_needs_a_one_time_code_and_its_tokens_alone_carry_administrative_roles()
    {
        var (userId, username, password) = await keycloak.CreateUserAsync();
        await keycloak.AssignRealmRoleAsync(userId, "moderator");
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        using var browser = new HttpClient(new CookieJar(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }));
        var authorize = $"{keycloak.Issuer}/protocol/openid-connect/auth?client_id=shweeain-admin&response_type=code&scope=openid"
            + $"&redirect_uri={Uri.EscapeDataString(AdminRedirectUri)}&code_challenge={challenge}&code_challenge_method=S256&state=a1";

        // Password first; the first sign-in then sets up the authenticator app before any code is issued.
        var page = await browser.GetStringAsync(new Uri(authorize));
        using var login = await browser.PostAsync(new Uri(WebUtility.HtmlDecode(FormAction().Match(page).Groups[1].Value)), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = username,
            ["password"] = password,
            ["credentialId"] = string.Empty,
        }));
        var setup = await FollowToPageAsync(browser, login);
        var secret = WebUtility.HtmlDecode(TotpSecret().Match(setup).Groups[1].Value);
        Assert.False(string.IsNullOrEmpty(secret), "The authenticator set-up page was not shown: " + PageText(setup));
        using var configured = await browser.PostAsync(new Uri(WebUtility.HtmlDecode(AnyFormAction().Match(setup).Groups[1].Value)), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["totp"] = Totp(Encoding.UTF8.GetBytes(secret), DateTimeOffset.UtcNow),
            ["totpSecret"] = secret,
            ["userLabel"] = "test phone",
            ["mode"] = "manual",
        }));
        Assert.True(configured.StatusCode == HttpStatusCode.Found, PageText(await configured.Content.ReadAsStringAsync()));
        var location = configured.Headers.Location!.ToString();
        Assert.StartsWith(AdminRedirectUri, location, StringComparison.Ordinal);

        using var exchange = await keycloak.Http.PostAsync(keycloak.TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = "shweeain-admin",
            ["client_secret"] = keycloak.AdminPortalSecret,
            ["code"] = Uri.UnescapeDataString(CodeParameter().Match(location).Groups[1].Value),
            ["redirect_uri"] = AdminRedirectUri,
            ["code_verifier"] = verifier,
        }));
        var raw = await exchange.Content.ReadAsStringAsync();
        Assert.True(exchange.IsSuccessStatusCode, raw);
        var adminToken = JsonDocument.Parse(raw).RootElement.GetProperty("access_token").GetString()!;
        var access = new JsonWebToken(adminToken);
        Assert.Equal("mfa", access.GetClaim("acr").Value);
        Assert.Equal("shweeain-admin", access.GetClaim("azp").Value);
        Assert.Contains("shweeain-api", access.Audiences);
        Assert.Equal(["moderator"], KeycloakClaims.RealmRoles(access.GetClaim("realm_access").Value)); // scope-mapped to administrative roles only

        await using var api = await StartApiAsync();
        using var client = api.GetTestClient();
        Assert.Equal("admin", await GetAsync(client, "/admin", adminToken, HttpStatusCode.OK));
        await GetAsync(client, "/own", adminToken, HttpStatusCode.Forbidden);

        // A moderator signing in to the app gets member roles only (the realm's default browser flow also asks anyone who
        // has set up a code for it, so this uses a moderator without one).
        var (other, otherName, otherPassword) = await keycloak.CreateUserAsync();
        await keycloak.AssignRealmRoleAsync(other, "moderator");
        var mobile = (await SignInAsync(otherName, otherPassword)).GetProperty("access_token").GetString()!;
        Assert.Equal(["user"], KeycloakClaims.RealmRoles(new JsonWebToken(mobile).GetClaim("realm_access").Value).Where(r => r is "user" or "moderator"));
        await GetAsync(client, "/admin", mobile, HttpStatusCode.Forbidden);

        // The next admin sign-in asks for the code again.
        using var again = new HttpClient(new CookieJar(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }));
        var second = await again.GetStringAsync(new Uri(authorize));
        using var secondLogin = await again.PostAsync(new Uri(WebUtility.HtmlDecode(FormAction().Match(second).Groups[1].Value)), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = username,
            ["password"] = password,
            ["credentialId"] = string.Empty,
        }));
        var otpPage = await FollowToPageAsync(again, secondLogin);
        Assert.Contains("name=\"otp\"", otpPage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Registering_sends_the_email_confirmation_through_the_configured_mail_server()
    {
        using var browser = new HttpClient(new CookieJar(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }));
        var authorize = $"{keycloak.Issuer}/protocol/openid-connect/auth?client_id=shweeain-mobile&response_type=code&scope=openid"
            + $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}&code_challenge={Base64Url(SHA256.HashData(RandomNumberGenerator.GetBytes(32)))}&code_challenge_method=S256&state=s1";
        var login = await browser.GetStringAsync(new Uri(authorize));
        var register = WebUtility.HtmlDecode(RegistrationLink().Match(login).Groups[1].Value);
        Assert.False(string.IsNullOrEmpty(register), "The login page has no registration link.");

        var form = await browser.GetStringAsync(new Uri(new Uri(keycloak.BaseUrl), register));
        var action = WebUtility.HtmlDecode(AnyFormAction().Match(form).Groups[1].Value);
        var email = $"synthetic-{Guid.NewGuid():N}@example.test";
        var password = "Synthetic-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
        using var submitted = await browser.PostAsync(new Uri(new Uri(keycloak.BaseUrl), action), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["email"] = email,
            ["firstName"] = "Synthetic",
            ["lastName"] = "Member",
            ["password"] = password,
            ["password-confirm"] = password,
        }));
        var page = await FollowToPageAsync(browser, submitted);
        Assert.DoesNotContain("Failed to send email", page, StringComparison.Ordinal);

        // The confirmation e-mail reaches the mail catcher, addressed to the new member, with the confirmation link.
        JsonElement message = default;
        for (var i = 0; i < 20 && message.ValueKind == JsonValueKind.Undefined; i++)
        {
            using var search = await keycloak.Http.GetAsync(new Uri($"{keycloak.MailpitUrl}/api/v1/search?query={Uri.EscapeDataString("to:" + email)}"));
            var found = JsonDocument.Parse(await search.Content.ReadAsStringAsync()).RootElement.GetProperty("messages");
            if (found.GetArrayLength() > 0)
            {
                message = found[0].Clone();
            }
            else
            {
                await Task.Delay(500);
            }
        }

        Assert.NotEqual(JsonValueKind.Undefined, message.ValueKind);
        Assert.Equal("no-reply@shweeain.local", message.GetProperty("From").GetProperty("Address").GetString());
        var body = await keycloak.Http.GetStringAsync(new Uri($"{keycloak.MailpitUrl}/api/v1/message/{message.GetProperty("ID").GetString()}"));
        Assert.Contains("/login-actions/action-token", body, StringComparison.Ordinal);
    }

    /// <summary>Follows redirects within Keycloak until a page is returned.</summary>
    private static async Task<string> FollowToPageAsync(HttpClient browser, HttpResponseMessage response)
    {
        var current = response;
        for (var i = 0; i < 5 && current.StatusCode == HttpStatusCode.Found; i++)
        {
            current = await browser.GetAsync(current.Headers.Location!);
        }

        return await current.Content.ReadAsStringAsync();
    }

    /// <summary>RFC 6238 TOTP (SHA-1, 6 digits, 30 seconds), as the realm's default OTP policy.</summary>
    private static string Totp(byte[] key, DateTimeOffset now)
    {
        var counter = BitConverter.GetBytes(now.ToUnixTimeSeconds() / 30);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(counter);
        }

#pragma warning disable CA5350 // RFC 6238 TOTP uses HMAC-SHA1, as Keycloak's default OTP policy does
        var hash = HMACSHA1.HashData(key, counter);
#pragma warning restore CA5350
        var offset = hash[^1] & 0x0F;
        var value = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (value % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static Task<string> GetOwnAsync(HttpClient client, string token, HttpStatusCode expected) => GetAsync(client, "/own", token, expected);

    private static async Task<string> GetAsync(HttpClient client, string path, string token, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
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
        app.MapGet("/admin", () => "admin").RequirePermission(Permissions.AdminAccess);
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

    [GeneratedRegex("href=\"([^\"]*/login-actions/registration[^\"]*)\"")]
    private static partial Regex RegistrationLink();

    [GeneratedRegex("action=\"([^\"]*/login-actions/[^\"]*)\"")]
    private static partial Regex AnyFormAction();

    [GeneratedRegex("name=\"totpSecret\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TotpSecret();

    [GeneratedRegex("[?&]code=([^&]+)")]
    private static partial Regex CodeParameter();
}

/// <summary>One Keycloak container with the checked-in realm imported, for all tests of <see cref="KeycloakTests"/>.</summary>
public sealed class KeycloakFixture : IAsyncLifetime
{
    public const string Image = "quay.io/keycloak/keycloak:26.7.0";
    private const int HttpPort = 8080;

    private readonly string _adminPassword = "admin-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
    private const int MailpitPort = 8025;
    private INetwork? _network;
    private IContainer? _container;
    private IContainer? _mailpit;

    public string AccountAdminSecret { get; } = "secret-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public string AdminPortalSecret { get; } = "portal-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public HttpClient Http { get; } = new();

    public string BaseUrl => $"http://{_container!.Hostname}:{_container.GetMappedPublicPort(HttpPort)}";

    public string Issuer => BaseUrl + "/realms/shweeain";

    public Uri TokenEndpoint => new(Issuer + "/protocol/openid-connect/token");

    /// <summary>The mail catcher the realm sends to (host <c>mailpit</c>, as in Docker Compose).</summary>
    public string MailpitUrl => $"http://{_mailpit!.Hostname}:{_mailpit.GetMappedPublicPort(MailpitPort)}";

    public async Task InitializeAsync()
    {
        _network = new NetworkBuilder().Build();
        await _network.CreateAsync();
        _mailpit = new ContainerBuilder("axllent/mailpit:v1.35.0")
            .WithNetwork(_network)
            .WithNetworkAliases("mailpit")
            .WithPortBinding(MailpitPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(MailpitPort).ForPath("/readyz")))
            .Build();
        await _mailpit.StartAsync();

        _container = new ContainerBuilder(Image)
            .WithNetwork(_network)
            .WithCommand("start-dev", "--import-realm")
            .WithEnvironment("KC_BOOTSTRAP_ADMIN_USERNAME", "admin")
            .WithEnvironment("KC_BOOTSTRAP_ADMIN_PASSWORD", _adminPassword)
            .WithEnvironment("SHWEEAIN_ACCOUNT_ADMIN_CLIENT_SECRET", AccountAdminSecret)
            .WithEnvironment("SHWEEAIN_ADMIN_CLIENT_SECRET", AdminPortalSecret)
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

        if (_mailpit is not null)
        {
            await _mailpit.DisposeAsync();
        }

        if (_network is not null)
        {
            await _network.DisposeAsync();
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

    public async Task AssignRealmRoleAsync(Guid userId, string role)
    {
        var token = await MasterAdminTokenAsync();
        using var get = new HttpRequestMessage(HttpMethod.Get, new Uri($"{BaseUrl}/admin/realms/shweeain/roles/{role}"));
        get.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var found = await Http.SendAsync(get);
        found.EnsureSuccessStatusCode();
        var representation = await found.Content.ReadAsStringAsync();
        using var post = new HttpRequestMessage(HttpMethod.Post, new Uri($"{BaseUrl}/admin/realms/shweeain/users/{userId}/role-mappings/realm"))
        {
            Content = new StringContent($"[{representation}]", Encoding.UTF8, "application/json"),
        };
        post.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var assigned = await Http.SendAsync(post);
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
    }

    public async Task<JsonElement> UserAsync(Guid id)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{BaseUrl}/admin/realms/shweeain/users/{id}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await MasterAdminTokenAsync());
        using var response = await Http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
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
