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
using ShweEain.Profile.Application;
using ShweEain.Profile.Infrastructure;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// The checked-in realm (<c>infrastructure/keycloak/shweeain-realm.json</c>) in a real Keycloak (ADR-0004): the mobile
/// client's authorization code + PKCE flow, the access tokens the APIs accept, and the account-admin client that
/// account deletion uses. Uses the locally available image; nothing is downloaded when it is present.
/// </summary>
public sealed partial class KeycloakTests(KeycloakFixture keycloak) : IClassFixture<KeycloakFixture>
{
    private const string RedirectUri = "com.toheain.app:/oauthredirect";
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

        // The export and the account deletion ask for a recent sign-in; a refreshed token must not count as one (K-55).
        var signedInAt = access.GetClaim("auth_time").Value;
        Assert.InRange(long.Parse(signedInAt, System.Globalization.CultureInfo.InvariantCulture), DateTimeOffset.UtcNow.AddMinutes(-3).ToUnixTimeSeconds(), DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeSeconds());
        await Task.Delay(TimeSpan.FromSeconds(2));
        using (var refreshed = await keycloak.Http.PostAsync(keycloak.TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = "shweeain-mobile",
            ["refresh_token"] = tokens.GetProperty("refresh_token").GetString()!,
        })))
        {
            var body = JsonDocument.Parse(await refreshed.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal(signedInAt, new JsonWebToken(body.GetProperty("access_token").GetString()).GetClaim("auth_time").Value);
        }

        await using var api = await StartApiAsync();
        using var client = api.GetTestClient();
        Assert.Equal($"{userId}|True", await GetOwnAsync(client, tokens.GetProperty("access_token").GetString()!, HttpStatusCode.OK));

        // The ID token of the same sign-in and a service-account token are refused.
        await GetOwnAsync(client, tokens.GetProperty("id_token").GetString()!, HttpStatusCode.Unauthorized);
        await GetOwnAsync(client, await keycloak.ClientCredentialsTokenAsync(), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Confirming_the_identity_asks_for_the_password_again_and_renews_the_sign_in_time()
    {
        var (_, username, password) = await keycloak.CreateUserAsync();
        using var browser = new HttpClient(new CookieJar(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }));
        async Task<JsonElement> SignInOnceAsync(string extra)
        {
            var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
            using var login = await SubmitPasswordAsync(browser, MobileAuthorize(extra, verifier), username, password); // fails without a login form
            Assert.Equal(HttpStatusCode.Found, login.StatusCode);
            using var exchange = await keycloak.Http.PostAsync(keycloak.TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = "shweeain-mobile",
                ["code"] = Uri.UnescapeDataString(CodeParameter().Match(login.Headers.Location!.ToString()).Groups[1].Value),
                ["redirect_uri"] = RedirectUri,
                ["code_verifier"] = verifier,
            }));
            var raw = await exchange.Content.ReadAsStringAsync();
            Assert.True(exchange.IsSuccessStatusCode, raw);
            return JsonDocument.Parse(raw).RootElement.Clone();
        }

        static long AuthTime(JsonElement tokens) =>
            long.Parse(new JsonWebToken(tokens.GetProperty("access_token").GetString()).GetClaim("auth_time").Value, System.Globalization.CultureInfo.InvariantCulture);

        var first = await SignInOnceAsync(string.Empty);
        await Task.Delay(TimeSpan.FromSeconds(3));
        var second = await SignInOnceAsync("&prompt=login");
        Assert.True(AuthTime(second) >= AuthTime(first) + 2, $"{AuthTime(first)} -> {AuthTime(second)}");
        Assert.Equal(new JsonWebToken(first.GetProperty("access_token").GetString()).Subject, new JsonWebToken(second.GetProperty("access_token").GetString()).Subject);

        using var old = await keycloak.Http.PostAsync(keycloak.TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = "shweeain-mobile",
            ["refresh_token"] = first.GetProperty("refresh_token").GetString()!,
        }));
        // Known limit (K-167): both tokens belong to one Keycloak session, so an older refresh token is renewed as well.
        Assert.Equal(HttpStatusCode.OK, old.StatusCode);
        Assert.Equal(AuthTime(second), AuthTime(JsonDocument.Parse(await old.Content.ReadAsStringAsync()).RootElement));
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

    private static readonly string[] PasswordAction = ["UPDATE_PASSWORD"];
    private static readonly string[] HighestRole = ["super_admin"];

    /// <summary>What a stolen secret of the account service is worth (T-38, T-90), with the real scripts of the server.</summary>
    [Fact]
    public async Task The_account_admin_client_gives_no_roles_and_leaves_staff_alone_until_they_are_removed()
    {
        var (memberId, _, _) = await keycloak.CreateUserAsync();
        var (staffId, staffEmail, _) = await keycloak.CreateUserAsync();
        Assert.Contains("No role was given", await keycloak.ServerScriptAsync("add-staff.sh", expectedExit: 1, staffEmail, "moderator"));
        await keycloak.SetUpCodeAsync(staffId);
        Assert.Contains("Step 2 done", await keycloak.ServerScriptAsync("add-staff.sh", 0, staffEmail, "moderator"));
        var admin = keycloak.IdentityAdmin(keycloak.AccountAdminSecret);
        Assert.Contains("moderator", (await admin.RealmRolesAsync(staffId, CancellationToken.None))!);
        await Assert.ThrowsAsync<StaffAccountProtectedException>(() => admin.SetEnabledAsync(staffId, false, CancellationToken.None));
        await Assert.ThrowsAsync<StaffAccountProtectedException>(() => admin.SignOutEverywhereAsync(staffId, CancellationToken.None));
        await Assert.ThrowsAsync<StaffAccountProtectedException>(() => admin.DeleteUserAsync(staffId, CancellationToken.None));

        var role = await keycloak.RoleAsync("moderator");
        var group = await keycloak.GroupAsync("staff-accounts");
        async Task RefusedAsync(HttpMethod method, string path, object? body = null) =>
            Assert.Equal(HttpStatusCode.Forbidden, await keycloak.AsAccountServiceAsync(method, path, body));
        await RefusedAsync(HttpMethod.Post, $"/users/{memberId}/role-mappings/realm", new[] { role });
        await RefusedAsync(HttpMethod.Post, $"/users/{staffId}/role-mappings/realm", new[] { role });
        await RefusedAsync(HttpMethod.Delete, $"/users/{staffId}/groups/{group}");
        await RefusedAsync(HttpMethod.Put, $"/users/{memberId}/groups/{group}", new { });
        await RefusedAsync(HttpMethod.Put, $"/users/{staffId}/reset-password", new { type = "password", value = "Synthetic-only-1", temporary = false });
        await RefusedAsync(HttpMethod.Put, $"/users/{staffId}/execute-actions-email", PasswordAction);
        await RefusedAsync(HttpMethod.Post, $"/users/{staffId}/federated-identity/google", new { userId = "x", userName = "x" });
        foreach (var credential in (await keycloak.CredentialsAsync(staffId)).EnumerateArray())
        {
            await RefusedAsync(HttpMethod.Delete, $"/users/{staffId}/credentials/{credential.GetProperty("id").GetString()}");
        }

        await RefusedAsync(HttpMethod.Put, "", new { registrationAllowed = false });
        await RefusedAsync(HttpMethod.Get, "/clients");

        // An account it makes itself gets no role either, whatever it asks for.
        var made = "made-" + Guid.NewGuid().ToString("N")[..8] + "@example.test";
        await keycloak.AsAccountServiceAsync(HttpMethod.Post, "/users", new { username = made, email = made, enabled = true, realmRoles = HighestRole });
        if (await admin.FindByEmailAsync(made, CancellationToken.None) is { } madeId)
        {
            Assert.DoesNotContain("staff", (await admin.RealmRolesAsync(madeId, CancellationToken.None))!);
        }

        Assert.Contains("ordinary member", await keycloak.ServerScriptAsync("remove-staff.sh", 0, staffEmail));
        Assert.DoesNotContain("staff", (await admin.RealmRolesAsync(staffId, CancellationToken.None))!);
        await admin.SetEnabledAsync(staffId, false, CancellationToken.None);
        await admin.DeleteUserAsync(staffId, CancellationToken.None);
        Assert.False(await keycloak.UserExistsAsync(staffId));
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

        var address = await admin.EmailAsync(userId, CancellationToken.None);
        Assert.False(string.IsNullOrEmpty(address));
        Assert.Equal(userId, await admin.FindByEmailAsync(address!.ToUpperInvariant(), CancellationToken.None));
        Assert.Null(await admin.FindByEmailAsync(address[1..], CancellationToken.None)); // part of an address finds nobody
        Assert.Null(await admin.FindByEmailAsync("a+b&exact=false@example.test", CancellationToken.None));
        Assert.Null(await admin.EmailAsync(Guid.NewGuid(), CancellationToken.None));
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
    public async Task Only_old_registrations_nobody_confirmed_are_deleted()
    {
        var old = DateTimeOffset.UtcNow.AddDays(-8);
        var unconfirmed = await keycloak.CreateUnconfirmedAsync(old);
        var recent = await keycloak.CreateUnconfirmedAsync(DateTimeOffset.UtcNow.AddDays(-6));
        var suspended = await keycloak.CreateUnconfirmedAsync(old, enabled: false);
        var staff = await keycloak.CreateUnconfirmedAsync(old);
        await keycloak.AssignRealmRoleAsync(staff, "moderator");
        var confirmed = await keycloak.CreateUnconfirmedAsync(old, verified: true);
        IUnconfirmedAccounts accounts = keycloak.IdentityAdmin(keycloak.AccountAdminSecret);
        var before = DateTimeOffset.UtcNow.AddDays(-7);

        var listed = await accounts.ListAsync(before, CancellationToken.None);
        Assert.Contains(unconfirmed, listed);
        Assert.DoesNotContain(recent, listed);
        Assert.DoesNotContain(suspended, listed);
        Assert.DoesNotContain(confirmed, listed);

        // Deleting looks again, so somebody who confirmed in the meantime stays.
        Assert.True(await accounts.DeleteAsync(unconfirmed, before, CancellationToken.None));
        foreach (var kept in new[] { recent, suspended, staff, confirmed })
        {
            Assert.False(await accounts.DeleteAsync(kept, before, CancellationToken.None));
            Assert.True(await keycloak.UserExistsAsync(kept));
        }

        Assert.False(await keycloak.UserExistsAsync(unconfirmed));
        Assert.False(await accounts.DeleteAsync(unconfirmed, before, CancellationToken.None));
        Assert.NotEmpty(await keycloak.ClientCredentialsTokenAsync()); // the technical account still works
    }

    [Fact]
    public async Task Unconfirmed_registrations_are_found_on_every_page()
    {
        var made = new List<Guid>();
        for (var i = 0; i < 105; i++)
        {
            made.Add(await keycloak.CreateUnconfirmedAsync(DateTimeOffset.UtcNow.AddDays(-30)));
        }

        IUnconfirmedAccounts accounts = keycloak.IdentityAdmin(keycloak.AccountAdminSecret);
        var listed = await accounts.ListAsync(DateTimeOffset.UtcNow.AddDays(-20), CancellationToken.None);
        Assert.Empty(made.Except(listed));
    }

    [Fact]
    public async Task A_wrong_admin_client_secret_fails_loudly()
    {
        var (userId, _, _) = await keycloak.CreateUserAsync();
        await Assert.ThrowsAsync<IdentityProviderException>(() => keycloak.IdentityAdmin("wrong-secret-" + Guid.NewGuid()).DeleteUserAsync(userId, CancellationToken.None));
        Assert.True(await keycloak.UserExistsAsync(userId));
    }

    [Fact]
    public async Task The_admin_portal_refuses_staff_without_a_code_and_needs_one_set_up_through_a_link_and_its_tokens_alone_carry_administrative_roles()
    {
        var (userId, username, password) = await keycloak.CreateUserAsync();
        await keycloak.AssignRealmRoleAsync(userId, "moderator");
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        using var browser = new HttpClient(new CookieJar(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }));
        var authorize = $"{keycloak.Issuer}/protocol/openid-connect/auth?client_id=shweeain-admin&response_type=code&scope=openid"
            + $"&redirect_uri={Uri.EscapeDataString(AdminRedirectUri)}&code_challenge={challenge}&code_challenge_method=S256&state=a1";

        // Without an authenticator app the password alone is refused: no set-up page, no code (K-138).
        var page = await browser.GetStringAsync(new Uri(authorize));
        using (var refused = await browser.PostAsync(new Uri(WebUtility.HtmlDecode(FormAction().Match(page).Groups[1].Value)), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = username,
            ["password"] = password,
            ["credentialId"] = string.Empty,
        })))
        {
            Assert.False(refused.Headers.Location?.ToString().StartsWith(AdminRedirectUri, StringComparison.Ordinal) ?? false, "A code was issued without a one-time code.");
            var refusal = await FollowToPageAsync(browser, refused);
            Assert.DoesNotMatch(TotpSecret(), refusal);
            Assert.Contains("one-time code is not set up", PageText(refusal), StringComparison.Ordinal);
        }

        // A super administrator sends the set-up link; the person opens it (under supervision) and sets up the app.
        var secret = await EnrolAsync(userId, username);

        // Now the admin sign-in asks for the code (the next 30-second step, as a code is accepted once) and issues one.
        using var signIn = new HttpClient(new CookieJar(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }));
        var loginPage = await signIn.GetStringAsync(new Uri(authorize));
        using var login = await signIn.PostAsync(new Uri(WebUtility.HtmlDecode(FormAction().Match(loginPage).Groups[1].Value)), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = username,
            ["password"] = password,
            ["credentialId"] = string.Empty,
        }));
        var codePage = await FollowToPageAsync(signIn, login);
        Assert.Contains("name=\"otp\"", codePage, StringComparison.Ordinal);
        using var entered = await signIn.PostAsync(new Uri(WebUtility.HtmlDecode(FormAction().Match(codePage).Groups[1].Value)), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["otp"] = Totp(Encoding.UTF8.GetBytes(secret), DateTimeOffset.UtcNow.AddSeconds(30)),
        }));
        Assert.True(entered.StatusCode == HttpStatusCode.Found, PageText(await entered.Content.ReadAsStringAsync()));
        var location = entered.Headers.Location!.ToString();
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
        Assert.Equal(["moderator", "staff"], KeycloakClaims.RealmRoles(access.GetClaim("realm_access").Value).Order()); // administrative roles only; "staff" is the sign-in flows' marker and grants nothing

        await using var api = await StartApiAsync();
        using var client = api.GetTestClient();
        Assert.Equal("admin", await GetAsync(client, "/admin", adminToken, HttpStatusCode.OK));
        await GetAsync(client, "/own", adminToken, HttpStatusCode.Forbidden);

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
    public async Task Staff_without_a_code_cannot_set_one_up_with_the_password_through_the_app()
    {
        var (userId, username, password) = await keycloak.CreateUserAsync();
        await keycloak.AssignRealmRoleAsync(userId, "moderator");
        using var browser = Browser();
        using var login = await SubmitPasswordAsync(browser, MobileAuthorize("&kc_action=CONFIGURE_TOTP"), username, password);
        await AssertRefusedForStaffAsync(browser, login);
    }

    [Fact]
    public async Task Staff_without_a_code_cannot_set_one_up_through_a_session_from_before_they_became_staff()
    {
        var (userId, username, password) = await keycloak.CreateUserAsync();
        using var browser = Browser();
        using (var login = await SubmitPasswordAsync(browser, MobileAuthorize(), username, password))
        {
            Assert.StartsWith(RedirectUri, login.Headers.Location?.ToString() ?? string.Empty, StringComparison.Ordinal);
        }

        await keycloak.AssignRealmRoleAsync(userId, "support");
        using var action = await browser.GetAsync(new Uri(MobileAuthorize("&kc_action=CONFIGURE_TOTP")));
        await AssertRefusedForStaffAsync(browser, action);
    }

    [Fact]
    public async Task Staff_with_a_code_need_it_in_the_app_too_and_get_member_roles_only()
    {
        var (userId, username, password) = await keycloak.CreateUserAsync();
        await keycloak.AssignRealmRoleAsync(userId, "moderator");
        var secret = await EnrolAsync(userId, username);

        using var browser = Browser();
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        using var login = await SubmitPasswordAsync(browser, MobileAuthorize(verifier: verifier), username, password);
        var codePage = await FollowToPageAsync(browser, login);
        Assert.Contains("name=\"otp\"", codePage, StringComparison.Ordinal);
        using var entered = await browser.PostAsync(new Uri(WebUtility.HtmlDecode(FormAction().Match(codePage).Groups[1].Value)), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["otp"] = Totp(Encoding.UTF8.GetBytes(secret), DateTimeOffset.UtcNow.AddSeconds(30)),
        }));
        var location = entered.Headers.Location?.ToString() ?? PageText(await entered.Content.ReadAsStringAsync());
        Assert.StartsWith(RedirectUri, location, StringComparison.Ordinal);
        using var exchange = await keycloak.Http.PostAsync(keycloak.TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = "shweeain-mobile",
            ["code"] = Uri.UnescapeDataString(CodeParameter().Match(location).Groups[1].Value),
            ["redirect_uri"] = RedirectUri,
            ["code_verifier"] = verifier,
        }));
        var raw = await exchange.Content.ReadAsStringAsync();
        Assert.True(exchange.IsSuccessStatusCode, raw);
        var token = JsonDocument.Parse(raw).RootElement.GetProperty("access_token").GetString()!;
        Assert.Equal(["user"], KeycloakClaims.RealmRoles(new JsonWebToken(token).GetClaim("realm_access").Value));

        await using var api = await StartApiAsync();
        using var client = api.GetTestClient();
        await GetAsync(client, "/admin", token, HttpStatusCode.Forbidden);

        // A new request in the same browser asks staff for the code again, so an open session is not enough.
        using var again = await browser.GetAsync(new Uri(MobileAuthorize("&kc_action=CONFIGURE_TOTP")));
        Assert.Contains("name=\"otp\"", await FollowToPageAsync(browser, again), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_members_can_reset_a_password_by_email(bool staff)
    {
        var (userId, username, _) = await keycloak.CreateUserAsync();
        if (staff)
        {
            await keycloak.AssignRealmRoleAsync(userId, "admin");
        }

        using var browser = Browser();
        var login = await browser.GetStringAsync(new Uri(MobileAuthorize()));
        var forgot = await browser.GetStringAsync(new Uri(new Uri(keycloak.BaseUrl), WebUtility.HtmlDecode(ForgotPasswordLink().Match(login).Groups[1].Value)));
        using var asked = await browser.PostAsync(new Uri(new Uri(keycloak.BaseUrl), WebUtility.HtmlDecode(AnyFormAction().Match(forgot).Groups[1].Value)), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = username,
        }));
        await FollowToPageAsync(browser, asked);

        // The page after the form is the same for both, so nobody learns who is staff; the link then refuses staff.
        using var opened = await browser.GetAsync(new Uri(await keycloak.ActionLinkSentToAsync(username)));
        if (staff)
        {
            await AssertRefusedForStaffAsync(browser, opened);
        }
        else
        {
            Assert.Contains("name=\"password-new\"", await FollowToPageAsync(browser, opened), StringComparison.Ordinal);
        }
    }

    private static HttpClient Browser() => new(new CookieJar(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }));

    private string MobileAuthorize(string extra = "", string? verifier = null) =>
        $"{keycloak.Issuer}/protocol/openid-connect/auth?client_id=shweeain-mobile&response_type=code&scope=openid&redirect_uri={Uri.EscapeDataString(RedirectUri)}"
        + $"&code_challenge={Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier ?? Base64Url(RandomNumberGenerator.GetBytes(32)))))}&code_challenge_method=S256&state=s1{extra}";

    private static async Task<HttpResponseMessage> SubmitPasswordAsync(HttpClient browser, string authorize, string username, string password)
    {
        var page = await browser.GetStringAsync(new Uri(authorize));
        return await browser.PostAsync(new Uri(WebUtility.HtmlDecode(FormAction().Match(page).Groups[1].Value)), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = username,
            ["password"] = password,
            ["credentialId"] = string.Empty,
        }));
    }

    /// <summary>No sign-in code, no authenticator set-up and no new password: only the refusal.</summary>
    private static async Task AssertRefusedForStaffAsync(HttpClient browser, HttpResponseMessage response)
    {
        Assert.False(response.Headers.Location?.ToString().StartsWith(RedirectUri, StringComparison.Ordinal) ?? false, "Staff without a one-time code were signed in.");
        var page = await FollowToPageAsync(browser, response);
        Assert.False(TotpSecret().IsMatch(page), "Staff were offered to set up an authenticator app with the password alone.");
        Assert.DoesNotContain("name=\"password-new\"", page, StringComparison.Ordinal);
        Assert.Contains("Ask a super administrator", PageText(page), StringComparison.Ordinal);
    }

    /// <summary>A super administrator sends the set-up link; the person opens it and sets up the authenticator app. Returns its secret.</summary>
    private async Task<string> EnrolAsync(Guid userId, string username)
    {
        await keycloak.SendOneTimeCodeSetupLinkAsync(userId);
        var link = await keycloak.ActionLinkSentToAsync(username);
        using var setupBrowser = new HttpClient(new CookieJar(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }));
        var setup = await FollowToPageAsync(setupBrowser, await setupBrowser.GetAsync(new Uri(link)));
        if (!TotpSecret().IsMatch(setup) && ProceedLink().Match(setup) is { Success: true } proceed)
        {
            setup = await FollowToPageAsync(setupBrowser, await setupBrowser.GetAsync(new Uri(new Uri(keycloak.BaseUrl), WebUtility.HtmlDecode(proceed.Groups[1].Value))));
        }

        var secret = WebUtility.HtmlDecode(TotpSecret().Match(setup).Groups[1].Value);
        Assert.False(string.IsNullOrEmpty(secret), "The authenticator set-up page was not shown: " + PageText(setup));
        using (var configured = await setupBrowser.PostAsync(new Uri(new Uri(keycloak.BaseUrl), WebUtility.HtmlDecode(AnyFormAction().Match(setup).Groups[1].Value)), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["totp"] = Totp(Encoding.UTF8.GetBytes(secret), DateTimeOffset.UtcNow),
            ["totpSecret"] = secret,
            ["userLabel"] = "test phone",
            ["mode"] = "manual",
        })))
        {
            var done = await FollowToPageAsync(setupBrowser, configured);
            Assert.DoesNotMatch(TotpSecret(), done);
        }

        return secret;
    }

    [Fact]
    public async Task A_new_person_signs_in_with_Google_without_a_password_and_can_confirm_and_delete()
    {
        var email = await keycloak.CreateGooglePersonAsync();
        using var browser = Browser();
        var first = await TokensAsync(browser, email, string.Empty);
        var access = new JsonWebToken(first.GetProperty("access_token").GetString());
        var userId = Guid.Parse(access.Subject);
        Assert.Equal(["user"], KeycloakClaims.RealmRoles(access.GetClaim("realm_access").Value));
        var user = await keycloak.UserAsync(userId);
        Assert.Equal(email, user.GetProperty("email").GetString());
        Assert.True(user.GetProperty("emailVerified").GetBoolean());

        // The export and the deletion ask for a recent sign-in: Google counts, a password does not exist.
        await Task.Delay(TimeSpan.FromSeconds(2));
        var second = new JsonWebToken((await TokensAsync(browser, email, "&prompt=login")).GetProperty("access_token").GetString());
        Assert.Equal(access.Subject, second.Subject);
        Assert.True(AuthTime(second) > AuthTime(access));

        await keycloak.IdentityAdmin(keycloak.AccountAdminSecret).DeleteUserAsync(userId, CancellationToken.None);
        Assert.False(await keycloak.UserExistsAsync(userId));

        static long AuthTime(JsonWebToken token) => long.Parse(token.GetClaim("auth_time").Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Google_with_the_address_of_an_account_gets_in_only_after_the_link_in_the_email()
    {
        var (userId, username, password) = await keycloak.CreateUserAsync();
        await keycloak.CreateGooglePersonAsync(username);
        using var browser = Browser();
        using var answer = await GoogleAsync(browser, MobileAuthorize("&ui_locales=my"), username);
        var page = await answer.Content.ReadAsStringAsync();
        Assert.Contains("အကောင့် ရှိပြီးသား ဖြစ်ပါသည်", PageText(page), StringComparison.Ordinal);
        Assert.Equal(0, await keycloak.LinkCountAsync(userId));

        using var asked = await browser.PostAsync(new Uri(new Uri(keycloak.BaseUrl), WebUtility.HtmlDecode(AnyFormAction().Match(page).Groups[1].Value)), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["submitAction"] = "linkAccount",
        }));
        var sent = await FollowToPageAsync(browser, asked);
        Assert.Contains("သင့်အီးမေးလ်ကို စစ်ဆေးပါ", PageText(sent), StringComparison.Ordinal);
        Assert.Contains(username, PageText(sent), StringComparison.Ordinal);
        Assert.Contains("id=\"link-continue\"", sent, StringComparison.Ordinal);
        Assert.Contains("id=\"link-not-yet\"", sent, StringComparison.Ordinal);
        Assert.Equal(0, await keycloak.LinkCountAsync(userId));

        using var opened = await browser.GetAsync(new Uri(await keycloak.ActionLinkSentToAsync(username)));
        using var done = await FollowAsync(browser, opened);
        Assert.StartsWith(RedirectUri, done.Headers.Location?.ToString() ?? PageText(await done.Content.ReadAsStringAsync()), StringComparison.Ordinal);
        Assert.Equal(1, await keycloak.LinkCountAsync(userId));

        // Both ways lead to the same account now.
        using var later = Browser();
        Assert.Equal(userId.ToString(), new JsonWebToken((await TokensAsync(later, username, string.Empty)).GetProperty("access_token").GetString()).Subject);
        Assert.Equal(userId.ToString(), new JsonWebToken((await SignInAsync(username, password)).GetProperty("access_token").GetString()).Subject);
    }

    /// <summary>The page about the e-mail has one button for the password; Keycloak's "Try another way" was taken for a failure.</summary>
    [Fact]
    public async Task Google_with_the_address_of_an_account_can_be_connected_with_the_password()
    {
        var (userId, username, password) = await keycloak.CreateUserAsync();
        await keycloak.CreateGooglePersonAsync(username);
        using var browser = Browser();
        using var answer = await GoogleAsync(browser, MobileAuthorize("&ui_locales=en"), username);
        async Task<HttpResponseMessage> SendAsync(string page, Dictionary<string, string> fields) => await FollowAsync(browser, await browser.PostAsync(
            new Uri(new Uri(keycloak.BaseUrl), WebUtility.HtmlDecode(AnyFormAction().Match(page).Groups[1].Value)), new FormUrlEncodedContent(fields)));

        using var asked = await SendAsync(await answer.Content.ReadAsStringAsync(), new() { ["submitAction"] = "linkAccount" });
        var sent = await asked.Content.ReadAsStringAsync();
        Assert.Contains("Check your email", PageText(sent), StringComparison.Ordinal);
        using var chosen = await SendAsync(sent, new() { ["authenticationExecution"] = PasswordWay().Match(sent).Groups[1].Value });
        var form = await chosen.Content.ReadAsStringAsync();

        using var wrong = await SendAsync(form, new() { ["username"] = username, ["password"] = "wrong-" + password });
        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        Assert.Equal(0, await keycloak.LinkCountAsync(userId));

        using var done = await SendAsync(await wrong.Content.ReadAsStringAsync(), new() { ["username"] = username, ["password"] = password });
        Assert.StartsWith(RedirectUri, done.Headers.Location?.ToString() ?? PageText(await done.Content.ReadAsStringAsync()), StringComparison.Ordinal);
        Assert.Equal(1, await keycloak.LinkCountAsync(userId));
    }

    [Fact]
    public async Task Google_does_not_get_staff_around_the_code_and_does_not_let_suspended_people_in()
    {
        var (staffId, staff, _) = await keycloak.CreateUserAsync();
        await keycloak.LinkAsync(staffId, await keycloak.CreateGooglePersonAsync(staff));
        await keycloak.AssignRealmRoleAsync(staffId, "moderator");
        using (var browser = Browser())
        {
            using var refused = await GoogleAsync(browser, MobileAuthorize(), staff);
            await AssertRefusedForStaffAsync(browser, refused);
        }

        await EnrolAsync(staffId, staff);
        using (var browser = Browser())
        {
            using var code = await GoogleAsync(browser, MobileAuthorize(), staff);
            Assert.Contains("name=\"otp\"", await code.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        var (memberId, member, _) = await keycloak.CreateUserAsync();
        await keycloak.LinkAsync(memberId, await keycloak.CreateGooglePersonAsync(member));
        await keycloak.IdentityAdmin(keycloak.AccountAdminSecret).SetEnabledAsync(memberId, false, CancellationToken.None);
        using (var browser = Browser())
        {
            using var suspended = await GoogleAsync(browser, MobileAuthorize(), member);
            Assert.Contains(KeycloakFixture.SupportEmail, PageText(await suspended.Content.ReadAsStringAsync()), StringComparison.Ordinal);
        }
    }

    /// <summary>"Sign in with Google" on the sign-in page, then the stand-in's own sign-in page unless it still knows the person.</summary>
    private async Task<HttpResponseMessage> GoogleAsync(HttpClient browser, string authorize, string email)
    {
        var page = await browser.GetStringAsync(new Uri(authorize));
        var button = WebUtility.HtmlDecode(BrokerLink().Match(page).Groups[1].Value);
        Assert.False(string.IsNullOrEmpty(button), "No Google button: " + PageText(page));
        var answer = await FollowAsync(browser, await browser.GetAsync(new Uri(new Uri(keycloak.BaseUrl), button)));
        if (answer.StatusCode != HttpStatusCode.OK)
        {
            return answer;
        }

        var action = WebUtility.HtmlDecode(FormAction().Match(await answer.Content.ReadAsStringAsync()).Groups[1].Value);
        Assert.Contains("/realms/standin/", action, StringComparison.Ordinal);
        return await FollowAsync(browser, await browser.PostAsync(new Uri(action), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = email,
            ["password"] = KeycloakFixture.GooglePassword,
        })));
    }

    private async Task<JsonElement> TokensAsync(HttpClient browser, string email, string extra)
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        using var answer = await GoogleAsync(browser, MobileAuthorize(extra, verifier), email);
        var location = answer.Headers.Location?.ToString() ?? PageText(await answer.Content.ReadAsStringAsync());
        Assert.StartsWith(RedirectUri, location, StringComparison.Ordinal);
        using var exchange = await keycloak.Http.PostAsync(keycloak.TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = "shweeain-mobile",
            ["code"] = Uri.UnescapeDataString(CodeParameter().Match(location).Groups[1].Value),
            ["redirect_uri"] = RedirectUri,
            ["code_verifier"] = verifier,
        }));
        var raw = await exchange.Content.ReadAsStringAsync();
        Assert.True(exchange.IsSuccessStatusCode, raw);
        return JsonDocument.Parse(raw).RootElement.Clone();
    }

    /// <summary>Follows redirects until a page or the way back to the app.</summary>
    private static async Task<HttpResponseMessage> FollowAsync(HttpClient browser, HttpResponseMessage response)
    {
        for (var i = 0; i < 12 && response.StatusCode is HttpStatusCode.Found or HttpStatusCode.SeeOther && response.Headers.Location!.Scheme == Uri.UriSchemeHttp; i++)
        {
            response = await browser.GetAsync(response.Headers.Location);
        }

        return response;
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

    [Theory]
    [InlineData("my", "သင့်အကောင့်သို့ ဝင်ပါ")]
    [InlineData("en", "Sign in to your account")]
    public async Task The_sign_in_page_follows_the_language_of_the_app(string language, string title)
    {
        using var browser = Browser();
        var page = await browser.GetStringAsync(new Uri(MobileAuthorize("&ui_locales=" + language)));

        Assert.Contains($"lang=\"{language}\"", page, StringComparison.Ordinal);
        Assert.Contains(title, PageText(page), StringComparison.Ordinal);
        Assert.Contains("css/toheain-4.css", page, StringComparison.Ordinal);
        Assert.Matches("<link rel=\"icon\"[^>]*/img/favicon-2\\.ico\"", page);
        foreach (var name in (string[])["English", "မြန်မာ"])
        {
            Assert.Contains(name, PageText(page), StringComparison.Ordinal);
        }
    }

    /// <summary>ADR-0025: a suspended person reads where to write, but only after the right password; nobody else sees the address.</summary>
    [Theory]
    [InlineData("my", "30 ရက်အတွင်း")]
    [InlineData("en", "write to us within 30 days")]
    public async Task A_suspended_person_reads_where_to_appeal(string language, string text)
    {
        var (userId, username, password) = await keycloak.CreateUserAsync();
        await keycloak.IdentityAdmin(keycloak.AccountAdminSecret).SetEnabledAsync(userId, false, CancellationToken.None);
        async Task<string> TryAsync(string typed)
        {
            using var browser = Browser();
            using var response = await SubmitPasswordAsync(browser, MobileAuthorize("&ui_locales=" + language), username, typed);
            return PageText(await FollowToPageAsync(browser, response));
        }

        var refused = await TryAsync(password);
        Assert.Contains(text, refused, StringComparison.Ordinal);
        Assert.Contains(KeycloakFixture.SupportEmail, refused, StringComparison.Ordinal);
        Assert.DoesNotContain(KeycloakFixture.SupportEmail, await TryAsync("wrong-" + password), StringComparison.Ordinal);
    }

    /// <summary>People can read the privacy notice in their language before they register (PDPA).</summary>
    [Theory]
    [InlineData("my", "ကိုယ်ရေးအချက်အလက် မူဝါဒ", "အသုံးပြုမှု စည်းကမ်းချက်များ")]
    [InlineData("en", "Privacy notice", "Terms of use")]
    public async Task Sign_in_and_registration_link_to_the_privacy_notice_and_the_terms(string language, string text, string terms)
    {
        using var browser = Browser();
        var login = await browser.GetStringAsync(new Uri(MobileAuthorize("&ui_locales=" + language)));
        var registration = await browser.GetStringAsync(new Uri(new Uri(keycloak.BaseUrl), WebUtility.HtmlDecode(RegistrationLink().Match(login).Groups[1].Value)));
        foreach (var page in (string[])[login, registration])
        {
            Assert.Contains($"href=\"https://site.example/{language}/privacy\"", page, StringComparison.Ordinal);
            Assert.Contains(text, PageText(page), StringComparison.Ordinal);
            Assert.Contains($"href=\"https://site.example/{language}/terms\"", page, StringComparison.Ordinal);
            Assert.Contains(terms, PageText(page), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Registering_in_Myanmar_shows_errors_and_sends_the_email_in_Myanmar()
    {
        using var browser = Browser();
        var root = new Uri(keycloak.BaseUrl);
        var login = await browser.GetStringAsync(new Uri(MobileAuthorize("&ui_locales=my")));
        var form = await browser.GetStringAsync(new Uri(root, WebUtility.HtmlDecode(RegistrationLink().Match(login).Groups[1].Value)));
        var email = $"synthetic-{Guid.NewGuid():N}@example.test";
        var fields = new Dictionary<string, string> { ["email"] = email, ["firstName"] = "Synthetic" };
        using var refused = await browser.PostAsync(new Uri(root, WebUtility.HtmlDecode(AnyFormAction().Match(form).Groups[1].Value)), new FormUrlEncodedContent(fields));
        var again = await FollowToPageAsync(browser, refused);
        Assert.Contains("ဤအကွက်ကို ဖြည့်ပါ။", PageText(again), StringComparison.Ordinal);

        fields["lastName"] = "Member";
        using var accepted = await browser.PostAsync(new Uri(root, WebUtility.HtmlDecode(AnyFormAction().Match(again).Groups[1].Value)), new FormUrlEncodedContent(fields));
        Assert.Contains(email, PageText(await FollowToPageAsync(browser, accepted)), StringComparison.Ordinal);

        // The link leads to the page for the first password, still in Myanmar.
        var link = await keycloak.ActionLinkSentToAsync(email);
        using var search = await keycloak.Http.GetAsync(new Uri($"{keycloak.MailpitUrl}/api/v1/search?query={Uri.EscapeDataString("to:" + email)}"));
        Assert.Equal("အီးမေးလ်လိပ်စာ အတည်ပြုရန်", JsonDocument.Parse(await search.Content.ReadAsStringAsync()).RootElement.GetProperty("messages")[0].GetProperty("Subject").GetString());
        using var opened = await browser.GetAsync(new Uri(link));
        var password = await FollowToPageAsync(browser, opened);
        Assert.Contains("name=\"password-new\"", password, StringComparison.Ordinal);
        Assert.Contains("စကားဝှက် သတ်မှတ်ရန်", PageText(password), StringComparison.Ordinal);
    }

    /// <summary>A Keycloak update that renames a text or changes its placeholders fails here instead of on the page.</summary>
    [Theory]
    [InlineData("login")]
    [InlineData("email")]
    public async Task Myanmar_texts_match_the_standard_texts_of_this_Keycloak(string kind)
    {
        var standard = Messages(await keycloak.StandardMessagesAsync(kind));
        foreach (var (key, text) in Messages(await File.ReadAllTextAsync(Path.Combine(KeycloakFixture.ThemeDirectory, kind, "messages", "messages_en.properties"))))
        {
            standard[key] = text; // our own English texts
        }

        var myanmar = Messages(await File.ReadAllTextAsync(Path.Combine(KeycloakFixture.ThemeDirectory, kind, "messages", "messages_my.properties")));
        Assert.True(myanmar.Count > 20);
        foreach (var (key, text) in myanmar.Where(m => !m.Key.StartsWith("locale_", StringComparison.Ordinal) && m.Key != "languages"))
        {
            Assert.True(standard.TryGetValue(key, out var english), $"Keycloak has no text '{key}'.");
            if (!key.StartsWith("linkExpirationFormatter", StringComparison.Ordinal)) // English chooses singular or plural by the number
            {
                Assert.True(Placeholders(english).SetEquals(Placeholders(text)), $"'{key}' has other placeholders than the English text.");
            }

            Assert.Matches("[\u1000-\u109F]", text);
            Assert.DoesNotContain("'", text, StringComparison.Ordinal); // MessageFormat would swallow it
        }

        static Dictionary<string, string> Messages(string file) => file.Split('\n')
            .Where(l => l.Contains('=', StringComparison.Ordinal) && !l.StartsWith('#'))
            .Select(l => l.TrimEnd('\r').Split('=', 2))
            .GroupBy(p => p[0].Trim(), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Last()[1], StringComparer.Ordinal);

        static HashSet<string> Placeholders(string text) => [.. System.Text.RegularExpressions.Regex.Matches(text, @"\{(\d+)").Select(m => m.Groups[1].Value)];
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
        private readonly Dictionary<(string Name, string Path), string> _cookies = []; // by path: every realm has its own

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var sent = _cookies.Where(c => request.RequestUri!.AbsolutePath.StartsWith(c.Key.Path, StringComparison.Ordinal)).ToList();
            if (sent.Count > 0)
            {
                request.Headers.Add("Cookie", string.Join("; ", sent.Select(c => $"{c.Key.Name}={c.Value}")));
            }

            var response = await base.SendAsync(request, cancellationToken);
            if (response.Headers.TryGetValues("Set-Cookie", out var values))
            {
                foreach (var cookie in values)
                {
                    var pair = cookie.Split(';', 2)[0];
                    var at = pair.IndexOf('=', StringComparison.Ordinal);
                    var (name, value) = (pair[..at].Trim(), pair[(at + 1)..].Trim());
                    var path = Regex.Match(cookie, "(?i);\\s*path=([^;]+)") is { Success: true } found ? found.Groups[1].Value.Trim() : "/";
                    if (value.Length == 0 || cookie.Contains("Max-Age=0", StringComparison.OrdinalIgnoreCase))
                    {
                        _cookies.Remove((name, path));
                    }
                    else
                    {
                        _cookies[(name, path)] = value;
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

    [GeneratedRegex("href=\"([^\"]*/login-actions/reset-credentials[^\"]*)\"")]
    private static partial Regex ForgotPasswordLink();

    [GeneratedRegex("action=\"([^\"]*/login-actions/[^\"]*)\"")]
    private static partial Regex AnyFormAction();

    [GeneratedRegex("href=\"([^\"]*/broker/google-standin/login[^\"]*)\"")]
    private static partial Regex BrokerLink();

    [GeneratedRegex("name=\"authenticationExecution\" value=\"([^\"]+)\"")]
    private static partial Regex PasswordWay();

    [GeneratedRegex("name=\"totpSecret\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TotpSecret();

    [GeneratedRegex("href=\"([^\"]*/login-actions/[^\"]*)\"")]
    private static partial Regex ProceedLink();

    [GeneratedRegex("[?&]code=([^&]+)")]
    private static partial Regex CodeParameter();
}

/// <summary>One Keycloak container with the checked-in realm imported, for all tests of <see cref="KeycloakTests"/>.</summary>
public sealed class KeycloakFixture : IAsyncLifetime
{
    public const string Image = "quay.io/keycloak/keycloak:26.8.4-2";
    private const int HttpPort = 8080;

    private readonly string _adminPassword = "admin-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
    private const int MailpitPort = 8025;
    private INetwork? _network;
    private IContainer? _container;
    private IContainer? _mailpit;

    public FakeApple Apple { get; } = new();

    public string AccountAdminSecret { get; } = "secret-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public string AdminPortalSecret { get; } = "portal-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public HttpClient Http { get; } = new();

    /// <summary>The Myanmar sign-in pages and e-mails, mounted as in Docker Compose.</summary>
    public const string SupportEmail = "appeals@example.test";

    public static string ThemeDirectory => Path.Combine(DatabaseFixture.RepositoryRoot, "infrastructure", "keycloak-themes", "shweeain");

    /// <summary>Keycloak's own English texts (<c>login</c> or <c>email</c>), from the themes archive in the image.</summary>
    public async Task<string> StandardMessagesAsync(string kind)
    {
        var listing = await _container!.ExecAsync(["sh", "-c", "ls /opt/keycloak/lib/lib/main/org.keycloak.keycloak-themes-[0-9]*.jar"]);
        using var jar = new System.IO.Compression.ZipArchive(new MemoryStream(await _container.ReadFileAsync(listing.Stdout.Trim())));
        using var reader = new StreamReader(jar.GetEntry($"theme/base/{kind}/messages/messages_en.properties")!.Open(), Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    public string BaseUrl => $"http://{_container!.Hostname}:{_container.GetMappedPublicPort(HttpPort)}";

    public string Issuer => BaseUrl + "/realms/shweeain";

    public Uri TokenEndpoint => new(Issuer + "/protocol/openid-connect/token");

    /// <summary>The mail catcher the realm sends to (host <c>mailpit</c>, as in Docker Compose).</summary>
    public string MailpitUrl => $"http://{_mailpit!.Hostname}:{_mailpit.GetMappedPublicPort(MailpitPort)}";

    public async Task InitializeAsync()
    {
        _network = new NetworkBuilder().Build();
        await _network.CreateAsync();
        _mailpit = new ContainerBuilder("axllent/mailpit:v1.35.1")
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
            .WithEnvironment("SHWEEAIN_SUPPORT_EMAIL", SupportEmail)
            .WithEnvironment("SHWEEAIN_WEBSITE_URL", "https://site.example")
            .WithEnvironment("SHWEEAIN_ADMIN_CLIENT_SECRET", AdminPortalSecret)
            .WithResourceMapping(
                File.ReadAllBytes(Path.Combine(DatabaseFixture.RepositoryRoot, "infrastructure", "keycloak", "shweeain-realm.json")),
                FilePath.Of("/opt/keycloak/data/import/shweeain-realm.json"))
            .WithResourceMapping(DirectoryPath.Of(ThemeDirectory), DirectoryPath.Of("/opt/keycloak/themes/shweeain"))
            .WithResourceMapping(
                File.ReadAllBytes(Path.Combine(DatabaseFixture.RepositoryRoot, "infrastructure", "keycloak-providers", "apple-identity-provider-1.18.0.jar")),
                FilePath.Of("/opt/keycloak/providers/apple-identity-provider.jar"))
            .WithResourceMapping(
                File.ReadAllBytes(Path.Combine(DatabaseFixture.RepositoryRoot, "infrastructure", "keycloak-providers", "end-apple-sign-in-1.0.0.jar")),
                FilePath.Of("/opt/keycloak/providers/end-apple-sign-in.jar"))
            .WithEnvironment("SHWEEAIN_APPLE_SERVICES_ID", FakeApple.ServicesId)
            .WithEnvironment("SHWEEAIN_APPLE_TEAM_ID", FakeApple.TeamId)
            .WithEnvironment("SHWEEAIN_APPLE_KEY_ID", FakeApple.KeyId)
            .WithEnvironment("SHWEEAIN_APPLE_PRIVATE_KEY", Apple.PrivateKey)
            // Keycloak's calls to Apple end at the stand-in.
            .WithResourceMapping(Encoding.ASCII.GetBytes(Apple.CertificatePem), FilePath.Of("/opt/keycloak/conf/truststores/fake-apple.pem"))
            .WithExtraHost("fake-apple", "host-gateway")
            .WithEnvironment("KC_SPI_CONNECTIONS_HTTP_CLIENT__DEFAULT__PROXY_MAPPINGS", $@"appleid\.apple\.com;http://fake-apple:{Apple.Port}")
            .WithPortBinding(HttpPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(HttpPort).ForPath("/realms/shweeain/.well-known/openid-configuration")))
            .Build();
        await _container.StartAsync();
        await RunInsideAsync(await File.ReadAllTextAsync(Path.Combine(DatabaseFixture.RepositoryRoot, "infrastructure", "keycloak", "limit-account-admin.sh")), 0);
        await AddGoogleStandInAsync();
    }

    /// <summary>The part of a server script that runs inside the Keycloak container.</summary>
    public async Task<string> ServerScriptAsync(string name, int expectedExit, params string[] arguments)
    {
        var text = await File.ReadAllTextAsync(Path.Combine(DatabaseFixture.RepositoryRoot, "infrastructure", "server", name));
        return await RunInsideAsync(text.Split("<<'INSIDE'\n")[1].Split("\nINSIDE")[0], expectedExit, arguments);
    }

    private async Task<string> RunInsideAsync(string script, int expectedExit, params string[] arguments)
    {
        var result = await _container!.ExecAsync(["bash", "-c", script, "script", .. arguments]);
        Assert.True(result.ExitCode == expectedExit, $"{result.ExitCode}: {result.Stdout}{result.Stderr}");
        return result.Stdout + result.Stderr;
    }

    public Task<JsonElement> CredentialsAsync(Guid userId) => GetAsync($"/shweeain/users/{userId}/credentials");

    public Task<JsonElement> RoleAsync(string name) => GetAsync("/shweeain/roles/" + name);

    public async Task<string> GroupAsync(string name) => (await GetAsync($"/shweeain/groups?exact=true&search={name}"))[0].GetProperty("id").GetString()!;

    /// <summary>Gives the account a one-time code generator, as if its owner had set one up.</summary>
    public async Task SetUpCodeAsync(Guid userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, new Uri($"{BaseUrl}/admin/realms/shweeain/users/{userId}"))
        {
            Content = JsonContent.Create(new
            {
                credentials = new[]
                {
                    new
                    {
                        type = "otp",
                        userLabel = "synthetic",
                        secretData = """{"value":"synthetic-only-secret"}""",
                        credentialData = """{"subType":"totp","digits":6,"counter":0,"period":30,"algorithm":"HmacSHA1"}""",
                    },
                },
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await MasterAdminTokenAsync());
        using var response = await Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    /// <summary>A call to the admin API with the token of the account service.</summary>
    public async Task<HttpStatusCode> AsAccountServiceAsync(HttpMethod method, string path, object? body)
    {
        using var request = new HttpRequestMessage(method, new Uri($"{BaseUrl}/admin/realms/shweeain{path}"));
        request.Content = body is null ? null : JsonContent.Create(body);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await ClientCredentialsTokenAsync());
        using var response = await Http.SendAsync(request);
        return response.StatusCode;
    }

    public const string GooglePassword = "Synthetic-only-12345";

    /// <summary>
    /// A second realm in the place of Google, with the flows the checked-in realm sets for the real one. Google's own
    /// addresses are fixed in Keycloak, so the real provider cannot be tried without Google.
    /// </summary>
    private async Task AddGoogleStandInAsync()
    {
        using var realm = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(DatabaseFixture.RepositoryRoot, "infrastructure", "keycloak", "shweeain-realm.json")));
        var google = realm.RootElement.GetProperty("identityProviders").EnumerateArray().Single(p => p.GetProperty("alias").GetString() == "google");
        await PostAsync("", new { realm = "standin", enabled = true, sslRequired = "none" });
        await PostAsync("/standin/clients", new { clientId = "toheain", secret = "synthetic", publicClient = false, fullScopeAllowed = false, redirectUris = new[] { BaseUrl + "/realms/shweeain/broker/google-standin/endpoint" } });
        var inside = $"http://localhost:{HttpPort}/realms/standin/protocol/openid-connect";
        await PostAsync("/shweeain/identity-provider/instances", new
        {
            alias = "google-standin",
            displayName = "Google",
            providerId = "oidc",
            enabled = true,
            trustEmail = google.GetProperty("trustEmail").GetBoolean(),
            firstBrokerLoginFlowAlias = google.GetProperty("firstBrokerLoginFlowAlias").GetString(),
            postBrokerLoginFlowAlias = google.GetProperty("postBrokerLoginFlowAlias").GetString(),
            config = new Dictionary<string, string>
            {
                ["clientId"] = "toheain",
                ["clientSecret"] = "synthetic",
                ["clientAuthMethod"] = "client_secret_post",
                ["authorizationUrl"] = BaseUrl + "/realms/standin/protocol/openid-connect/auth",
                ["tokenUrl"] = inside + "/token",
                ["jwksUrl"] = inside + "/certs",
                ["useJwksUrl"] = "true",
                ["validateSignature"] = "true",
                ["issuer"] = BaseUrl + "/realms/standin",
                ["disableUserInfo"] = "true",
                ["defaultScope"] = "openid profile email",
                ["syncMode"] = "IMPORT",
            },
        });
    }

    /// <summary>A registration of another day, by default never confirmed.</summary>
    public async Task<Guid> CreateUnconfirmedAsync(DateTimeOffset registered, bool enabled = true, bool verified = false)
    {
        var email = "registered-" + Guid.NewGuid().ToString("N")[..10] + "@example.test";
        await PostAsync("/shweeain/users", new { username = email, email, enabled, emailVerified = verified, createdTimestamp = registered.ToUnixTimeMilliseconds() });
        var user = (await GetAsync($"/shweeain/users?exact=true&username={Uri.EscapeDataString(email)}"))[0];
        Assert.Equal(registered.ToUnixTimeMilliseconds(), user.GetProperty("createdTimestamp").GetInt64());
        return user.GetProperty("id").GetGuid();
    }

    /// <summary>Somebody with an account at the stand-in for Google. Returns the e-mail address.</summary>
    public async Task<string> CreateGooglePersonAsync(string? email = null)
    {
        email ??= "google-" + Guid.NewGuid().ToString("N")[..10] + "@example.test";
        await PostAsync("/standin/users", new
        {
            username = email,
            email,
            firstName = "Synthetic",
            lastName = "Person",
            enabled = true,
            emailVerified = true,
            credentials = new[] { new { type = "password", value = GooglePassword, temporary = false } },
        });
        return email;
    }

    /// <summary>Connects an account with the person at the stand-in, as after the confirmation by e-mail.</summary>
    public async Task LinkAsync(Guid userId, string email)
    {
        var person = (await GetAsync($"/standin/users?exact=true&username={Uri.EscapeDataString(email)}"))[0].GetProperty("id").GetString();
        await PostAsync($"/shweeain/users/{userId}/federated-identity/google-standin", new { userId = person, userName = email });
    }

    public async Task<int> LinkCountAsync(Guid userId) => (await GetAsync($"/shweeain/users/{userId}/federated-identity")).GetArrayLength();

    /// <summary>Links the account to another provider, as Keycloak did before it kept tokens.</summary>
    public Task LinkAsync(Guid userId, string provider, string subject) => PostAsync($"/shweeain/users/{userId}/federated-identity/{provider}", new { userId = subject, userName = subject });

    private async Task PostAsync(string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{BaseUrl}/admin/realms{path}")) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await MasterAdminTokenAsync());
        using var response = await Http.SendAsync(request);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    private async Task<JsonElement> GetAsync(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{BaseUrl}/admin/realms{path}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await MasterAdminTokenAsync());
        using var response = await Http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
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

        await Apple.DisposeAsync();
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

    private static readonly string[] SetupActions = ["CONFIGURE_TOTP"];

    /// <summary>What a super administrator does for new staff: e-mails a one-time link to set up the authenticator app (K-138).</summary>
    public async Task SendOneTimeCodeSetupLinkAsync(Guid userId)
    {
        using var put = new HttpRequestMessage(HttpMethod.Put, new Uri($"{BaseUrl}/admin/realms/shweeain/users/{userId}/execute-actions-email"))
        {
            Content = JsonContent.Create(SetupActions),
        };
        put.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await MasterAdminTokenAsync());
        using var sent = await Http.SendAsync(put);
        Assert.True(sent.StatusCode == HttpStatusCode.NoContent, await sent.Content.ReadAsStringAsync());
    }

    /// <summary>The action-token link in the latest e-mail Mailpit holds for the address.</summary>
    public async Task<string> ActionLinkSentToAsync(string email)
    {
        for (var i = 0; i < 20; i++)
        {
            using var search = await Http.GetAsync(new Uri($"{MailpitUrl}/api/v1/search?query={Uri.EscapeDataString("to:" + email)}"));
            var found = JsonDocument.Parse(await search.Content.ReadAsStringAsync()).RootElement.GetProperty("messages");
            if (found.GetArrayLength() > 0)
            {
                var message = JsonDocument.Parse(await Http.GetStringAsync(new Uri($"{MailpitUrl}/api/v1/message/{found[0].GetProperty("ID").GetString()}"))).RootElement;
                var text = message.GetProperty("Text").GetString() ?? string.Empty;
                var link = System.Text.RegularExpressions.Regex.Match(text, @"https?://\S+/login-actions/action-token\?\S+");
                Assert.True(link.Success, "No action link in: " + text);
                return link.Value;
            }

            await Task.Delay(500);
        }

        throw new Xunit.Sdk.XunitException("No e-mail reached Mailpit for " + email);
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
