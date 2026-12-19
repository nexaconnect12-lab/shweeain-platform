using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Testing;

namespace ShweEain.BuildingBlocks.Tests;

/// <summary>Access-token validation and permission checks of <c>AddShweEainAuthentication</c> (SECURITY_ARCHITECTURE.md §1–2).</summary>
public sealed class AuthenticationTests : IAsyncLifetime
{
    private static readonly Guid User = Guid.Parse("0194f1a2-0000-7000-8000-00000000a001");
    private WebApplication _app = null!;

    public async Task InitializeAsync()
    {
        _app = await TestHostFactory.StartAsync(
            builder =>
            {
                builder.Configuration.AddInMemoryCollection(TestTokens.Settings);
                builder.AddShweEainAuthentication();
                TestTokens.UseTestKeys(builder.Services);
            },
            app =>
            {
                app.UseShweEainAuthentication();
                app.MapGet("/open", (ICurrentUser user) => user.Id?.ToString() ?? "anonymous");
                app.MapGet("/own", (ICurrentUser user) => $"{user.Id}|{user.EmailVerified}").RequirePermission(Permissions.ProfileManage);
            });
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task A_valid_access_token_identifies_the_user_and_grants_the_users_permissions()
    {
        var (status, body) = await GetAsync("/own", TestTokens.Create(User));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal($"{User}|True", body);
    }

    [Fact]
    public async Task Protected_endpoints_need_a_token_and_open_ones_stay_anonymous()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/own", null)).Status);
        var (status, body) = await GetAsync("/open", null);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("anonymous", body);
    }

    public static TheoryData<string, string> RejectedTokens() => new()
    {
        { "wrong audience", TestTokens.Create(User, audience: "account") },
        { "wrong issuer", TestTokens.Create(User, issuer: "https://evil.test/realms/shweeain") },
        { "ID token", TestTokens.Create(User, tokenType: "ID") },
        { "refresh token", TestTokens.Create(User, tokenType: "Refresh") },
        { "expired", TestTokens.Create(User, expires: DateTime.UtcNow.AddMinutes(-5)) },
        { "untrusted key", TestTokens.Create(User, signingKey: TestTokens.ForeignKey()) },
        { "subject not a UUID", TestTokens.Create(User, extraClaims: new Dictionary<string, object> { ["sub"] = "service-account-x" }) },
        { "empty subject", TestTokens.Create(Guid.Empty) },
        { "garbage", "not-a-jwt" },
    };

    [Theory]
    [MemberData(nameof(RejectedTokens))]
    public async Task Tokens_that_are_not_valid_user_access_tokens_are_rejected(string kind, string token)
    {
        Assert.False(string.IsNullOrEmpty(kind));
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/own", token)).Status);

        // An open endpoint does not fail, but the caller stays anonymous.
        Assert.Equal("anonymous", (await GetAsync("/open", token)).Body);
    }

    [Fact]
    public async Task Without_the_user_role_the_permission_is_missing()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync("/own", TestTokens.Create(User, roles: ["offline_access"]))).Status);
    }

    [Fact]
    public async Task A_role_claim_placed_directly_in_the_token_is_ignored()
    {
        var token = TestTokens.Create(User, roles: [], extraClaims: new Dictionary<string, object> { [KeycloakClaims.Role] = "user" });
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync("/own", token)).Status);
    }

    [Fact]
    public async Task Unverified_email_is_reported()
    {
        var (_, body) = await GetAsync("/own", TestTokens.Create(User, emailVerified: false));
        Assert.Equal($"{User}|False", body);
    }

    [Theory]
    [InlineData("""{"roles":["user","moderator"]}""", new[] { "user", "moderator" })]
    [InlineData("""{"roles":["user","user",""]}""", new[] { "user" })]
    [InlineData("""{"roles":"user"}""", new string[0])]
    [InlineData("""["user"]""", new string[0])]
    [InlineData("not json", new string[0])]
    [InlineData(null, new string[0])]
    public void Realm_roles_are_read_only_from_the_expected_shape(string? json, string[] expected) =>
        Assert.Equal(expected, KeycloakClaims.RealmRoles(json));

    [Fact]
    public void Administrative_roles_grant_nothing_yet_and_policies_exist_for_every_permission()
    {
        Assert.Equal(["user", "moderator"], Permissions.ByRole.Keys);
        Assert.Contains(Permissions.ProfileManage, Permissions.All);
        Assert.Equal("permission:profile.manage", Permissions.Policy(Permissions.ProfileManage));
    }

    [Theory]
    [InlineData("Production", false, true)]
    [InlineData("Testing", false, true)]
    [InlineData("Development", false, false)]
    [InlineData("Production", true, false)]
    public async Task Plain_http_metadata_is_refused_outside_Development(string environment, bool requireHttps, bool refused)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(TestTokens.Settings) { ["Auth:RequireHttpsMetadata"] = requireHttps.ToString() });
        builder.AddShweEainAuthentication();
        await using var app = builder.Build();

        var start = Record.ExceptionAsync(() => app.StartAsync());
        var error = await start;
        Assert.Equal(refused, error is Microsoft.Extensions.Options.OptionsValidationException);
        if (error is null)
        {
            await app.StopAsync();
        }
    }

    private async Task<(HttpStatusCode Status, string Body)> GetAsync(string path, string? token)
    {
        using var client = _app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }
}
