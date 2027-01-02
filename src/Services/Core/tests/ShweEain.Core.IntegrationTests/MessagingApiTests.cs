using System.Net;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShweEain.Listing.Infrastructure.Persistence.Migrations;
using ShweEain.Notification.Application;
using ShweEain.Profile.Application;
using ShweEain.Testing;
using ShweEain.Wanted.Infrastructure.Persistence.Migrations;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Chat, reports and contact reveals through the real Core.Api host (FR-MSG-01..03, Phase 17, ADR-0017): conversations
/// about listings and room requests, unread counts and history, blocks either way, spam limits, consented contact
/// channels, live updates over the SignalR hub, the outbox event without the text, and account deletion.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class MessagingApiTests(DatabaseFixture db) : IDisposable
{
    private const string Conversations = "/messaging/v1/conversations";
    private static readonly int[] FirstRoom = [0];
    private static readonly int[] NoStations = [];
    private static readonly int[] PinnedThenNewest = [0, 5, 4, 3, 2, 1];
    private static readonly string[] NoStrings = [];
    private static readonly string[] NightShifts = ["works_night_shifts"];
    private static readonly string[] QuietHome = ["quiet_home"];
    private static readonly string[] ChatOnly = ["in_app_chat"];
    private static int _price = 3_100;

    private readonly MovableClock _clock = new(DatabaseFixture.Now);
    private ApiFactory? _factory;

    private ApiFactory Factory => _factory ??= new ApiFactory(db, _clock);

    public void Dispose() => _factory?.Dispose();

    [Fact]
    public async Task A_tenant_and_an_advertiser_chat_about_a_listing_with_unread_counts_and_history()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var tenant = User();

        var started = await StartAsync(tenant, "listing", listingId, "Hello, is the room still available?");
        Assert.Equal(HttpStatusCode.Created, started.Status);
        Assert.Equal("no-store", started.CacheControl);
        var id = started.Body.GetProperty("conversation").GetProperty("id").GetGuid();
        Assert.Equal("starter", started.Body.GetProperty("conversation").GetProperty("role").GetString());
        Assert.Equal("Common room near the MRT", started.Body.GetProperty("conversation").GetProperty("titleEn").GetString());
        Assert.DoesNotContain(advertiser.Subject.ToString(), started.Raw, StringComparison.OrdinalIgnoreCase);

        // The event tells Notification who has a new message, never what it says.
        var payload = await db.ScalarAsync<string>("admin", $"SELECT payload::text FROM messaging.outbox WHERE aggregate_id = '{id}'");
        Assert.Contains(advertiser.Subject.ToString(), payload, StringComparison.Ordinal);
        Assert.DoesNotContain("available", payload, StringComparison.Ordinal);

        Assert.Equal(1L, (await SendAsync(HttpMethod.Get, "/messaging/v1/unread-count", advertiser.Token)).Body.GetProperty("count").GetInt64());
        var list = await SendAsync(HttpMethod.Get, Conversations, advertiser.Token);
        var item = list.Body.GetProperty("items").EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == id);
        Assert.Equal("owner", item.GetProperty("role").GetString());
        Assert.Equal(1, item.GetProperty("unread").GetInt64());
        Assert.Equal("Hello, is the room still available?", item.GetProperty("lastMessage").GetString());

        var reply = await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", advertiser.Token, """{ "body": "Yes, you can view it on Saturday." }""");
        Assert.Equal(HttpStatusCode.Created, reply.Status);
        Assert.Equal(0L, (await SendAsync(HttpMethod.Get, "/messaging/v1/unread-count", advertiser.Token)).Body.GetProperty("count").GetInt64());

        var history = await SendAsync(HttpMethod.Get, $"{Conversations}/{id}/messages", tenant.Token);
        Assert.Equal(HttpStatusCode.OK, history.Status);
        Assert.Equal([2L, 1L], history.Body.GetProperty("items").EnumerateArray().Select(m => m.GetProperty("seq").GetInt64()));
        Assert.False(history.Body.GetProperty("items")[0].GetProperty("mine").GetBoolean());
        Assert.True(history.Body.GetProperty("conversation").GetProperty("canSend").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/read", tenant.Token, """{ "seq": 2 }""")).Status);
        Assert.Equal(0L, (await SendAsync(HttpMethod.Get, "/messaging/v1/unread-count", tenant.Token)).Body.GetProperty("count").GetInt64());

        // Starting again about the same listing continues the same conversation.
        var again = await StartAsync(tenant, "listing", listingId, "See you then.");
        Assert.Equal(HttpStatusCode.OK, again.Status);
        Assert.Equal(id, again.Body.GetProperty("conversation").GetProperty("id").GetGuid());

        // The advertiser has not read that: another message at once stays quiet, one after the wait notifies again.
        var events = $"SELECT count(*) FROM messaging.outbox WHERE aggregate_id = '{id}'";
        Assert.Equal(3L, await db.ScalarAsync<long>("admin", events));
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", tenant.Token, """{ "body": "At ten?" }""")).Status);
        Assert.Equal(3L, await db.ScalarAsync<long>("admin", events));
        _clock.Now = DatabaseFixture.Now.AddMinutes(15);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", tenant.Token, """{ "body": "Are you there?" }""")).Status);
        Assert.Equal(4L, await db.ScalarAsync<long>("admin", events));
        _clock.Now = DatabaseFixture.Now;

        // Strangers see nothing.
        var stranger = User();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{Conversations}/{id}/messages", stranger.Token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", stranger.Token, """{ "body": "hi" }""")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/report", stranger.Token, """{ "reason": "spam" }""")).Status);
    }

    [Fact]
    public async Task A_push_gets_the_newest_message_its_reader_has_not_read()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var tenant = User();
        var id = (await StartAsync(tenant, "listing", listingId, "First")).Body.GetProperty("conversation").GetProperty("id").GetGuid();
        async Task<string?> UnreadAsync(Guid reader)
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<INotificationMessageDirectory>().NewestUnreadAsync(reader, id, CancellationToken.None);
        }

        async Task<string> SendTextAsync(string body)
        {
            var sent = await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", tenant.Token, JsonSerializer.Serialize(new { body }));
            Assert.Equal(HttpStatusCode.Created, sent.Status);
            return $"{Conversations}/{id}/messages/{sent.Body.GetProperty("message").GetProperty("id").GetGuid()}";
        }

        Assert.Equal("First", await UnreadAsync(advertiser.Subject));
        Assert.Null(await UnreadAsync(tenant.Subject));
        Assert.Null(await UnreadAsync(User().Subject));

        // As it is now: edited, and never one its sender deleted for everyone.
        var second = await SendTextAsync("Secnod");
        await SendAsync(HttpMethod.Put, second, tenant.Token, """{ "body": "Second" }""");
        Assert.Equal("Second", await UnreadAsync(advertiser.Subject));
        await SendAsync(HttpMethod.Delete, second, tenant.Token);
        Assert.Equal("First", await UnreadAsync(advertiser.Subject));

        await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/read", advertiser.Token, """{ "seq": 2 }""");
        Assert.Null(await UnreadAsync(advertiser.Subject));
        await SendTextAsync("Third");
        Assert.Equal("Third", await UnreadAsync(advertiser.Subject));
        await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/block", advertiser.Token);
        Assert.Null(await UnreadAsync(advertiser.Subject));
    }

    [Fact]
    public async Task The_conversation_someone_already_started_about_an_ad_can_be_found_again_by_them_only()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var tenant = User();
        var about = $"{Conversations}/about?subjectKind=listing&subjectId={listingId}";
        async Task<JsonElement> FindAsync(string token)
        {
            var found = await SendAsync(HttpMethod.Get, about, token);
            Assert.Equal(HttpStatusCode.OK, found.Status);
            Assert.Equal("no-store", found.CacheControl);
            return found.Body.GetProperty("conversationId");
        }

        Assert.Equal(JsonValueKind.Null, (await FindAsync(tenant.Token)).ValueKind);
        var id = (await StartAsync(tenant, "listing", listingId, "Is it free?")).Body.GetProperty("conversation").GetProperty("id").GetGuid();
        Assert.Equal(id, (await FindAsync(tenant.Token)).GetGuid());

        // Removed from the list, it is still the one a new message goes to.
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/hide", tenant.Token)).Status);
        Assert.Equal(id, (await FindAsync(tenant.Token)).GetGuid());

        Assert.Equal(JsonValueKind.Null, (await FindAsync(advertiser.Token)).ValueKind);
        Assert.Equal(JsonValueKind.Null, (await FindAsync(User().Token)).ValueKind);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, about, null)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, $"{Conversations}/about?subjectKind=house&subjectId={listingId}", tenant.Token)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, $"{Conversations}/about?subjectKind=listing", tenant.Token)).Status);
    }

    [Fact]
    public async Task Signed_in_users_with_a_verified_email_only_and_never_about_their_own_ad()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var body = JsonSerializer.Serialize(new { subjectKind = "listing", subjectId = listingId, body = "Hi" });
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, Conversations, null, body)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, Conversations, TestTokens.Create(Guid.CreateVersion7(), roles: []), body)).Status);
        var unverified = await SendAsync(HttpMethod.Post, Conversations, TestTokens.Create(Guid.CreateVersion7(), emailVerified: false), body);
        Assert.Equal(HttpStatusCode.Forbidden, unverified.Status);
        Assert.Equal("messaging.email_unverified", unverified.Body.GetProperty("code").GetString());
        Assert.Equal("messaging.own_subject", (await StartAsync(advertiser, "listing", listingId, "Hi")).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await StartAsync(User(), "listing", Guid.CreateVersion7(), "Hi")).Status);
    }

    [Fact]
    public async Task Bodies_are_read_strictly_and_hidden_characters_are_refused()
    {
        var (_, listingId) = await PublishedListingAsync();
        var tenant = User();
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, Conversations, tenant.Token, JsonSerializer.Serialize(new { subjectKind = "listing", subjectId = listingId, body = "Hi", extra = 1 }))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, Conversations, tenant.Token, JsonSerializer.Serialize(new { subjectKind = "house", subjectId = listingId, body = "Hi" }))).Status);
        var hidden = await StartAsync(tenant, "listing", listingId, "Hi\u202Ethere");
        Assert.Equal("messaging.message_invalid_characters", hidden.Body.GetProperty("code").GetString());
        var tooLong = await StartAsync(tenant, "listing", listingId, new string('a', 2001));
        Assert.Equal("messaging.message_too_long", tooLong.Body.GetProperty("code").GetString());
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM messaging.conversation WHERE starter_id = '{tenant.Subject}'"));
    }

    [Fact]
    public async Task An_advertiser_messages_a_room_request_poster_and_a_block_stops_both_sides()
    {
        var (advertiser, _) = await PublishedListingAsync();
        var seeker = User();
        var posted = await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", seeker.Token, WantedRequest());
        Assert.True(posted.Status == HttpStatusCode.Created, posted.Raw);
        var requestId = posted.Body.GetProperty("ad").GetProperty("id").GetGuid();

        var started = await StartAsync(advertiser, "wanted_request", requestId, "I have a common room near Bishan.");
        Assert.Equal(HttpStatusCode.Created, started.Status);
        var id = started.Body.GetProperty("conversation").GetProperty("id").GetGuid();
        Assert.Equal("wanted_request", started.Body.GetProperty("conversation").GetProperty("subjectKind").GetString());

        // The seeker reports the message and blocks the advertiser in one step.
        var messageId = started.Body.GetProperty("message").GetProperty("id").GetGuid();
        var report = await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/report", seeker.Token, JsonSerializer.Serialize(new { reason = "spam", messageId, block = true }));
        Assert.Equal(HttpStatusCode.NoContent, report.Status);
        Assert.Equal("I have a common room near Bishan.", await db.ScalarAsync<string>("admin", $"SELECT evidence FROM messaging.report WHERE conversation_id = '{id}'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.user_block WHERE user_id = '{seeker.Subject}' AND blocked_user_id = '{advertiser.Subject}'"));

        var blocked = await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", advertiser.Token, """{ "body": "Hello?" }""");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.Status);
        Assert.Equal("messaging.blocked", blocked.Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", seeker.Token, """{ "body": "Hello?" }""")).Status);
        var history = await SendAsync(HttpMethod.Get, $"{Conversations}/{id}/messages", advertiser.Token);
        Assert.False(history.Body.GetProperty("conversation").GetProperty("canSend").GetBoolean());

        // Blocking straight from a conversation needs no report; strangers cannot use it.
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/block", advertiser.Token)).Status);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.user_block WHERE user_id = '{advertiser.Subject}' AND blocked_user_id = '{seeker.Subject}'"));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/block", User().Token)).Status);
    }

    [Fact]
    public async Task The_block_list_names_the_conversation_and_unblocking_lets_both_write_again()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var otherListing = await PublishAsync(advertiser, ["in_app_chat"]);
        var tenant = User();
        var first = (await StartAsync(tenant, "listing", listingId, "About the first")).Body.GetProperty("conversation").GetProperty("id").GetGuid();
        var latest = (await StartAsync(tenant, "listing", otherListing, "About the second")).Body.GetProperty("conversation").GetProperty("id").GetGuid();

        // The tenant met the advertiser through the first listing: that conversation is shown, also once it is hidden.
        await SendAsync(HttpMethod.Post, $"{Conversations}/{first}/block", tenant.Token);
        await SendAsync(HttpMethod.Post, $"{Conversations}/{first}/hide", tenant.Token);
        var mine = await SendAsync(HttpMethod.Get, "/profile/v1/me/blocks", tenant.Token);
        var block = Assert.Single(mine.Body.GetProperty("items").EnumerateArray());
        Assert.Equal(first, block.GetProperty("conversation").GetProperty("id").GetGuid());
        Assert.Equal("starter", block.GetProperty("conversation").GetProperty("role").GetString());
        Assert.Equal("listing", block.GetProperty("conversation").GetProperty("subjectKind").GetString());
        Assert.False(string.IsNullOrEmpty(block.GetProperty("conversation").GetProperty("titleEn").GetString()));
        Assert.DoesNotContain(advertiser.Subject.ToString(), mine.Raw, StringComparison.OrdinalIgnoreCase);

        // The test clock stands still: make one conversation older.
        await db.ExecuteAsync("admin", $"UPDATE messaging.conversation SET last_message_at = last_message_at - interval '1 hour' WHERE id = '{first}'");

        // The advertiser learns nothing from it; their own block has no source listing and shows the latest conversation.
        Assert.Empty((await SendAsync(HttpMethod.Get, "/profile/v1/me/blocks", advertiser.Token)).Body.GetProperty("items").EnumerateArray());
        await SendAsync(HttpMethod.Post, $"{Conversations}/{latest}/block", advertiser.Token);
        var theirs = Assert.Single((await SendAsync(HttpMethod.Get, "/profile/v1/me/blocks", advertiser.Token)).Body.GetProperty("items").EnumerateArray());
        Assert.Equal(latest, theirs.GetProperty("conversation").GetProperty("id").GetGuid());
        Assert.Equal("owner", theirs.GetProperty("conversation").GetProperty("role").GetString());

        // Writing works again only when neither blocks the other.
        const string body = """{ "body": "Hello again" }""";
        var offensive = await SendAsync(HttpMethod.Post, $"{Conversations}/{latest}/messages", tenant.Token, """{ "body": "Fuck you" }""");
        Assert.Equal(HttpStatusCode.BadRequest, offensive.Status);
        Assert.Equal("messaging.message_offensive", offensive.Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/profile/v1/me/blocks/{block.GetProperty("blockId").GetGuid()}", tenant.Token)).Status);
        Assert.Equal("messaging.blocked", (await SendAsync(HttpMethod.Post, $"{Conversations}/{latest}/messages", tenant.Token, body)).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/profile/v1/me/blocks/{theirs.GetProperty("blockId").GetGuid()}", advertiser.Token)).Status);
        Assert.True((await SendAsync(HttpMethod.Post, $"{Conversations}/{latest}/messages", tenant.Token, body)).Status is HttpStatusCode.OK or HttpStatusCode.Created);
    }

    [Fact]
    public async Task Contact_reveal_returns_verified_consented_offeredand_is_counted_per_day()
    {
        var advertiser = User();
        await BecomeAdvertiserAsync(advertiser);
        var shown = await AddContactAsync(advertiser, "phone", "9123 4567", show: true, verify: true);
        await AddContactAsync(advertiser, "whatsapp", "9123 4567", show: true, verify: false);
        await AddContactAsync(advertiser, "telegram", "room_owner_sg", show: false, verify: true);
        var listingId = await PublishAsync(advertiser, ["in_app_chat", "phone", "whatsapp", "telegram"]);

        var tenant = User();
        var revealed = await SendAsync(HttpMethod.Post, $"/messaging/v1/listings/{listingId}/contact", tenant.Token);
        Assert.Equal(HttpStatusCode.OK, revealed.Status);
        Assert.Equal("no-store", revealed.CacheControl);
        var channel = Assert.Single(revealed.Body.GetProperty("channels").EnumerateArray());
        Assert.Equal("phone", channel.GetProperty("kind").GetString());
        Assert.Equal(shown, channel.GetProperty("value").GetString());
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM messaging.contact_reveal WHERE user_id = '{tenant.Subject}'"));

        // Never to anonymous callers, never in the public listing page.
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, $"/messaging/v1/listings/{listingId}/contact", null)).Status);
        var page = await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null);
        Assert.DoesNotContain(shown, page.Raw, StringComparison.Ordinal);

        // Blocked either way: refused.
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/profile/v1/me/blocks", tenant.Token, JsonSerializer.Serialize(new { listingId }))).Status);
        Assert.Equal("messaging.blocked", (await SendAsync(HttpMethod.Post, $"/messaging/v1/listings/{listingId}/contact", tenant.Token)).Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Connected_apps_receive_new_messages_and_read_receipts_live()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var tenant = User();

        Assert.Equal(HttpStatusCode.Unauthorized, await HubStatusWithoutTokenAsync());
        using var socket = await ConnectHubAsync(advertiser.Token);
        var started = await StartAsync(tenant, "listing", listingId, "Live hello");
        var id = started.Body.GetProperty("conversation").GetProperty("id").GetGuid();

        var message = await ReceiveInvocationAsync(socket, "message");
        Assert.Equal(id, message.GetProperty("conversationId").GetGuid());
        Assert.Equal("Live hello", message.GetProperty("body").GetString());
        Assert.False(message.GetProperty("mine").GetBoolean());

        await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", advertiser.Token, """{ "body": "Hi!" }""");
        Assert.True((await ReceiveInvocationAsync(socket, "message")).GetProperty("mine").GetBoolean());
        await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/read", tenant.Token, """{ "seq": 2 }""");
        var read = await ReceiveInvocationAsync(socket, "read");
        Assert.Equal(2, read.GetProperty("seq").GetInt64());
    }

    [Fact]
    public async Task Messages_can_be_answered_reacted_to_and_deleted_for_oneself()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var tenant = User();
        var started = await StartAsync(tenant, "listing", listingId, "Is it free?");
        var id = started.Body.GetProperty("conversation").GetProperty("id").GetGuid();
        var first = started.Body.GetProperty("message").GetProperty("id").GetGuid();
        using var socket = await ConnectHubAsync(tenant.Token);

        var reply = await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", advertiser.Token, JsonSerializer.Serialize(new { body = "Yes", replyToId = first }));
        Assert.True(reply.Status == HttpStatusCode.Created, reply.Raw);
        Assert.Equal("Is it free?", reply.Body.GetProperty("message").GetProperty("replyTo").GetProperty("body").GetString());
        Assert.True((await ReceiveInvocationAsync(socket, "message")).GetProperty("replyTo").GetProperty("mine").GetBoolean());

        var reaction = $"{Conversations}/{id}/messages/{first}/reaction";
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Put, reaction, advertiser.Token, """{ "reaction": "like" }""")).Status);
        var live = await ReceiveInvocationAsync(socket, "reaction");
        Assert.Equal(first, live.GetProperty("messageId").GetGuid());
        Assert.Equal("like", live.GetProperty("otherReaction").GetString());
        Assert.Equal(JsonValueKind.Null, live.GetProperty("myReaction").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, reaction, advertiser.Token, """{ "reaction": "<b>" }""")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Put, reaction, User().Token, """{ "reaction": "like" }""")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Put, reaction, null, """{ "reaction": "like" }""")).Status);

        // The service itself cannot change what was written.
        var changed = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.ExecuteAsync("shweeain_core", $"UPDATE messaging.message SET body = 'x' WHERE id = '{first}'"));
        Assert.Equal("42501", changed.SqlState);

        // Their own reactions are in the advertiser's data.
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var sources = scope.ServiceProvider.GetServices<ShweEain.BuildingBlocks.Infrastructure.Persistence.IPersonalDataSource>().Single(s => s.GetType().Name == "MessagingPersonalData");
            var sections = await sources.ReadAsync(new(advertiser.Subject, DatabaseFixture.Now), CancellationToken.None);
            Assert.Contains(sections, s => s.ToString()!.Contains("chatReactions", StringComparison.Ordinal) && s.ToString()!.Contains("like", StringComparison.Ordinal));
        }

        // The newest message, deleted by the tenant: gone from their page, list and quotes; the advertiser keeps it.
        var second = reply.Body.GetProperty("message").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages/{second}/hide", User().Token)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages/{second}/hide", tenant.Token)).Status);
        Assert.Equal(second, (await ReceiveInvocationAsync(socket, "hidden")).GetProperty("messageId").GetGuid());
        var mine = Assert.Single((await SendAsync(HttpMethod.Get, $"{Conversations}/{id}/messages", tenant.Token)).Body.GetProperty("items").EnumerateArray());
        Assert.Equal("like", mine.GetProperty("otherReaction").GetString());
        Assert.Equal("Is it free?", (await SendAsync(HttpMethod.Get, Conversations, tenant.Token)).Body.GetProperty("items")[0].GetProperty("lastMessage").GetString());
        Assert.Equal(2, (await SendAsync(HttpMethod.Get, $"{Conversations}/{id}/messages", advertiser.Token)).Body.GetProperty("items").GetArrayLength());
        Assert.Equal("Yes", (await SendAsync(HttpMethod.Get, Conversations, advertiser.Token)).Body.GetProperty("items")[0].GetProperty("lastMessage").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", tenant.Token, JsonSerializer.Serialize(new { body = "?", replyToId = second }))).Status);
    }

    [Fact]
    public async Task Conversations_can_be_pinned_and_messages_starred_for_oneself_only()
    {
        var tenant = User();
        var conversations = new List<(Caller Advertiser, Guid Id, Guid Message)>();
        for (var i = 0; i < 6; i++)
        {
            var (advertiser, listingId) = await PublishedListingAsync();
            var started = await StartAsync(tenant, "listing", listingId, $"Question {i}");
            conversations.Add((advertiser, started.Body.GetProperty("conversation").GetProperty("id").GetGuid(), started.Body.GetProperty("message").GetProperty("id").GetGuid()));
            _clock.Now = _clock.Now.AddMinutes(1);
        }

        string Pin(int i) => $"{Conversations}/{conversations[i].Id}/pin";
        string Star(int i) => $"{Conversations}/{conversations[i].Id}/messages/{conversations[i].Message}/star";
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Put, Pin(i), tenant.Token)).Status);
        }

        var refused = await SendAsync(HttpMethod.Put, Pin(5), tenant.Token);
        Assert.Equal((HttpStatusCode.Conflict, "messaging.pin_limit"), (refused.Status, refused.Body.GetProperty("code").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Put, Pin(0), User().Token)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Put, Pin(0), null)).Status);
        for (var i = 1; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, Pin(i), tenant.Token)).Status);
        }

        var list = (await SendAsync(HttpMethod.Get, Conversations, tenant.Token)).Body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([.. PinnedThenNewest.Select(i => conversations[i].Id)], list.Select(c => c.GetProperty("id").GetGuid()));
        Assert.Equal([true, false, false, false, false, false], list.Select(c => c.GetProperty("pinned").GetBoolean()));
        Assert.False((await SendAsync(HttpMethod.Get, Conversations, conversations[0].Advertiser.Token)).Body.GetProperty("items")[0].GetProperty("pinned").GetBoolean());

        // Stars, latest first, page by page.
        using var factory = Factory.WithWebHostBuilder(b => b.UseSetting("Messaging:StarredPageSize", "2"));
        using var client = factory.CreateClient();
        foreach (var i in new[] { 2, 0, 4 })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Put, Star(i), tenant.Token)).Status);
            _clock.Now = _clock.Now.AddMinutes(1);
        }

        var texts = new List<string?>();
        string? cursor = null;
        do
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/messaging/v1/starred" + (cursor is null ? "" : $"?cursor={cursor}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tenant.Token);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var page = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            texts.AddRange(page.GetProperty("items").EnumerateArray().Select(s => s.GetProperty("message").GetProperty("body").GetString()));
            cursor = page.GetProperty("nextCursor").GetString();
        }
        while (cursor is not null);
        Assert.Equal(["Question 4", "Question 0", "Question 2"], texts);

        var starred = (await SendAsync(HttpMethod.Get, "/messaging/v1/starred", tenant.Token)).Body.GetProperty("items")[0];
        Assert.Equal(("listing", "starter", "Common room near the MRT"), (starred.GetProperty("subjectKind").GetString(), starred.GetProperty("role").GetString(), starred.GetProperty("titleEn").GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, "/messaging/v1/starred?cursor=x", tenant.Token)).Status);
        Assert.Equal(0, (await SendAsync(HttpMethod.Get, "/messaging/v1/starred", conversations[4].Advertiser.Token)).Body.GetProperty("items").GetArrayLength());
        Assert.False((await SendAsync(HttpMethod.Get, $"{Conversations}/{conversations[4].Id}/messages", conversations[4].Advertiser.Token)).Body.GetProperty("items")[0].GetProperty("starred").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Put, Star(0), User().Token)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, Star(0), tenant.Token)).Status);
        Assert.Equal(2, (await SendAsync(HttpMethod.Get, "/messaging/v1/starred", tenant.Token)).Body.GetProperty("items").GetArrayLength());

        // Both are in the tenant's data and not in the advertiser's.
        await using var scope = Factory.Services.CreateAsyncScope();
        var source = scope.ServiceProvider.GetServices<ShweEain.BuildingBlocks.Infrastructure.Persistence.IPersonalDataSource>().Single(s => s.GetType().Name == "MessagingPersonalData");
        foreach (var (person, has) in new[] { (tenant.Subject, true), (conversations[0].Advertiser.Subject, false) })
        {
            var sections = (await source.ReadAsync(new(person, DatabaseFixture.Now), CancellationToken.None)).Select(s => s.ToString()!).ToList();
            Assert.Equal(has, sections.Single(s => s.Contains("chatStars", StringComparison.Ordinal)).Contains("starredAt", StringComparison.Ordinal));
            Assert.Equal(has, System.Text.RegularExpressions.Regex.IsMatch(sections.Single(s => s.Contains("startedByMe", StringComparison.Ordinal)), "\"pinnedAt\": \"2"));
        }
    }

    [Fact]
    public async Task Messages_can_be_edited_and_deleted_for_everyone_and_every_version_stays_for_reports()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var tenant = User();
        var started = await StartAsync(tenant, "listing", listingId, "Hello");
        var id = started.Body.GetProperty("conversation").GetProperty("id").GetGuid();
        using var socket = await ConnectHubAsync(tenant.Token);
        var sent = await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", advertiser.Token, JsonSerializer.Serialize(new { body = "Pay first" }));
        var message = sent.Body.GetProperty("message").GetProperty("id").GetGuid();
        Assert.Equal(JsonValueKind.String, sent.Body.GetProperty("message").GetProperty("editableUntil").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await ReceiveInvocationAsync(socket, "message")).GetProperty("editableUntil").ValueKind);
        var url = $"{Conversations}/{id}/messages/{message}";

        foreach (var text in new[] { "Pay soon", "See it first" })
        {
            var edited = await SendAsync(HttpMethod.Put, url, advertiser.Token, JsonSerializer.Serialize(new { body = text }));
            Assert.True(edited.Status == HttpStatusCode.OK, edited.Raw);
            var live = await ReceiveInvocationAsync(socket, "changed");
            Assert.Equal((text, true, false), (live.GetProperty("body").GetString(), live.GetProperty("edited").GetBoolean(), live.GetProperty("mine").GetBoolean()));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Put, url, tenant.Token, """{ "body": "x" }""")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Put, url, null, """{ "body": "x" }""")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, url, advertiser.Token, """{ "body": " " }""")).Status);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, url, tenant.Token)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Delete, url, null)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, url, advertiser.Token)).Status);
        Assert.True((await ReceiveInvocationAsync(socket, "changed")).GetProperty("deleted").GetBoolean());
        var page = await SendAsync(HttpMethod.Get, $"{Conversations}/{id}/messages", tenant.Token);
        Assert.DoesNotContain("Pay", page.Raw, StringComparison.Ordinal);
        Assert.DoesNotContain("See it", page.Raw, StringComparison.Ordinal);
        Assert.True((await SendAsync(HttpMethod.Get, Conversations, tenant.Token)).Body.GetProperty("items")[0].GetProperty("lastMessageDeleted").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/report", tenant.Token, """{ "reason": "scam" }""")).Status);
        Assert.Equal("Pay first\n[edited] Pay soon\n[edited] See it first\n[deleted by the sender]",
            await db.ScalarAsync<string>("admin", $"SELECT evidence FROM messaging.report WHERE conversation_id = '{id}'"));

        // The service can neither change nor remove an old version.
        foreach (var sql in new[] { $"UPDATE messaging.message_edit SET body = 'x' WHERE message_id = '{message}'", $"DELETE FROM messaging.message_edit WHERE message_id = '{message}'" })
        {
            Assert.Equal("42501", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.ExecuteAsync("shweeain_core", sql))).SqlState);
        }

        // Everything the sender wrote is in their data, also what they deleted.
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var source = scope.ServiceProvider.GetServices<ShweEain.BuildingBlocks.Infrastructure.Persistence.IPersonalDataPages>().Single(p => p.FileName == "messages.json");
            var pages = new List<string>();
            await foreach (var part in source.ReadAsync(advertiser.Subject, CancellationToken.None))
            {
                pages.Add(part);
            }

            Assert.All(["Pay first", "Pay soon", "See it first"], text => Assert.Contains(text, string.Concat(pages), StringComparison.Ordinal));
        }

        // The conversation goes with the account, with every version.
        await db.ExecuteAsync("shweeain_core", $"DELETE FROM messaging.conversation WHERE id = '{id}'");
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM messaging.message_edit WHERE message_id = '{message}'"));
    }

    [Fact]
    public async Task New_conversations_are_limited_per_day()
    {
        var advertiser = User();
        await BecomeAdvertiserAsync(advertiser);
        using var limited = Factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?> { ["Messaging:NewConversationsPerDay"] = "1" })));
        var first = await PublishAsync(advertiser, ["in_app_chat"]);
        var second = await PublishAsync(advertiser, ["in_app_chat"]);
        var tenant = User();
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(limited, HttpMethod.Post, Conversations, tenant.Token, Start("listing", first, "1"))).Status);
        var refused = await SendAsync(limited, HttpMethod.Post, Conversations, tenant.Token, Start("listing", second, "2"));
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.Status);
        Assert.Equal("messaging.daily_limit", refused.Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_room_request_can_always_be_messaged_also_when_the_chat_was_not_chosen()
    {
        var (advertiser, _) = await PublishedListingAsync();
        var json = WantedRequest();
        Assert.Contains("\"in_app_chat\"", json, StringComparison.Ordinal);
        var posted = await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", User().Token, json.Replace("\"in_app_chat\"", "\"viber\"", StringComparison.Ordinal));
        Assert.True(posted.Status == HttpStatusCode.Created, posted.Raw);
        var id = posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
        Assert.Equal(["in_app_chat", "viber"], posted.Body.GetProperty("ad").GetProperty("contactChannels").EnumerateArray().Select(c => c.GetString()));

        // A request from before the chat was always offered gets it from the migration, first in the list and only once.
        await db.ExecuteAsync("admin", $"UPDATE wanted.wanted_ad SET contact_channels = '{{phone,viber}}' WHERE id = '{id}'");
        Assert.Equal(HttpStatusCode.Conflict, (await StartAsync(advertiser, "wanted_request", id, "Hi")).Status);
        await db.ExecuteAsync("admin", WantedChatAlwaysOffered.AddChat);
        await db.ExecuteAsync("admin", WantedChatAlwaysOffered.AddChat);
        Assert.Equal("in_app_chat,phone,viber", await db.ScalarAsync<string>("admin", $"SELECT array_to_string(contact_channels, ',') FROM wanted.wanted_ad WHERE id = '{id}'"));
        Assert.Equal(HttpStatusCode.Created, (await StartAsync(advertiser, "wanted_request", id, "Hi")).Status);
    }

    [Fact]
    public async Task A_listing_can_always_be_messaged_also_when_only_a_phone_number_was_chosen()
    {
        var advertiser = User();
        await BecomeAdvertiserAsync(advertiser);
        foreach (var channels in new string[][] { ["phone"], [] })
        {
            var listingId = await PublishAsync(advertiser, channels);
            var started = await StartAsync(User(), "listing", listingId, "Hi");
            Assert.True(started.Status == HttpStatusCode.Created, started.Raw);
        }

        // An ad from before the chat was always offered gets it from the migration, first in the list and only once.
        var old = await PublishAsync(advertiser, ["phone"]);
        var offered = $"SELECT array_to_string(contact_channels, ',') FROM listing.listing WHERE id = '{old}'";
        await db.ExecuteAsync("admin", $"UPDATE listing.listing SET contact_channels = '{{phone,viber}}' WHERE id = '{old}'");
        Assert.Equal(HttpStatusCode.Conflict, (await StartAsync(User(), "listing", old, "Hi")).Status);
        await db.ExecuteAsync("admin", ChatAlwaysOffered.AddChat);
        await db.ExecuteAsync("admin", ChatAlwaysOffered.AddChat);
        Assert.Equal("in_app_chat,phone,viber", await db.ScalarAsync<string>("admin", offered));
        Assert.Equal(HttpStatusCode.Created, (await StartAsync(User(), "listing", old, "Hi")).Status);
    }

    [Fact]
    public async Task Deleting_an_account_removes_its_conversations_and_closing_stops_writing()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var tenant = User();
        var id = (await StartAsync(tenant, "listing", listingId, "Hello")).Body.GetProperty("conversation").GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, "/profile/v1/me/deletion", tenant.Token)).Status);
        var closing = await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", tenant.Token, """{ "body": "still here" }""");
        Assert.Equal("messaging.account_closing", closing.Body.GetProperty("code").GetString());
        Assert.Equal("messaging.blocked", (await SendAsync(HttpMethod.Post, $"{Conversations}/{id}/messages", advertiser.Token, """{ "body": "hello?" }""")).Body.GetProperty("code").GetString());

        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var closure = scope.ServiceProvider.GetServices<IAccountClosureParticipant>().Single(p => p.GetType().Name == "MessagingAccountClosure");
            await closure.OnAccountDeletingAsync(tenant.Subject, CancellationToken.None);
        }

        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM messaging.conversation WHERE id = '{id}'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM messaging.message WHERE conversation_id = '{id}'"));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{Conversations}/{id}/messages", advertiser.Token)).Status);
    }

    private static Caller User()
    {
        var subject = Guid.CreateVersion7();
        return new Caller(subject, TestTokens.Create(subject, emailVerified: true));
    }

    private static string Start(string kind, Guid subjectId, string body) => JsonSerializer.Serialize(new { subjectKind = kind, subjectId, body });

    private Task<Response> StartAsync(Caller caller, string kind, Guid subjectId, string body) =>
        SendAsync(HttpMethod.Post, Conversations, caller.Token, Start(kind, subjectId, body));

    private static string WantedRequest() => JsonSerializer.Serialize(new
    {
        kind = "room_wanted",
        criteria = new { stationIds = NoStations, lineCodes = NoStrings, budget = new { max = 900, basis = "per_room" }, roomTypes = NoStrings, groupSize = 1, moveIn = "2027-02-01", flexibleDays = 7 },
        lifestyle = new { aboutMe = NightShifts, lookingFor = QuietHome },
        description = new { en = "Quiet nurse looking for a common room." },
        contactChannels = ChatOnly,
    });

    private async Task BecomeAdvertiserAsync(Caller advertiser)
    {
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", advertiser.Token, """{ "advertiserType": "owner" }""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/profile/v1/me/advertiser/declarations", advertiser.Token, """{ "version": 1 }""")).Status);
    }

    /// <summary>Adds a contact channel; verification is set directly (the code flow has its own tests). Returns the stored value.</summary>
    private async Task<string> AddContactAsync(Caller advertiser, string kind, string value, bool show, bool verify)
    {
        var created = await SendAsync(HttpMethod.Post, "/profile/v1/me/contacts", advertiser.Token, JsonSerializer.Serialize(new { kind, value, showOnListings = show }));
        Assert.True(created.Status == HttpStatusCode.Created, created.Raw);
        var id = created.Body.GetProperty("id").GetGuid();
        if (verify)
        {
            await db.ExecuteAsync("admin", $"UPDATE profile.contact_channel SET verified_at = now() WHERE id = '{id}'");
        }

        return created.Body.GetProperty("value").GetString()!;
    }

    private async Task<(Caller Advertiser, Guid ListingId)> PublishedListingAsync()
    {
        var advertiser = User();
        await BecomeAdvertiserAsync(advertiser);
        return (advertiser, await PublishAsync(advertiser, ["in_app_chat"]));
    }

    private Task<Guid> PublishAsync(Caller advertiser, string[] channels) => PublishAsync(Factory, advertiser, channels);

    private static async Task<Guid> PublishAsync(WebApplicationFactory<Program> factory, Caller advertiser, string[] channels)
    {
        var price = Interlocked.Increment(ref _price);
        var data = JsonSerializer.Serialize(new
        {
            countryCode = "SG",
            postalCode = "990002",
            unitNumber = $"#11-{price}",
            property = new { propertyType = "hdb", flatType = "four_room", ownerStaying = "yes" },
            rooms = new object[] { new { roomType = "common", bathroomType = "shared", maxOccupancy = 1 } },
            offer = new
            {
                arrangement = "whole_room",
                roomIndexes = FirstRoom,
                priceAmount = price,
                priceBasis = "per_room",
                deposit = new { status = "required", months = 1 },
                agentFee = new { status = "none" },
                utilities = new { status = "included" },
                maxOccupancy = 1,
                availableFrom = "2027-01-15",
                minLeaseMonths = 6,
            },
            text = new { titleEn = "Common room near the MRT", descriptionEn = "Bright common room, shared bathroom, near the station." },
            contactChannels = channels,
        });
        var created = await SendAsync(factory, HttpMethod.Post, "/listings/v1/drafts", advertiser.Token, $$"""{ "data": {{data}} }""");
        Assert.True(created.Status == HttpStatusCode.Created, created.Raw);
        var published = await SendAsync(factory, HttpMethod.Post, $"/listings/v1/drafts/{created.Body.GetProperty("id").GetGuid()}/publish", advertiser.Token, """{ "version": 1 }""");
        Assert.True(published.Status == HttpStatusCode.Created, published.Raw);
        return published.Body.GetProperty("listingId").GetGuid();
    }

    private async Task<HttpStatusCode> HubStatusWithoutTokenAsync()
    {
        using var client = Factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/messaging/v1/hub", UriKind.Relative));
        return response.StatusCode;
    }

    /// <summary>Connects the way the app does: WebSockets without negotiation, token in the Authorization header.</summary>
    private async Task<WebSocket> ConnectHubAsync(string token)
    {
        var client = Factory.Server.CreateWebSocketClient();
        client.ConfigureRequest = r => r.Headers.Authorization = $"Bearer {token}";
        var socket = await client.ConnectAsync(new Uri("ws://localhost/messaging/v1/hub"), CancellationToken.None);
        await socket.SendAsync(Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e"), WebSocketMessageType.Text, true, CancellationToken.None);
        var handshake = await ReceiveFrameAsync(socket);
        Assert.Equal("{}", handshake);
        return socket;
    }

    private static async Task<JsonElement> ReceiveInvocationAsync(WebSocket socket, string target)
    {
        while (true)
        {
            var frame = await ReceiveFrameAsync(socket);
            using var doc = JsonDocument.Parse(frame);
            if (doc.RootElement.GetProperty("type").GetInt32() == 1 && doc.RootElement.GetProperty("target").GetString() == target)
            {
                return doc.RootElement.GetProperty("arguments")[0].Clone();
            }
        }
    }

    private static async Task<string> ReceiveFrameAsync(WebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var buffer = new byte[16 * 1024];
        var text = new StringBuilder();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, timeout.Token);
            text.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
            var s = text.ToString();
            var end = s.IndexOf('\u001e', StringComparison.Ordinal);
            if (end >= 0)
            {
                return s[..end];
            }
        }
    }

    private Task<Response> SendAsync(HttpMethod method, string path, string? token, string? json = null) => SendAsync(Factory, method, path, token, json);

    private static async Task<Response> SendAsync(WebApplicationFactory<Program> factory, HttpMethod method, string path, string? token, string? json = null)
    {
        using var client = factory.CreateClient();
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
        var body = raw.Length == 0 || !raw.StartsWith('{') ? default : JsonDocument.Parse(raw).RootElement.Clone();
        return new Response(response.StatusCode, body, raw, response.Headers.CacheControl?.ToString() ?? string.Empty);
    }

    private sealed record Response(HttpStatusCode Status, JsonElement Body, string Raw, string CacheControl);

    private sealed record Caller(Guid Subject, string Token);

    private sealed class ApiFactory(DatabaseFixture db, TimeProvider clock) : WebApplicationFactory<Program>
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
                ["Listing:MaintenanceEnabled"] = "false",
                ["Listing:ReviewFirstListing"] = "false",
                ["Listing:StatsFlushSeconds"] = "3600",
                ["Media:CleanupEnabled"] = "false",
                ["Wanted:MaintenanceEnabled"] = "false",
                ["ListingRateLimits:DraftWritesPerMinute"] = "1000",
                ["ListingRateLimits:PublishesPerHour"] = "1000",
                ["WantedRateLimits:ReadsPerMinute"] = "1000",
                ["Messaging:MessagesPerMinute"] = "1000",
                ["Messaging:NewConversationsPerDay"] = "100",
                ["KeycloakAdmin:Enabled"] = "false",
                ["Auth:Authority"] = TestTokens.Issuer,
                ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(clock);
                TestTokens.UseTestKeys(services);
            });
        }
    }
}
