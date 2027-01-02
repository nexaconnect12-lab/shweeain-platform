using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>Members accept the terms of use before they post, upload or write (ADR-0031, K-200).</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class TermsApiTests(DatabaseFixture db)
{
    private const string Required = "profile.terms_required";
    private const string Terms = "/profile/v1/me/terms";
    private const string Name = """{ "displayName": "Thiri Test" }""";

    /// <summary>Every member call that stores something other people get to see.</summary>
    private static readonly string[] Gated =
    [
        "CreateDraft", "PublishDraft", "EditMyListing", "ResubmitMyListing", "RepostMyListing", "UploadPhoto",
        "PostWantedAd", "EditMyWantedAd", "ResubmitMyWantedAd", "RepostMyWantedAd", "StartConversation", "SendMessage", "EditMessage", "ReactToMessage",
    ];

    /// <summary>Changes that need no terms: saving a private draft (starting and publishing one do), settings, one's own rights, safety (report, block), pins and stars only their owner sees, hiding and deleting.</summary>
    private static readonly string[] Free =
    [
        "CountListingShare", "SaveDraft", "CheckDraft", "DeleteDraft", "DeletePhoto", "DeleteMyListing", "PauseMyListing", "ResumeMyListing", "MarkMyListingRented",
        "ConfirmMyListingAvailability", "ArchiveMyListing", "DeleteMyWantedAd", "PauseMyWantedAd", "ResumeMyWantedAd", "MarkMyWantedAdFound", "ArchiveMyWantedAd",
        "MarkConversationRead", "PinConversation", "UnpinConversation", "StarMessage", "UnstarMessage", "HideConversation", "HideMessage", "DeleteMessage", "BlockConversationParticipant", "ReportConversation", "RevealListingContact", "ReportListing", "ReportWantedRequest",
        "UpdateMyProfile", "AcceptTerms", "BlockAdvertiser", "Unblock", "RequestAccountDeletion", "CancelAccountDeletion", "SignOutEverywhere", "ExportMyData",
        "CheckDataLink", "ExportByDataLink", "RequestDeletionByDataLink", "CancelDeletionByDataLink",
        "SetUpAdvertiserProfile", "AcceptDeclarations", "AddContact", "UpdateContact", "RemoveContact", "SendVerificationCode", "ConfirmVerificationCode", "StartWhatsAppCheck", "ReceiveWhatsAppMessages",
        "GenerateListingText", "FindSearchPoint", "SendFeedback", "ReportAppError",
    ];

    [Fact]
    public async Task Everything_that_publishes_needs_the_terms_and_nothing_else_does()
    {
        await using var factory = new ApiFactory(db, 1);
        var token = TestTokens.Create(Guid.CreateVersion7());
        var refused = new List<string>();
        var asked = new List<string>();
        foreach (var endpoint in factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var path = "/" + endpoint.RoutePattern.RawText!.TrimStart('/');
            var method = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods[0];
            var name = endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? path;
            if (method is null or "GET" || path.StartsWith("/admin/", StringComparison.Ordinal) || path.StartsWith("/notifications/", StringComparison.Ordinal)
                || path.StartsWith("/appeals/", StringComparison.Ordinal) || path.Contains("/hub", StringComparison.Ordinal))
            {
                continue;
            }

            asked.Add(name);
            var id = Guid.CreateVersion7().ToString();
            var url = System.Text.RegularExpressions.Regex.Replace(path, "\\{[^}]+\\}", id);
            if ((await SendAsync(factory, new HttpMethod(method), url, token, "{}")).Code == Required)
            {
                refused.Add(name);
            }
        }

        Assert.Equal(Gated.Order(StringComparer.Ordinal), refused.Order(StringComparer.Ordinal));

        // A new call has to be put into one of the two lists on purpose.
        Assert.Equal(Gated.Concat(Free).Order(StringComparer.Ordinal), asked.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Accepting_opens_posting_at_once_and_is_kept_with_its_time()
    {
        await using var factory = new ApiFactory(db, 1);
        var user = Guid.CreateVersion7();
        var token = TestTokens.Create(user);

        var before = await SendAsync(factory, HttpMethod.Get, Terms, token);
        Assert.Equal(1, before.Body.GetProperty("requiredVersion").GetInt32());
        Assert.Equal(JsonValueKind.Null, before.Body.GetProperty("acceptedVersion").ValueKind);
        var refused = await SendAsync(factory, HttpMethod.Patch, "/profile/v1/me", token, Name);
        Assert.Equal((HttpStatusCode.Forbidden, Required), (refused.Status, refused.Code));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(factory, HttpMethod.Patch, "/profile/v1/me", token, """{ "language": "en", "displayName": null }""")).Status);

        foreach (var (body, status) in new[] { ("""{ "version": 2 }""", HttpStatusCode.Conflict), ("""{ "version": 0 }""", HttpStatusCode.BadRequest), ("{}", HttpStatusCode.BadRequest), ("""{ "version": 1, "x": 1 }""", HttpStatusCode.BadRequest) })
        {
            Assert.Equal(status, (await SendAsync(factory, HttpMethod.Post, Terms, token, body)).Status);
        }

        Assert.Equal(Required, (await SendAsync(factory, HttpMethod.Patch, "/profile/v1/me", token, Name)).Code);
        var accepted = await SendAsync(factory, HttpMethod.Post, Terms, token, """{ "version": 1 }""");
        Assert.Equal((HttpStatusCode.OK, 1), (accepted.Status, accepted.Body.GetProperty("acceptedVersion").GetInt32()));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(factory, HttpMethod.Patch, "/profile/v1/me", token, Name)).Status);

        await SendAsync(factory, HttpMethod.Post, Terms, token, """{ "version": 1 }""");
        Assert.Equal(accepted.Body.GetProperty("acceptedAt").GetDateTimeOffset().ToUnixTimeMilliseconds(), (await SendAsync(factory, HttpMethod.Get, Terms, token)).Body.GetProperty("acceptedAt").GetDateTimeOffset().ToUnixTimeMilliseconds());
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.user_profile WHERE user_id = '{user}' AND terms_version = 1 AND terms_accepted_at IS NOT NULL"));
    }

    [Fact]
    public async Task New_terms_are_asked_for_again_and_without_terms_nobody_is_asked()
    {
        var token = TestTokens.Create(Guid.CreateVersion7());
        await using (var first = new ApiFactory(db, 1))
        {
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(first, HttpMethod.Post, Terms, token, """{ "version": 1 }""")).Status);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(first, HttpMethod.Patch, "/profile/v1/me", token, Name)).Status);
        }

        await using (var second = new ApiFactory(db, 2))
        {
            Assert.Equal(Required, (await SendAsync(second, HttpMethod.Patch, "/profile/v1/me", token, Name)).Code);
        }

        await using var none = new ApiFactory(db, 0);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(none, HttpMethod.Patch, "/profile/v1/me", TestTokens.Create(Guid.CreateVersion7()), Name)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(none, HttpMethod.Post, Terms, token, """{ "version": 1 }""")).Status);
    }

    private static async Task<(HttpStatusCode Status, string? Code, JsonElement Body)> SendAsync(ApiFactory factory, HttpMethod method, string path, string token, string? json = null)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(method, path) { Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) } };
        request.Content = json is null ? null : new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        var body = raw.StartsWith('{') ? JsonDocument.Parse(raw).RootElement.Clone() : default;
        return (response.StatusCode, body.ValueKind == JsonValueKind.Object && body.TryGetProperty("code", out var code) ? code.GetString() : null, body);
    }

    private sealed class ApiFactory(DatabaseFixture db, int version) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Postgres:Host"] = db.Host,
                ["Postgres:Port"] = db.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Postgres:Database"] = "shweeain",
                ["Postgres:Username"] = "shweeain_core",
                ["Postgres:Password"] = db.PasswordOf("shweeain_core"),
                ["RabbitMq:Host"] = "127.0.0.1",
                ["RabbitMq:Port"] = "1",
                ["RabbitMq:VirtualHost"] = "/",
                ["RabbitMq:Username"] = "unused",
                ["RabbitMq:Password"] = "unused",
                ["ListingOutbox:Enabled"] = "false",
                ["ProfileOutbox:Enabled"] = "false",
                ["Profile:TermsVersion"] = version.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["WantedOutbox:Enabled"] = "false",
                ["MessagingOutbox:Enabled"] = "false",
                ["Notifications:ConsumerEnabled"] = "false",
                ["AdminEvents:ConsumerEnabled"] = "false",
                ["Notifications:DispatcherEnabled"] = "false",
                ["Profile:DeletionWorkerEnabled"] = "false",
                ["Profile:DeletionGraceDays"] = "14",
                ["Profile:DeletionBatchSize"] = "500",
                ["Profile:DeletionCheckSeconds"] = "300",
                ["ProfileRateLimits:SensitivePerHour"] = "6",
                ["KeycloakAdmin:Enabled"] = "false",
                ["Auth:Authority"] = TestTokens.Issuer,
                ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
            }));
            builder.ConfigureTestServices(services =>
            {
                TestTokens.UseTestKeys(services);
            });
        }
    }
}
