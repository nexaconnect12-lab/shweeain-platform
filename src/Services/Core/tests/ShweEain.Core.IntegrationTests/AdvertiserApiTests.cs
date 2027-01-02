using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ShweEain.Listing.Domain;
using ShweEain.Profile.Application;
using ShweEain.Testing;
using static ShweEain.Core.IntegrationTests.ListingTests;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Advertiser onboarding through the real Core.Api host (FR-ACC-04, FR-TEN-03, Phase 12): type and CEA number,
/// declarations, contacts with one-time codes, and what listing pages show about the advertiser.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class AdvertiserApiTests(DatabaseFixture db) : IDisposable
{
    private static readonly AdvertiserStanding Owner = new(AdvertiserType.Owner, false, false, true);
    private readonly MovableClock _clock = new(DatabaseFixture.Now);
    private readonly CapturingSender _sender = new();
    private ApiFactory? _factory;
    private ApiFactory? _noProvider;

    private ApiFactory Factory => _factory ??= new ApiFactory(db, _clock, _sender);

    public void Dispose()
    {
        _factory?.Dispose();
        _noProvider?.Dispose();
    }

    [Fact]
    public async Task The_current_declarations_are_public_in_both_languages()
    {
        var (status, body, _) = await SendAsync(HttpMethod.Get, "/profile/v1/declarations/current", null);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(1, body.GetProperty("version").GetInt32());
        Assert.All(body.GetProperty("items").EnumerateArray(), item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("text").GetProperty("my").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("text").GetProperty("en").GetString()));
        });
    }

    [Fact]
    public async Task An_agent_sets_up_with_a_CEA_number_and_accepts_the_current_declarations()
    {
        var user = Guid.CreateVersion7();
        var token = TestTokens.Create(user, emailVerified: false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/profile/v1/me/advertiser", null)).Status);
        Assert.Equal("profile.advertiser_required", (await SendAsync(HttpMethod.Get, "/profile/v1/me/advertiser", token)).Body.GetProperty("code").GetString());

        var missing = await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "agent" }""");
        Assert.Equal(HttpStatusCode.BadRequest, missing.Status);
        Assert.Equal("profile.cea_number_required", missing.Body.GetProperty("code").GetString());
        Assert.Equal("profile.cea_number_invalid", (await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "agent", "ceaNumber": "12345" }""")).Body.GetProperty("code").GetString());
        var unknown = await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "agent", "ceaNumber": "R123456A", "verified": true }""");
        Assert.Equal(HttpStatusCode.BadRequest, unknown.Status);
        Assert.True(unknown.Body.GetProperty("errors").TryGetProperty("verified", out _));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "landlord" }""")).Status);

        var (status, body, _) = await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "agent", "ceaNumber": "r123 456a" }""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("agent", body.GetProperty("advertiserType").GetString());
        Assert.Equal("R123456A", body.GetProperty("ceaNumber").GetString());
        Assert.Equal("declared", body.GetProperty("ceaNumberStatus").GetString());
        Assert.False(body.GetProperty("readyToPublish").GetBoolean());
        Assert.False(body.GetProperty("contactVerified").GetBoolean());

        var outdated = await SendAsync(HttpMethod.Post, "/profile/v1/me/advertiser/declarations", token, """{ "version": 2 }""");
        Assert.Equal(HttpStatusCode.Conflict, outdated.Status);
        Assert.Equal("profile.declarations_outdated", outdated.Body.GetProperty("code").GetString());
        (status, body, _) = await SendAsync(HttpMethod.Post, "/profile/v1/me/advertiser/declarations", token, """{ "version": 1 }""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(body.GetProperty("readyToPublish").GetBoolean());
        Assert.Equal(1, body.GetProperty("declarations").GetProperty("acceptedVersion").GetInt32());
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.declaration_acceptance WHERE user_id = '{user}' AND version = 1"));

        // A verified e-mail address earns no badge: every account has one and tenants never see it (K-79).
        (_, body, _) = await SendAsync(HttpMethod.Get, "/profile/v1/me/advertiser", TestTokens.Create(user, emailVerified: true));
        Assert.True(body.GetProperty("emailVerified").GetBoolean());
        Assert.False(body.GetProperty("contactVerified").GetBoolean());
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.outbox WHERE aggregate_id = '{user}' AND event_type = 'profile.advertiser_changed'"));
    }

    [Fact]
    public async Task A_contact_is_verified_with_a_one_time_code_that_is_stored_only_as_a_hash()
    {
        var user = Guid.CreateVersion7();
        var token = TestTokens.Create(user, emailVerified: false);
        await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "owner" }""");

        var (status, contact, raw) = await SendAsync(HttpMethod.Post, "/profile/v1/me/contacts", token, """{ "kind": "whatsapp", "value": "9123 4567", "showOnListings": true }""");
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal("+6591234567", contact.GetProperty("value").GetString());
        Assert.False(contact.GetProperty("verified").GetBoolean());
        var id = contact.GetProperty("id").GetGuid();
        Assert.Equal("profile.contact_exists", (await SendAsync(HttpMethod.Post, "/profile/v1/me/contacts", token, """{ "kind": "whatsapp", "value": "+6591234567", "showOnListings": false }""")).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, "/profile/v1/me/contacts", token, """{ "kind": "email", "value": "a@b.c", "showOnListings": true }""")).Status);

        var started = await SendAsync(HttpMethod.Post, $"/profile/v1/me/contacts/{id}/verification", token);
        Assert.Equal(HttpStatusCode.Accepted, started.Status);
        var code = Assert.Single(_sender.Sent).Code;
        Assert.DoesNotContain(code, started.Raw, StringComparison.Ordinal);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.contact_channel WHERE id = '{id}' AND code_hash IS NOT NULL AND position(convert_to('{code}', 'UTF8') IN code_hash) = 0"));

        var cooldown = await SendAsync(HttpMethod.Post, $"/profile/v1/me/contacts/{id}/verification", token);
        Assert.Equal(HttpStatusCode.TooManyRequests, cooldown.Status);
        Assert.Equal("profile.code_cooldown", cooldown.Body.GetProperty("code").GetString());

        var wrong = await SendAsync(HttpMethod.Post, $"/profile/v1/me/contacts/{id}/verification/confirm", token, $$"""{ "code": "{{(code == "000000" ? "111111" : "000000")}}" }""");
        Assert.Equal("profile.code_wrong", wrong.Body.GetProperty("code").GetString());
        Assert.Equal(1, await db.ScalarAsync<int>("admin", $"SELECT code_attempts FROM profile.contact_channel WHERE id = '{id}'"));

        // Someone else cannot confirm or even see the contact.
        var other = TestTokens.Create(Guid.CreateVersion7(), emailVerified: false);
        await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", other, """{ "advertiserType": "owner" }""");
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"/profile/v1/me/contacts/{id}/verification/confirm", other, $$"""{ "code": "{{code}}" }""")).Status);

        (status, contact, raw) = await SendAsync(HttpMethod.Post, $"/profile/v1/me/contacts/{id}/verification/confirm", token, $$"""{ "code": "{{code}}" }""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(contact.GetProperty("verified").GetBoolean(), raw);
        Assert.True((await SendAsync(HttpMethod.Get, "/profile/v1/me/advertiser", token)).Body.GetProperty("contactVerified").GetBoolean());
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.contact_channel WHERE id = '{id}' AND code_hash IS NULL AND verified_at IS NOT NULL"));

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Patch, $"/profile/v1/me/contacts/{id}", token, """{ "showOnListings": false }""")).Status);
        Assert.False((await SendAsync(HttpMethod.Get, "/profile/v1/me/advertiser", token)).Body.GetProperty("contactVerified").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/profile/v1/me/contacts/{id}", token)).Status);
        Assert.False((await SendAsync(HttpMethod.Get, "/profile/v1/me/advertiser", token)).Body.GetProperty("contactVerified").GetBoolean());
    }

    [Fact]
    public async Task Without_a_code_provider_no_code_is_sent_and_nothing_is_counted()
    {
        _noProvider = new ApiFactory(db, _clock, sender: null);
        var user = Guid.CreateVersion7();
        var token = TestTokens.Create(user, emailVerified: false);
        await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "owner" }""", _noProvider);
        var (_, contact, _) = await SendAsync(HttpMethod.Post, "/profile/v1/me/contacts", token, """{ "kind": "phone", "value": "91234567", "showOnListings": true }""", _noProvider);
        var id = contact.GetProperty("id").GetGuid();
        Assert.False(contact.GetProperty("canVerify").GetBoolean());
        Assert.False((await SendAsync(HttpMethod.Get, "/profile/v1/me/advertiser", token, factory: _noProvider)).Body.GetProperty("contactChecksAvailable").GetBoolean());

        var (status, body, _) = await SendAsync(HttpMethod.Post, $"/profile/v1/me/contacts/{id}/verification", token, factory: _noProvider);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal("profile.verification_unavailable", body.GetProperty("code").GetString());
        Assert.Equal(0, await db.ScalarAsync<int>("admin", $"SELECT send_count FROM profile.contact_channel WHERE id = '{id}'"));
    }

    [Fact]
    public async Task Listing_pages_show_the_advertiser_type_and_a_declared_CEA_number()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var (_, before, _) = await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null);
        Assert.Equal(JsonValueKind.Null, before.GetProperty("advertiser").ValueKind);

        await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", TestTokens.Create(advertiser, emailVerified: true), """{ "advertiserType": "agent", "ceaNumber": "L1234567B" }""");
        var (status, body, raw) = await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null);
        Assert.Equal(HttpStatusCode.OK, status);
        var shown = body.GetProperty("advertiser");
        Assert.Equal("agent", shown.GetProperty("type").GetString());
        Assert.Equal("L1234567B", shown.GetProperty("ceaNumber").GetString());
        Assert.Equal("declared", shown.GetProperty("ceaNumberStatus").GetString());
        Assert.False(shown.GetProperty("contactVerified").GetBoolean());
        Assert.DoesNotContain(advertiser.ToString(), raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_ad_has_the_badge_only_when_it_offers_a_confirmed_and_shown_contact()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var token = TestTokens.Create(advertiser, emailVerified: true);
        await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "owner" }""");
        var (_, contact, _) = await SendAsync(HttpMethod.Post, "/profile/v1/me/contacts", token, """{ "kind": "whatsapp", "value": "91234567", "showOnListings": true }""");
        var id = contact.GetProperty("id").GetGuid();
        await SendAsync(HttpMethod.Post, $"/profile/v1/me/contacts/{id}/verification", token);
        var code = _sender.Sent.Last().Code;
        await SendAsync(HttpMethod.Post, $"/profile/v1/me/contacts/{id}/verification/confirm", token, $$"""{ "code": "{{code}}" }""");

        async Task<bool> BadgeAsync(string channels)
        {
            await db.ScalarAsync<long>("admin", $"WITH u AS (UPDATE listing.listing SET contact_channels = '{channels}' WHERE id = '{listingId}' RETURNING 1) SELECT count(*) FROM u");
            return (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null)).Body.GetProperty("advertiser").GetProperty("contactVerified").GetBoolean();
        }

        Assert.True(await BadgeAsync("{in_app_chat,whatsapp}"));
        Assert.False(await BadgeAsync("{in_app_chat,phone}")); // the confirmed contact is not offered here
        Assert.False(await BadgeAsync("{in_app_chat}"));
        await SendAsync(HttpMethod.Patch, $"/profile/v1/me/contacts/{id}", token, """{ "showOnListings": false }""");
        Assert.False(await BadgeAsync("{in_app_chat,whatsapp}"));
    }

    [Fact]
    public async Task A_number_is_confirmed_by_a_signed_whatsapp_message_from_it()
    {
        var meta = new FakeMeta();
        using var factory = new ApiFactory(db, _clock, sender: null, whatsApp: meta);
        var (advertiser, listingId) = await PublishedListingAsync();
        await db.ScalarAsync<long>("admin", $"WITH u AS (UPDATE listing.listing SET contact_channels = '{{in_app_chat,phone,whatsapp}}' WHERE id = '{listingId}' RETURNING 1) SELECT count(*) FROM u");
        var token = TestTokens.Create(advertiser);
        await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "owner" }""", factory);

        async Task<JsonElement> AddAsync(string kind, string value) =>
            (await SendAsync(HttpMethod.Post, "/profile/v1/me/contacts", token, $$"""{ "kind": "{{kind}}", "value": "{{value}}", "showOnListings": true }""", factory)).Body;
        async Task<JsonElement> AdvertiserAsync() => (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null, factory: factory)).Body.GetProperty("advertiser");

        var phone = await AddAsync("phone", "81234561");
        Assert.False(phone.GetProperty("canVerifyByWhatsApp").GetBoolean());
        Assert.Equal("profile.contact_not_verifiable",
            (await SendAsync(HttpMethod.Post, $"/profile/v1/me/contacts/{phone.GetProperty("id").GetGuid()}/whatsapp-check", token, factory: factory)).Body.GetProperty("code").GetString());

        var contact = await AddAsync("whatsapp", "81234561");
        Assert.True(contact.GetProperty("canVerifyByWhatsApp").GetBoolean());
        Assert.False(contact.GetProperty("canVerify").GetBoolean()); // older apps offer no code that cannot be sent
        var path = $"/profile/v1/me/contacts/{contact.GetProperty("id").GetGuid()}";
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, path + "/whatsapp-check", TestTokens.Create(Guid.CreateVersion7()), factory: factory)).Status);

        var started = (await SendAsync(HttpMethod.Post, path + "/whatsapp-check", token, factory: factory)).Body;
        var code = started.GetProperty("code").GetString()!;
        Assert.Equal(FakeMeta.Number, started.GetProperty("number").GetString());

        // The code alone proves nothing: not typed in, not from another number, not without Meta's signature.
        Assert.Equal("profile.code_wrong", (await SendAsync(HttpMethod.Post, path + "/verification/confirm", token, $$"""{ "code": "{{code}}" }""", factory)).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, await DeliverAsync(factory, FakeMeta.TextMessage("6581234599", $"Code: {code}")));
        Assert.Contains("could not confirm", Assert.Single(meta.Sent), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, await DeliverAsync(factory, FakeMeta.TextMessage("6581234561", code), secret: "another secret of 16"));
        Assert.Equal(HttpStatusCode.Forbidden, await DeliverAsync(factory, FakeMeta.TextMessage("6581234561", code), secret: null));
        Assert.Equal(HttpStatusCode.OK, await DeliverAsync(factory, FakeMeta.TextMessage("6581234561", code, phoneNumberId: "999")));
        Assert.Equal(HttpStatusCode.OK, await DeliverAsync(factory, FakeMeta.TextMessage("6581234561", "Is the room free?")));
        Assert.Single(meta.Sent);
        Assert.Empty((await AdvertiserAsync()).GetProperty("contacts").EnumerateArray());

        Assert.Equal(HttpStatusCode.OK, await DeliverAsync(factory, FakeMeta.TextMessage("6581234561", $"တို့အိမ် ကုဒ် {code}။")));
        var shown = await AdvertiserAsync();
        Assert.Equal(["whatsapp"], shown.GetProperty("contacts").EnumerateArray().Select(c => c.GetString()));
        Assert.True(shown.GetProperty("contactVerified").GetBoolean());
        Assert.Equal(2, meta.Sent.Count);

        // Meta may deliver twice: no second answer, and nothing breaks.
        Assert.Equal(HttpStatusCode.OK, await DeliverAsync(factory, FakeMeta.TextMessage("6581234561", code)));
        Assert.Equal(2, meta.Sent.Count);
        Assert.Equal("profile.contact_already_verified", (await SendAsync(HttpMethod.Post, path + "/whatsapp-check", token, factory: factory)).Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_sender_with_a_hidden_number_is_asked_for_it()
    {
        var meta = new FakeMeta();
        using var factory = new ApiFactory(db, _clock, sender: null, whatsApp: meta);
        var token = TestTokens.Create(Guid.CreateVersion7());
        await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "owner" }""", factory);
        var contact = (await SendAsync(HttpMethod.Post, "/profile/v1/me/contacts", token, """{ "kind": "whatsapp", "value": "81234562", "showOnListings": true }""", factory)).Body;
        var path = $"/profile/v1/me/contacts/{contact.GetProperty("id").GetGuid()}";
        var code = (await SendAsync(HttpMethod.Post, path + "/whatsapp-check", token, factory: factory)).Body.GetProperty("code").GetString()!;
        async Task<bool> VerifiedAsync() => (await SendAsync(HttpMethod.Get, "/profile/v1/me/advertiser", token, factory: factory)).Body.GetProperty("contacts")[0].GetProperty("verified").GetBoolean();

        await DeliverAsync(factory, FakeMeta.TextMessage(null, code));
        Assert.Contains("request_contact_info", Assert.Single(meta.Sent), StringComparison.Ordinal);
        await DeliverAsync(factory, FakeMeta.SharedContact("6581234562", "other")); // a card picked by hand can be anybody's
        Assert.False(await VerifiedAsync());
        await DeliverAsync(factory, FakeMeta.SharedContact("6581234562", "contact_request"));
        Assert.True(await VerifiedAsync());
        Assert.Contains("\"recipient\":\"SG.42\"", meta.Sent.Last(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Meta_checks_the_address_and_without_a_number_there_is_none()
    {
        const string Address = "/profile/v1/whatsapp/webhook";
        using var factory = new ApiFactory(db, _clock, sender: null, whatsApp: new FakeMeta());
        using var client = factory.CreateClient();
        Assert.Equal("4711", await client.GetStringAsync(new Uri($"{Address}?hub.mode=subscribe&hub.challenge=4711&hub.verify_token={FakeMeta.VerifyToken}", UriKind.Relative)));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(new Uri($"{Address}?hub.mode=subscribe&hub.challenge=4711&hub.verify_token=wrong", UriKind.Relative))).StatusCode);

        using var off = Factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await off.GetAsync(new Uri($"{Address}?hub.mode=subscribe&hub.challenge=4711&hub.verify_token=", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await DeliverAsync(Factory, FakeMeta.TextMessage("6581234561", "123456")));
        var token = TestTokens.Create(Guid.CreateVersion7());
        await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "owner" }""");
        var contact = (await SendAsync(HttpMethod.Post, "/profile/v1/me/contacts", token, """{ "kind": "whatsapp", "value": "81234563", "showOnListings": true }""")).Body;
        Assert.False(contact.GetProperty("canVerifyByWhatsApp").GetBoolean());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await SendAsync(HttpMethod.Post, $"/profile/v1/me/contacts/{contact.GetProperty("id").GetGuid()}/whatsapp-check", token)).Status);
    }

    [Fact]
    public async Task A_flood_to_the_WhatsApp_address_is_stopped_before_it_is_read()
    {
        using var factory = new ApiFactory(db, _clock, sender: null, whatsApp: new FakeMeta());
        using var limited = factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ProfileRateLimits:WhatsAppDeliveriesPerMinute"] = "2",
        })));
        using var client = limited.CreateClient();
        var answers = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++) // five, in case a new minute starts on the way
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/profile/v1/whatsapp/webhook", UriKind.Relative)) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            request.Headers.Add("X-Hub-Signature-256", "sha256=" + new string('0', 64));
            using var response = await client.SendAsync(request);
            answers.Add(response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, answers[0]);
        Assert.Contains(HttpStatusCode.TooManyRequests, answers);
    }

    private static async Task<HttpStatusCode> DeliverAsync(ApiFactory factory, string body, string? secret = FakeMeta.AppSecret)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/profile/v1/whatsapp/webhook", UriKind.Relative)) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (secret is not null)
        {
            request.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexStringLower(System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body))));
        }

        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    /// <summary>Meta's side: deliveries as its documentation shows them (read 2026-12-30), and what we answered.</summary>
    private sealed class FakeMeta : HttpMessageHandler
    {
        public const string Number = "6580000000";
        public const string AppSecret = "test-app-secret-0001";
        public const string VerifyToken = "test-verify-token-01";
        private const string Id = "106540352242922";

        public List<string> Sent { get; } = [];

        public static string TextMessage(string? from, string text, string phoneNumberId = Id) =>
            Delivery(phoneNumberId, new { from, from_user_id = "SG.42", id = "wamid.1", timestamp = "1749416383", type = "text", text = new { body = text } });

        public static string SharedContact(string number, string origin) =>
            Delivery(Id, new { from_user_id = "SG.42", id = "wamid.2", timestamp = "1749416383", type = "contacts", origin, contacts = new[] { new { phones = new[] { new { phone = "+" + number, wa_id = number } } } } });

        private static string Delivery(string phoneNumberId, object message) => JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = "1", changes = new[] { new { field = "messages", value = new { messaging_product = "whatsapp", metadata = new { phone_number_id = phoneNumberId }, messages = new[] { message } } } } } },
        });

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal($"https://graph.facebook.com/v27.0/{Id}/messages", request.RequestUri!.ToString());
            Assert.Equal("Bearer test-access", request.Headers.Authorization!.ToString());
            Sent.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        public static Dictionary<string, string?> Settings => new()
        {
            ["WhatsApp:Enabled"] = "true",
            ["WhatsApp:Number"] = Number,
            ["WhatsApp:PhoneNumberId"] = Id,
            ["WhatsApp:AppSecret"] = AppSecret,
            ["WhatsApp:VerifyToken"] = VerifyToken,
            ["WhatsApp:AccessToken"] = "test-access",
        };
    }

    [Fact]
    public async Task Code_requests_are_rate_limited_per_user()
    {
        var token = TestTokens.Create(Guid.CreateVersion7(), emailVerified: false);
        await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "owner" }""");
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 7; i++)
        {
            statuses.Add((await SendAsync(HttpMethod.Post, $"/profile/v1/me/contacts/{Guid.CreateVersion7()}/verification/confirm", token, """{ "code": "123456" }""")).Status);
        }

        Assert.Equal([.. Enumerable.Repeat(HttpStatusCode.NotFound, 6), HttpStatusCode.TooManyRequests], statuses);
    }

    private async Task<(Guid Advertiser, Guid ListingId)> PublishedListingAsync()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990004", Details(PropertyType.Condo), rooms: 1);
        var id = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
        await RunAsync(host, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));
        return (advertiser, id);
    }

    private async Task<(HttpStatusCode Status, JsonElement Body, string Raw)> SendAsync(HttpMethod method, string path, string? token, string? json = null, ApiFactory? factory = null)
    {
        using var client = (factory ?? Factory).CreateClient();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        var body = raw.Length == 0 ? default : JsonDocument.Parse(raw).RootElement.Clone();
        return (response.StatusCode, body, raw);
    }

    private sealed class CapturingSender : IVerificationCodeSender
    {
        public List<VerificationMessage> Sent { get; } = [];

        public bool IsAvailable => true;

        public Task SendAsync(VerificationMessage message, CancellationToken cancellationToken)
        {
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    /// <summary><paramref name="sender"/> null keeps the host's own choice: "no provider" outside Development.</summary>
    private sealed class ApiFactory(DatabaseFixture db, TimeProvider clock, IVerificationCodeSender? sender, FakeMeta? whatsApp = null) : WebApplicationFactory<Program>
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
                ["Profile:TermsVersion"] = "0",
                ["WantedOutbox:Enabled"] = "false",
                ["MessagingOutbox:Enabled"] = "false",
                ["Notifications:ConsumerEnabled"] = "false",
                ["AdminEvents:ConsumerEnabled"] = "false",
                ["Notifications:DispatcherEnabled"] = "false",
                ["Profile:DeletionWorkerEnabled"] = "false",
                ["ProfileRateLimits:CodeRequestsPerHour"] = "6",
                ["KeycloakAdmin:Enabled"] = "false",
                ["Advertiser:DevelopmentCodeLog"] = "true",
                ["Auth:Authority"] = TestTokens.Issuer,
                ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
            }));
            if (whatsApp is not null)
            {
                builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeMeta.Settings));
            }

            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(clock);
                if (whatsApp is not null)
                {
                    services.AddHttpClient<IWhatsAppReplies, ShweEain.Profile.Infrastructure.CloudApiWhatsAppReplies>().ConfigurePrimaryHttpMessageHandler(() => whatsApp);
                }

                if (sender is not null)
                {
                    services.Replace(ServiceDescriptor.Singleton<IVerificationCodeSender>(sender));
                }

                TestTokens.UseTestKeys(services);
            });
        }
    }
}
