using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.IdentityModel.JsonWebTokens;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Profile.Infrastructure;

namespace ShweEain.Core.IntegrationTests;

/// <summary>"Sign in with Apple" (K-49): the add-on in <c>infrastructure/keycloak-providers</c>, switched on by the server's script, with <see cref="FakeApple"/> as Apple.</summary>
public sealed partial class KeycloakTests
{
    /// <summary>What the browser carries from Apple the first time only.</summary>
    private const string AppleName = """{"name":{"firstName":"Synthetic","lastName":"Person"},"email":"someone-else@example.test"}""";

    [Fact]
    public async Task Apple_is_on_the_sign_in_page_only_while_it_is_switched_on()
    {
        await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "off");
        using var browser = Browser();
        Assert.DoesNotContain("/broker/apple/login", await browser.GetStringAsync(new Uri(MobileAuthorize())), StringComparison.Ordinal);

        for (var i = 0; i < 2; i++)
        {
            var said = await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "on");
            Assert.Contains("/realms/shweeain/broker/apple/endpoint", said, StringComparison.Ordinal);
            Assert.DoesNotContain(keycloak.Apple.PrivateKey, said, StringComparison.Ordinal);
        }

        Assert.Contains("/broker/apple/login", await browser.GetStringAsync(new Uri(MobileAuthorize())), StringComparison.Ordinal);
        await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "off");
        using var again = Browser();
        Assert.DoesNotContain("/broker/apple/login", await again.GetStringAsync(new Uri(MobileAuthorize())), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_person_signs_in_with_Apple_and_a_hidden_address_and_comes_back_without_a_name()
    {
        await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "on");
        var subject = "000123." + Guid.NewGuid().ToString("N");
        var email = Guid.NewGuid().ToString("N")[..10] + "@privaterelay.appleid.com";
        var access = await AppleTokenAsync(subject, email, AppleName);
        Assert.Equal(["user"], KeycloakClaims.RealmRoles(access.GetClaim("realm_access").Value));
        var user = await keycloak.UserAsync(Guid.Parse(access.Subject));
        // The address comes from Apple's signed answer, never from the field the browser carries.
        Assert.Equal(email, user.GetProperty("email").GetString());
        Assert.True(user.GetProperty("emailVerified").GetBoolean());
        Assert.Equal("Synthetic", user.GetProperty("firstName").GetString());

        // Apple tells the name only once.
        Assert.Equal(access.Subject, (await AppleTokenAsync(subject, email, null)).Subject);
        Assert.Equal("Synthetic", (await keycloak.UserAsync(Guid.Parse(access.Subject))).GetProperty("firstName").GetString());
    }

    [Fact]
    public async Task Apple_with_the_address_of_an_account_asks_for_a_confirmation_first()
    {
        await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "on");
        var (userId, username, _) = await keycloak.CreateUserAsync();
        using var browser = Browser();
        using var answer = await AppleAsync(browser, MobileAuthorize("&ui_locales=en"), "000123." + Guid.NewGuid().ToString("N"), username, AppleName);
        Assert.Null(answer.Headers.Location);
        Assert.Contains("name=\"submitAction\"", await answer.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(0, await keycloak.LinkCountAsync(userId));
    }

    [Fact]
    public async Task Apple_does_not_get_staff_around_the_code()
    {
        await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "on");
        var subject = "000123." + Guid.NewGuid().ToString("N");
        var email = "apple-" + Guid.NewGuid().ToString("N")[..10] + "@example.test";
        var userId = Guid.Parse((await AppleTokenAsync(subject, email, AppleName)).Subject);
        await keycloak.AssignRealmRoleAsync(userId, "moderator");
        using var browser = Browser();
        using var refused = await AppleAsync(browser, MobileAuthorize(), subject, email, null);
        await AssertRefusedForStaffAsync(browser, refused);
    }

    [Theory]
    [InlineData("key")]
    [InlineData("nonce")]
    [InlineData("state")]
    public async Task An_answer_that_is_not_from_Apple_for_this_sign_in_is_refused(string wrong)
    {
        await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "on");
        using var browser = Browser();
        using var answer = await AppleAsync(browser, MobileAuthorize(), "000123." + Guid.NewGuid().ToString("N"), $"wrong-{Guid.NewGuid():N}@example.test", AppleName, wrong);
        Assert.Null(answer.Headers.Location);
        var page = PageText(await answer.Content.ReadAsStringAsync());
        Assert.True(!answer.IsSuccessStatusCode || (wrong == "state" && page.Contains("Page has expired", StringComparison.Ordinal)), $"{answer.StatusCode}: {page}");
    }

    /// <summary>
    /// The add-on does not look at the app an answer of Apple was made for. That is safe on the sign-in page, where the
    /// answer comes from Apple itself, but not for answers handed in by an app: that way (token exchange) must stay closed.
    /// </summary>
    [Theory]
    [InlineData("urn:ietf:params:oauth:token-type:id_token")]
    [InlineData("apple-authz-code")]
    public async Task Nobody_gets_in_by_handing_in_an_answer_of_Apple(string type)
    {
        await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "on");
        var (userId, username, _) = await keycloak.CreateUserAsync();
        foreach (var audience in (string[])["com.example.other", FakeApple.ServicesId])
        {
            using var response = await keycloak.Http.PostAsync(keycloak.TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:token-exchange",
                ["client_id"] = "shweeain-mobile",
                ["subject_issuer"] = "apple",
                ["subject_token_type"] = type,
                ["subject_token"] = keycloak.Apple.IdToken("000123.x", username, null, audience: audience),
            }));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Equal(0, await keycloak.LinkCountAsync(userId));
    }

    /// <summary>Apple asks apps to do this (K-49). The add-on is in <c>infrastructure/keycloak-providers/end-apple-sign-in</c>.</summary>
    [Fact]
    public async Task Deleting_an_account_ends_its_sign_in_at_Apple()
    {
        await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "on");
        var admin = keycloak.IdentityAdmin(keycloak.AccountAdminSecret);
        async Task<(string Subject, Guid User)> PersonAsync(int signIns = 1)
        {
            var (subject, email) = ("000123." + Guid.NewGuid().ToString("N"), $"ends-{Guid.NewGuid():N}@example.test");
            var user = Guid.Parse((await AppleTokenAsync(subject, email, AppleName)).Subject);
            for (var i = 1; i < signIns; i++)
            {
                await AppleTokenAsync(subject, email, null);
            }

            return (subject, user);
        }

        try
        {
            var (subject, user) = await PersonAsync(signIns: 2);
            Assert.DoesNotContain(subject, keycloak.Apple.Ended);
            await admin.DeleteUserAsync(user, CancellationToken.None);
            Assert.False(await keycloak.UserExistsAsync(user));
            Assert.Single(keycloak.Apple.Ended, subject);

            // Apple is down: the account, and with it Apple's token, stays for the next try of the deletion run.
            var (later, waiting) = await PersonAsync();
            keycloak.Apple.EndingStatus = 503;
            await Assert.ThrowsAsync<IdentityProviderException>(() => admin.DeleteUserAsync(waiting, CancellationToken.None));
            Assert.True(await keycloak.UserExistsAsync(waiting));
            keycloak.Apple.EndingStatus = 200;
            await admin.DeleteUserAsync(waiting, CancellationToken.None);
            Assert.False(await keycloak.UserExistsAsync(waiting));
            Assert.Contains(later, keycloak.Apple.Ended);

            // A refusal of Apple never keeps an account.
            var (_, refused) = await PersonAsync();
            keycloak.Apple.EndingStatus = 400;
            await admin.DeleteUserAsync(refused, CancellationToken.None);
            Assert.False(await keycloak.UserExistsAsync(refused));

            // Nor does a sign-in from before tokens were kept, or an account without Apple; Apple is not asked.
            keycloak.Apple.EndingStatus = 503;
            foreach (var linked in (bool[])[true, false])
            {
                var (old, _, _) = await keycloak.CreateUserAsync();
                if (linked)
                {
                    await keycloak.LinkAsync(old, "apple", "000123." + old.ToString("N"));
                }

                await admin.DeleteUserAsync(old, CancellationToken.None);
                Assert.False(await keycloak.UserExistsAsync(old));
            }
        }
        finally
        {
            keycloak.Apple.EndingStatus = 200;
        }
    }

    /// <summary>A person's own token must not open Apple's token.</summary>
    [Fact]
    public async Task Nobody_can_read_the_token_of_Apple()
    {
        await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "on");
        var token = await AppleTokenAsync("000123." + Guid.NewGuid().ToString("N"), $"reads-{Guid.NewGuid():N}@example.test", AppleName);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(keycloak.BaseUrl + "/realms/shweeain/broker/apple/token"));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token.EncodedToken);
        using var response = await keycloak.Http.SendAsync(request);
        Assert.Contains(response.StatusCode, (HttpStatusCode[])[HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized]);
    }

    [Fact]
    public async Task The_add_on_was_built_from_the_source_beside_it()
    {
        var folder = Path.Combine(DatabaseFixture.RepositoryRoot, "infrastructure", "keycloak-providers");
        using var jar = await System.IO.Compression.ZipFile.OpenReadAsync(Path.Combine(folder, "end-apple-sign-in-1.0.0.jar"));
        using var inside = new StreamReader(await jar.GetEntry("com/toheain/keycloak/EndAppleSignIn.java")!.OpenAsync());
        var source = await File.ReadAllTextAsync(Path.Combine(folder, "end-apple-sign-in", "com", "toheain", "keycloak", "EndAppleSignIn.java"));
        Assert.Equal(source.ReplaceLineEndings("\n"), (await inside.ReadToEndAsync()).ReplaceLineEndings("\n"));
    }

    /// <summary>Apple tells the name only once: somebody who deleted the account here and comes back types it.</summary>
    [Fact]
    public async Task A_new_person_whose_name_Apple_does_not_tell_is_asked_for_it()
    {
        await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "on");
        using var browser = Browser();
        using var answer = await AppleAsync(browser, MobileAuthorize("&ui_locales=en"), "000123." + Guid.NewGuid().ToString("N"), $"back-{Guid.NewGuid():N}@example.test", null);
        Assert.Contains("name=\"firstName\"", await answer.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Somebody_who_cancels_at_Apple_is_back_on_the_sign_in_page()
    {
        await keycloak.ServerScriptAsync("apple-sign-in.sh", 0, "on");
        using var browser = Browser();
        var (redirectUri, query) = await AtAppleAsync(browser, MobileAuthorize("&ui_locales=en"));
        using var answer = await FollowAsync(browser, await browser.PostAsync(new Uri(redirectUri), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["state"] = query["state"],
            ["error"] = "user_cancelled_authorize",
        })));
        Assert.Contains("name=\"password\"", await answer.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    /// <summary>Presses the button. Returns what Apple is told with the browser.</summary>
    private async Task<(string RedirectUri, Dictionary<string, string> Query)> AtAppleAsync(HttpClient browser, string authorize)
    {
        var page = await browser.GetStringAsync(new Uri(authorize));
        var button = WebUtility.HtmlDecode(AppleLink().Match(page).Groups[1].Value);
        Assert.False(string.IsNullOrEmpty(button), "No Apple button: " + PageText(page));
        using var response = await browser.GetAsync(new Uri(new Uri(keycloak.BaseUrl), button));
        var address = response.Headers.Location!;
        Assert.StartsWith("https://appleid.apple.com/auth/authorize?", address.ToString(), StringComparison.Ordinal);
        var query = address.Query[1..].Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => WebUtility.UrlDecode(p[1]));
        Assert.Equal(FakeApple.ServicesId, query["client_id"]);
        Assert.Equal("form_post", query["response_mode"]);
        Assert.Equal(["email", "name"], query["scope"].Split(' ').Where(s => s != "openid").Order());
        return (query["redirect_uri"], query);
    }

    private async Task<HttpResponseMessage> AppleAsync(HttpClient browser, string authorize, string subject, string email, string? user, string? wrong = null)
    {
        var (redirectUri, query) = await AtAppleAsync(browser, authorize);
        var code = keycloak.Apple.Agree(
            subject,
            email,
            wrong == "nonce" ? "another" : query.GetValueOrDefault("nonce"),
            redirectUri,
            foreignKey: wrong == "key");
        var fields = new Dictionary<string, string> { ["state"] = wrong == "state" ? "x" + query["state"] : query["state"], ["code"] = code };
        if (user is not null)
        {
            fields["user"] = user;
        }

        return await FollowAsync(browser, await browser.PostAsync(new Uri(redirectUri), new FormUrlEncodedContent(fields)));
    }

    private async Task<JsonWebToken> AppleTokenAsync(string subject, string email, string? user)
    {
        using var browser = Browser();
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        using var answer = await AppleAsync(browser, MobileAuthorize(string.Empty, verifier), subject, email, user);
        var location = answer.Headers.Location?.ToString() ?? $"{keycloak.Apple.Refusal} {PageText(await answer.Content.ReadAsStringAsync())}";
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
        return new JsonWebToken(JsonDocument.Parse(raw).RootElement.GetProperty("access_token").GetString());
    }

    [GeneratedRegex("href=\"([^\"]*/broker/apple/login[^\"]*)\"")]
    private static partial Regex AppleLink();
}
