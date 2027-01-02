using System.Collections.Concurrent;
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
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.BuildingBlocks.Infrastructure.Messaging;
using ShweEain.Notification.Application;
using ShweEain.Notification.Domain;
using ShweEain.Notification.Infrastructure;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure;
using ShweEain.Testing;
using static ShweEain.Core.IntegrationTests.SearchReadModelTests;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// The Notification module (FR-NTF-01, Phase 16, ADR-0016): the inbox API, recording of alert and reminder events
/// (idempotent, nothing for a closing account), push dispatch with preferences, quiet hours, the daily cap and the
/// digest, and the whole path saved search → Search matcher → <c>alert.events</c> → inbox.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class NotificationTests(DatabaseFixture db, RabbitMqFixture rabbit) : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private readonly MovableClock _clock = new(DatabaseFixture.Now);
    private ApiFactory? _factory;

    private ApiFactory Factory => _factory ??= new ApiFactory(db, _clock);

    private readonly Ads _ads = new();
    private readonly Chats _chats = new();

    public void Dispose() => _factory?.Dispose();

    private static (Guid Subject, string Token) User()
    {
        var subject = Guid.CreateVersion7();
        return (subject, TestTokens.Create(subject, emailVerified: true));
    }

    private IHost NotificationHost(FakePushSender? sender = null, bool consumer = false) => db.CreateModuleHost("shweeain_core", clock: _clock, configure: builder =>
    {
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Notifications:ConsumerEnabled"] = consumer ? "true" : "false",
            ["Notifications:DispatcherEnabled"] = "false",
            ["Notifications:RetryDelaySeconds"] = "1",
        });
        if (consumer)
        {
            builder.Configuration.AddInMemoryCollection(rabbit.Settings);
        }
        else
        {
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RabbitMq:Host"] = "127.0.0.1", ["RabbitMq:Port"] = "1", ["RabbitMq:VirtualHost"] = "/", ["RabbitMq:Username"] = "unused", ["RabbitMq:Password"] = "unused",
            });
        }

        builder.AddRabbitMq();
        builder.AddNotificationModule();
        builder.Services.AddSingleton<INotificationMemberDirectory>(new Members());
        builder.Services.AddSingleton<INotificationListingDirectory>(_ads);
        builder.Services.AddSingleton<INotificationMessageDirectory>(_chats);
        if (sender is not null)
        {
            builder.Services.Replace(ServiceDescriptor.Singleton<IPushSender>(sender));
        }
    });

    private static async Task<T> WithAsync<TService, T>(IHost host, Func<TService, Task<T>> work)
        where TService : notnull
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private static IncomingNotification Match(Guid user, bool daily = false, string name = "Near work") => new(Guid.CreateVersion7(), user, NotificationKind.SavedSearchMatch,
        JsonSerializer.Serialize(new { savedSearchId = Guid.CreateVersion7(), savedSearchName = name, listingId = Guid.CreateVersion7(), titleEn = "Room", titleMy = (string?)null }), daily);

    private async Task<(HttpStatusCode Status, JsonElement Body, string Raw, string? CacheControl)> SendAsync(HttpMethod method, string path, string? token, string? json = null)
    {
        using var client = Factory.CreateClient();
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
        var body = raw.Length > 0 && raw[0] == '{' ? JsonDocument.Parse(raw).RootElement.Clone() : default;
        return (response.StatusCode, body, raw, response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task The_inbox_api_pages_marks_read_and_keeps_preferences_and_devices_private()
    {
        var (subject, token) = User();
        using var host = NotificationHost();
        for (var i = 0; i < 35; i++)
        {
            _clock.Now = DatabaseFixture.Now.AddSeconds(i);
            Assert.True(await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(Match(subject, name: $"Search {i}"), CancellationToken.None)));
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/notifications/v1/inbox", null)).Status);
        var first = await SendAsync(HttpMethod.Get, "/notifications/v1/inbox", token);
        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.Equal("no-store", first.CacheControl);
        Assert.Equal(35, first.Body.GetProperty("unreadCount").GetInt32());
        var items = first.Body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(30, items.Count);
        Assert.Equal("saved_search_match", items[0].GetProperty("kind").GetString());
        Assert.Equal("Search 34", items[0].GetProperty("data").GetProperty("savedSearchName").GetString());
        var next = first.Body.GetProperty("nextCursor").GetString();
        var second = await SendAsync(HttpMethod.Get, $"/notifications/v1/inbox?cursor={next}", token);
        Assert.Equal(5, second.Body.GetProperty("items").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, second.Body.GetProperty("nextCursor").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, "/notifications/v1/inbox?cursor=nope", token)).Status);

        var id = items[0].GetProperty("id").GetGuid();
        var (_, otherToken) = User();
        Assert.Equal(0, (await SendAsync(HttpMethod.Get, "/notifications/v1/inbox", otherToken)).Body.GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"/notifications/v1/inbox/{id}/read", otherToken)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/notifications/v1/inbox/{id}/read", token)).Status);
        Assert.Equal(34, (await SendAsync(HttpMethod.Get, "/notifications/v1/inbox/unread-count", token)).Body.GetProperty("count").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, "/notifications/v1/inbox/read-all", token)).Status);
        Assert.Equal(0, (await SendAsync(HttpMethod.Get, "/notifications/v1/inbox/unread-count", token)).Body.GetProperty("count").GetInt32());

        var defaults = await SendAsync(HttpMethod.Get, "/notifications/v1/preferences", token);
        Assert.True(defaults.Body.GetProperty("pushEnabled").GetBoolean());
        var changed = await SendAsync(HttpMethod.Put, "/notifications/v1/preferences", token, """{ "wantedAlerts": false }""");
        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.False(changed.Body.GetProperty("wantedAlerts").GetBoolean());
        Assert.True(changed.Body.GetProperty("savedSearchAlerts").GetBoolean());
        Assert.True(defaults.Body.GetProperty("messageText").GetBoolean());
        Assert.True(changed.Body.GetProperty("messageText").GetBoolean());
        await SendAsync(HttpMethod.Put, "/notifications/v1/preferences", token, """{ "messageText": false }""");
        var kept = await SendAsync(HttpMethod.Get, "/notifications/v1/preferences", token);
        Assert.False(kept.Body.GetProperty("messageText").GetBoolean());
        Assert.True(kept.Body.GetProperty("messages").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, "/notifications/v1/preferences", token, """{ "pushEnabled": "yes" }""")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, "/notifications/v1/preferences", token, """{ "other": true }""")).Status);

        var device = $"token-{Guid.NewGuid():N}";
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Put, "/notifications/v1/devices", token, $$"""{ "token": "{{device}}", "platform": "android", "language": "my" }""")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, "/notifications/v1/devices", token, """{ "token": "a b", "platform": "android", "language": "my" }""")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, "/notifications/v1/devices", token, """{ "token": "abc", "platform": "web", "language": "my" }""")).Status);
        // Another account cannot remove it; the owner can.
        await SendAsync(HttpMethod.Post, "/notifications/v1/devices/unregister", otherToken, $$"""{ "token": "{{device}}" }""");
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.device WHERE user_id = '{subject}'"));
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, "/notifications/v1/devices/unregister", token, $$"""{ "token": "{{device}}" }""")).Status);
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.device WHERE user_id = '{subject}'"));
    }

    [Fact]
    public async Task Recording_is_idempotent_and_skips_closing_accounts_and_devices_are_capped()
    {
        var (subject, _) = User();
        using var host = NotificationHost();
        var incoming = Match(subject);
        Assert.True(await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(incoming, CancellationToken.None)));
        Assert.False(await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(incoming, CancellationToken.None)));
        Assert.False(await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(Match(Members.Closing), CancellationToken.None)));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.notification WHERE user_id = '{subject}'"));

        // Eleven devices: the least recently seen one is dropped.
        for (var i = 0; i < 11; i++)
        {
            _clock.Now = DatabaseFixture.Now.AddMinutes(i);
            var token = $"dev-{subject:N}-{i}";
            await WithAsync<NotificationService, bool>(host, async s =>
            {
                await s.RegisterDeviceAsync(subject, token, DevicePlatform.Android, NotificationLanguage.En, CancellationToken.None);
                return true;
            });
        }

        Assert.Equal(10L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.device WHERE user_id = '{subject}'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.device WHERE token = 'dev-{subject:N}-0'"));

        // Account deletion: requested → devices gone; deleted → everything gone.
        await WithAsync<NotificationService, bool>(host, async s =>
        {
            await s.StopPushesAsync(subject, CancellationToken.None);
            return true;
        });
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.device WHERE user_id = '{subject}'"));
        await WithAsync<NotificationService, bool>(host, async s =>
        {
            await s.RemoveAllOfAsync(subject, CancellationToken.None);
            return true;
        });
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.notification WHERE user_id = '{subject}'"));
    }

    [Fact]
    public async Task Pushes_respect_preferences_quiet_hours_the_daily_cap_and_the_digest()
    {
        var sender = new FakePushSender();
        using var host = NotificationHost(sender);
        var (muted, _) = User();
        var (quiet, _) = User();
        var (busy, _) = User();
        var (none, _) = User();
        async Task Device(Guid user, NotificationLanguage language) => await WithAsync<NotificationService, bool>(host, async s =>
        {
            await s.RegisterDeviceAsync(user, $"push-{user:N}", DevicePlatform.Ios, language, CancellationToken.None);
            return true;
        });
        await Device(muted, NotificationLanguage.En);
        await Device(quiet, NotificationLanguage.My);
        await Device(busy, NotificationLanguage.En);
        await WithAsync<NotificationService, NotificationPreference>(host, s => s.ChangePreferencesAsync(muted, null, false, null, null, null, null, CancellationToken.None));

        // 10:00 Singapore: not quiet.
        _clock.Now = DatabaseFixture.Now;
        await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(Match(muted), CancellationToken.None));
        await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(Match(none), CancellationToken.None));
        for (var i = 0; i < 12; i++)
        {
            await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(Match(busy), CancellationToken.None));
        }

        await DispatchAllAsync(host);
        Assert.Equal("muted", await StatusAsync(muted));
        Assert.Equal("no_device", await StatusAsync(none));
        Assert.Equal(10L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.notification WHERE user_id = '{busy}' AND push_status = 'sent'"));
        Assert.Equal(2L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.notification WHERE user_id = '{busy}' AND push_status = 'capped'"));
        Assert.Equal(10, sender.Sent.Count(m => m.Token == $"push-{busy:N}"));

        // Later the same day, in another pass: the cap still holds (each push counts, not each pass).
        _clock.Now = DatabaseFixture.Now.AddHours(2);
        await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(Match(busy), CancellationToken.None));
        await DispatchAllAsync(host);
        Assert.Equal(3L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.notification WHERE user_id = '{busy}' AND push_status = 'capped'"));
        Assert.Equal(10, sender.Sent.Count(m => m.Token == $"push-{busy:N}"));
        Assert.Equal(10L, await db.ScalarAsync<long>("admin", $"SELECT count(DISTINCT push_id) FROM notification.notification WHERE user_id = '{busy}' AND push_status = 'sent'"));

        // A chat message is pushed even past the cap (ADR-0017), says nothing about a text it cannot read, and stays out of the inbox.
        var unreadBefore = await WithAsync<NotificationService, int>(host, s => s.UnreadCountAsync(busy, CancellationToken.None));
        var conversation = Guid.CreateVersion7();
        await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(new IncomingNotification(Guid.CreateVersion7(), busy, NotificationKind.MessageReceived,
            JsonSerializer.Serialize(new { conversationId = conversation, subjectKind = "listing", subjectId = Guid.CreateVersion7() }), Daily: false), CancellationToken.None));
        await DispatchAllAsync(host);
        var message = Assert.Single(sender.Sent, m => m.Data["kind"] == "message_received");
        Assert.Equal("New message", message.Title);
        Assert.Equal(conversation.ToString(), message.Data["conversationId"]);
        Assert.Equal(unreadBefore, await WithAsync<NotificationService, int>(host, s => s.UnreadCountAsync(busy, CancellationToken.None)));
        var inbox = await WithAsync<NotificationService, InboxPage>(host, s => s.InboxAsync(busy, null, CancellationToken.None));
        Assert.DoesNotContain(inbox.Items, n => n.Kind == NotificationKind.MessageReceived);

        // 23:00 Singapore: quiet, the push waits until 08:00 and then goes out in Myanmar.
        _clock.Now = new DateTimeOffset(2026, 12, 17, 15, 0, 0, TimeSpan.Zero);
        await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(Match(quiet, name: "အလုပ်နား"), CancellationToken.None));
        await DispatchAllAsync(host);
        Assert.Equal("pending", await StatusAsync(quiet));
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero),
            await db.ScalarAsync<DateTime>("admin", $"SELECT push_due_at FROM notification.notification WHERE user_id = '{quiet}'"));
        _clock.Now = new DateTimeOffset(2026, 12, 18, 0, 0, 1, TimeSpan.Zero);
        await DispatchAllAsync(host);
        Assert.Equal("sent", await StatusAsync(quiet));
        var push = Assert.Single(sender.Sent, m => m.Token == $"push-{quiet:N}");
        // In Myanmar, and without the saved search's own name (the lock screen shows it).
        Assert.Equal("သိမ်းထားသော ရှာဖွေမှုအတွက် အခန်းအသစ်", push.Title);
        Assert.DoesNotContain("အလုပ်နား", push.Title + push.Body, StringComparison.Ordinal);
        Assert.Equal("saved_search_match", push.Data["kind"]);

        // Messages of one conversation that waited through the night are one push; another conversation has its own.
        _clock.Now = new DateTimeOffset(2026, 12, 17, 15, 0, 0, TimeSpan.Zero);
        var (night, _) = User();
        await Device(night, NotificationLanguage.En);
        var (first, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        foreach (var chat in new[] { first, first, second })
        {
            await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(new IncomingNotification(Guid.CreateVersion7(), night, NotificationKind.MessageReceived,
                JsonSerializer.Serialize(new { conversationId = chat, subjectKind = "listing", subjectId = Guid.CreateVersion7() }), Daily: false), CancellationToken.None));
        }

        await DispatchAllAsync(host);
        Assert.DoesNotContain(sender.Sent, m => m.Token == $"push-{night:N}");
        _clock.Now = new DateTimeOffset(2026, 12, 18, 0, 0, 1, TimeSpan.Zero);
        await DispatchAllAsync(host);
        Assert.Equal(new[] { first.ToString(), second.ToString() }.Order(), sender.Sent.Where(m => m.Token == $"push-{night:N}").Select(m => m.Data["conversationId"]).Order());
        Assert.Equal(3L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.notification WHERE user_id = '{night}' AND push_status = 'sent'"));

        // Daily searches: one digest push at 19:00 Singapore for everything of the day.
        _clock.Now = new DateTimeOffset(2026, 12, 18, 2, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 3; i++)
        {
            await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(Match(quiet, daily: true), CancellationToken.None));
        }

        await DispatchAllAsync(host);
        Assert.Equal(3L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.notification WHERE user_id = '{quiet}' AND push_status = 'digest'"));
        _clock.Now = new DateTimeOffset(2026, 12, 18, 11, 0, 0, TimeSpan.Zero);
        await DispatchAllAsync(host);
        Assert.Equal(4L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.notification WHERE user_id = '{quiet}' AND push_status = 'sent'"));
        Assert.Equal(2, sender.Sent.Count(m => m.Token == $"push-{quiet:N}"));
        Assert.Equal("saved_search_digest", sender.Sent.Last(m => m.Token == $"push-{quiet:N}").Data["kind"]);

        // An invalid token removes the device.
        sender.Invalid.Add($"push-{quiet:N}");
        await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(Match(quiet), CancellationToken.None));
        await DispatchAllAsync(host);
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.device WHERE user_id = '{quiet}'"));
    }

    [Fact]
    public async Task A_claim_left_by_a_stopped_dispatcher_is_failed_after_the_lease_and_never_sent_twice()
    {
        var sender = new FakePushSender();
        using var host = NotificationHost(sender);
        var (user, _) = User();
        await WithAsync<NotificationService, bool>(host, async s =>
        {
            await s.RegisterDeviceAsync(user, $"push-{user:N}", DevicePlatform.Android, NotificationLanguage.En, CancellationToken.None);
            return true;
        });
        _clock.Now = DatabaseFixture.Now;
        await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(Match(user), CancellationToken.None));
        // A pass claimed it and stopped before settling (the push may or may not have gone out).
        await db.ExecuteAsync("admin", $"UPDATE notification.notification SET push_claimed_at = '{DatabaseFixture.Now:O}' WHERE user_id = '{user}'");

        await DispatchAllAsync(host);
        Assert.Equal("pending", await StatusAsync(user));
        _clock.Now = DatabaseFixture.Now.AddHours(1);
        await DispatchAllAsync(host);
        Assert.Equal("failed", await StatusAsync(user));
        Assert.DoesNotContain(sender.Sent, m => m.Token == $"push-{user:N}");
    }

    [Fact]
    public async Task Nothing_is_recorded_for_an_account_already_deleted()
    {
        var (user, _) = User();
        await db.ExecuteAsync("admin", $"INSERT INTO profile.deleted_account (user_id, requested_at, deleted_at) VALUES ('{user}', now(), now())");
        await using var scope = Factory.Services.CreateAsyncScope();
        var members = scope.ServiceProvider.GetRequiredService<INotificationMemberDirectory>();
        Assert.True(await members.IsClosingAccountAsync(user, CancellationToken.None));
        // A member without a profile row yet is not closing.
        Assert.False(await members.IsClosingAccountAsync(Guid.CreateVersion7(), CancellationToken.None));
    }

    [Fact]
    public async Task A_push_shows_the_ad_and_its_picture_only_to_those_who_may_see_it()
    {
        _clock.Now = DatabaseFixture.Now;
        var sender = new FakePushSender();
        using var host = NotificationHost(sender);
        var (user, _) = User();
        await WithAsync<NotificationService, bool>(host, async s =>
        {
            await s.RegisterDeviceAsync(user, $"push-{user:N}", DevicePlatform.Android, NotificationLanguage.My, CancellationToken.None);
            return true;
        });
        PushListing Ad(bool live, Guid? owner = null, bool cover = true)
        {
            var ad = new PushListing(Guid.CreateVersion7(), owner ?? Guid.CreateVersion7(), live, live ? "Bright room" : "Hidden room", null,
                live ? new PushPrice(650, "SGD", "per_person") : null, live ? "Synthetic Hill" : null, live ? "https://web.example/en.jpg" : null, live ? "https://web.example/my.jpg" : null, live && cover ? "https://web.example/cover.jpg" : null);
            return _ads.Known[ad.Id] = ad;
        }

        async Task<PushMessage> PushAsync(NotificationKind kind, object data)
        {
            await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(new IncomingNotification(Guid.CreateVersion7(), user, kind, JsonSerializer.Serialize(data), Daily: false), CancellationToken.None));
            await DispatchAllAsync(host);
            return sender.Sent.Last(m => m.Token == $"push-{user:N}");
        }

        var match = await PushAsync(NotificationKind.SavedSearchMatch, new { savedSearchName = "Near work", listingId = Ad(live: true).Id, titleEn = "Bright room" });
        Assert.Equal(("တစ်လလျှင် S$650 (တစ်ဦးချင်း)", "အခန်းအသစ် · MRT: Synthetic Hill · Bright room", "https://web.example/my.jpg"), (match.Title, match.Body, match.Picture));

        var message = await PushAsync(NotificationKind.MessageReceived, new { conversationId = Guid.CreateVersion7(), subjectKind = "listing", subjectId = Ad(live: true).Id });
        Assert.Contains("Bright room", message.Body, StringComparison.Ordinal);
        Assert.Equal("https://web.example/cover.jpg", message.Picture);
        var plain = await PushAsync(NotificationKind.MessageReceived, new { conversationId = Guid.CreateVersion7(), subjectKind = "listing", subjectId = Ad(live: true, cover: false).Id });
        Assert.Null(plain.Picture);

        // The text of the message, unless its reader turned that off; it is stored nowhere.
        var chat = Guid.CreateVersion7();
        _chats.Unread[(user, chat)] = "See you at ten";
        var room = Ad(live: true).Id;
        var shown = await PushAsync(NotificationKind.MessageReceived, new { conversationId = chat, subjectKind = "listing", subjectId = room });
        Assert.Equal(("Bright room", "See you at ten"), (shown.Title, shown.Body));
        Assert.DoesNotContain(shown.Data.Values, v => v.Contains("ten", StringComparison.Ordinal));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.notification WHERE user_id = '{user}' AND data::text LIKE '%at ten%'"));
        await WithAsync<NotificationService, NotificationPreference>(host, s => s.ChangePreferencesAsync(user, null, null, null, null, null, false, CancellationToken.None));
        var silent = await PushAsync(NotificationKind.MessageReceived, new { conversationId = chat, subjectKind = "listing", subjectId = room });
        Assert.Equal(("မက်ဆေ့ချ် အသစ်", "ကြော်ငြာ - Bright room"), (silent.Title, silent.Body));

        // An ad that is not online: its title is for its advertiser alone, and it has no picture.
        var hidden = await PushAsync(NotificationKind.MessageReceived, new { conversationId = Guid.CreateVersion7(), subjectKind = "listing", subjectId = Ad(live: false).Id });
        Assert.DoesNotContain("Hidden", hidden.Body, StringComparison.Ordinal);
        Assert.Null(hidden.Picture);
        var own = await PushAsync(NotificationKind.ModerationNotice, new { subjectKind = "listing", listingId = Ad(live: false, user).Id, decision = "removed", reason = "scam" });
        Assert.StartsWith("Hidden room - ", own.Body, StringComparison.Ordinal);
        Assert.Null(own.Picture);
    }

    [Fact]
    public async Task With_push_off_pushes_are_settled_as_off()
    {
        using var host = NotificationHost();
        var (user, _) = User();
        await WithAsync<NotificationService, bool>(host, s => s.RecordAsync(Match(user), CancellationToken.None));
        await DispatchAllAsync(host);
        Assert.Equal("off", await StatusAsync(user));
    }

    [Fact]
    public async Task A_saved_search_match_reaches_the_inbox_through_rabbitmq()
    {
        using var search = db.CreateSearchHost(rabbit, clock: _clock);
        using var notifications = NotificationHost(consumer: true);
        await search.StartAsync();
        await notifications.StartAsync();
        try
        {
            var (subject, _) = User();
            await using (var scope = search.Services.CreateAsyncScope())
            {
                var saved = await scope.ServiceProvider.GetRequiredService<SavedService>().AddSavedSearchAsync(
                    subject, new SavedSearchInput("Everything", new SearchFilter { Country = "QZ" }, "instant", true), CancellationToken.None);
                Assert.Equal(SaveOutcome.Saved, saved.Outcome);
            }

            await IndexAsync(search, ListingIndexProjection.Build(Snapshot("QZ", "Bright room")));
            await SavedApiTests.MatchAsync(search);

            await Eventually(async () => await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.notification WHERE user_id = '{subject}'") == 1, "the alert in the inbox");
            var data = JsonDocument.Parse(await db.ScalarAsync<string>("admin", $"SELECT data::text FROM notification.notification WHERE user_id = '{subject}'")).RootElement;
            Assert.Equal("Everything", data.GetProperty("savedSearchName").GetString());
            Assert.Equal("Bright room", data.GetProperty("titleEn").GetString());
        }
        finally
        {
            await notifications.StopAsync();
            await search.StopAsync();
        }
    }

    [Fact]
    public async Task Malformed_alert_events_are_dead_lettered()
    {
        using var notifications = NotificationHost(consumer: true);
        await notifications.StartAsync();
        try
        {
            var options = notifications.Services.GetRequiredService<NotificationOptions>();
            var connection = await notifications.Services.GetRequiredService<IRabbitMqConnection>().GetAsync(CancellationToken.None);
            await using var channel = await connection.CreateChannelAsync();
            await Eventually(async () =>
            {
                try
                {
                    await using var probe = await connection.CreateChannelAsync();
                    await probe.QueueDeclarePassiveAsync(options.Queue + ".dlq");
                    return true;
                }
                catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
                {
                    return false;
                }
            }, "the consumer topology");
            var before = (await channel.QueueDeclarePassiveAsync(options.Queue + ".dlq")).MessageCount;
            var body = Encoding.UTF8.GetBytes("""{ "eventId": "not-a-guid", "eventType": "alert.matched", "eventVersion": 1, "data": {} }""");
            await channel.BasicPublishAsync(EventExchanges.Alert, NotificationEvents.AlertMatched, body);
            await Eventually(async () => (await channel.QueueDeclarePassiveAsync(options.Queue + ".dlq")).MessageCount == before + 1, "the dead-lettered event");
        }
        finally
        {
            await notifications.StopAsync();
        }
    }

    private static async Task DispatchAllAsync(IHost host)
    {
        DispatchResult result;
        do
        {
            result = await WithAsync<PushDispatcher, DispatchResult>(host, d => d.DispatchOnceAsync(CancellationToken.None));
        }
        while (result.Claimed > 0 && result.Postponed < result.Claimed);
    }

    private Task<string> StatusAsync(Guid user) =>
        db.ScalarAsync<string>("admin", $"SELECT string_agg(DISTINCT push_status, ',') FROM notification.notification WHERE user_id = '{user}'");

    private static async Task Eventually(Func<Task<bool>> condition, string what)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"Timed out waiting for {what}.");
    }

    private sealed class Members : INotificationMemberDirectory
    {
        public static readonly Guid Closing = Guid.CreateVersion7();

        public Task<bool> IsClosingAccountAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(userId == Closing);
    }

    private sealed class Ads : INotificationListingDirectory
    {
        public ConcurrentDictionary<Guid, PushListing> Known { get; } = new();

        public Task<PushListing?> FindAsync(Guid listingId, bool withStation, CancellationToken cancellationToken) =>
            Task.FromResult(Known.TryGetValue(listingId, out var ad) ? withStation ? ad : ad with { Station = null } : null);
    }

    private sealed class Chats : INotificationMessageDirectory
    {
        public ConcurrentDictionary<(Guid User, Guid Conversation), string> Unread { get; } = new();

        public Task<string?> NewestUnreadAsync(Guid userId, Guid conversationId, CancellationToken cancellationToken) =>
            Task.FromResult(Unread.GetValueOrDefault((userId, conversationId)));
    }

    private sealed class FakePushSender : IPushSender
    {
        public ConcurrentQueue<PushMessage> Sent { get; } = new();

        public ConcurrentBag<string> Invalid { get; } = [];

        public bool Enabled => true;

        public Task<PushResult> SendAsync(PushMessage message, CancellationToken cancellationToken)
        {
            if (Invalid.Contains(message.Token))
            {
                return Task.FromResult(PushResult.InvalidToken);
            }

            Sent.Enqueue(message);
            return Task.FromResult(PushResult.Sent);
        }
    }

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
                ["Listing:StatsFlushSeconds"] = "3600",
                ["Media:CleanupEnabled"] = "false",
                ["Wanted:MaintenanceEnabled"] = "false",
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
