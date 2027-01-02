using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using ShweEain.Notification.Application;
using ShweEain.Notification.Domain;
using ShweEain.Notification.Infrastructure;

namespace ShweEain.Notification.Tests;

public sealed class PushScheduleTests
{
    private static readonly PushSchedule Schedule = new NotificationOptions().Schedule();

    private static DateTimeOffset Sgt(int day, int hour, int minute = 0) => new(2027, 1, day, hour, minute, 0, TimeSpan.FromHours(8));

    [Theory]
    [InlineData(21, 59, false)]
    [InlineData(22, 0, true)]
    [InlineData(2, 0, true)]
    [InlineData(7, 59, true)]
    [InlineData(8, 0, false)]
    [InlineData(13, 0, false)]
    public void Quiet_hours_wrap_midnight_in_singapore_time(int hour, int minute, bool quiet) =>
        Assert.Equal(quiet, Schedule.IsQuiet(Sgt(10, hour, minute)));

    [Fact]
    public void Quiet_hours_end_at_the_next_eight_oclock()
    {
        Assert.Equal(Sgt(11, 8), Schedule.QuietEnds(Sgt(10, 23)));
        Assert.Equal(Sgt(11, 8), Schedule.QuietEnds(Sgt(11, 3)));
    }

    [Fact]
    public void The_digest_is_the_next_seven_pm_and_the_day_starts_at_local_midnight()
    {
        Assert.Equal(Sgt(10, 19), Schedule.NextDigest(Sgt(10, 9)));
        Assert.Equal(Sgt(11, 19), Schedule.NextDigest(Sgt(10, 19)));
        Assert.Equal(Sgt(10, 0), Schedule.StartOfDay(Sgt(10, 7, 30)));
        Assert.Equal(new DateTimeOffset(2027, 1, 9, 16, 0, 0, TimeSpan.Zero), Schedule.StartOfDay(new DateTimeOffset(2027, 1, 9, 20, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Equal_start_and_end_means_no_quiet_hours()
    {
        var none = new PushSchedule(TimeZoneInfo.Utc, new TimeOnly(8, 0), new TimeOnly(8, 0), new TimeOnly(19, 0));
        Assert.False(none.IsQuiet(Sgt(10, 3)));
    }
}

public sealed class InboxNotificationTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 2, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_push_is_settled_once_and_read_is_idempotent()
    {
        var n = InboxNotification.Create(Guid.NewGuid(), Guid.NewGuid(), NotificationKind.WantedMatch, Guid.NewGuid(), "{}", digest: false, Now, Now);
        Assert.True(n.AwaitsPush);
        n.PostponePush(Now.AddHours(1));
        Assert.Equal(Now.AddHours(1), n.PushDueAt);
        n.PostponePush(Now);
        Assert.Equal(Now.AddHours(1), n.PushDueAt);
        Assert.Throws<ArgumentNullException>(() => n.SettlePush(PushStatus.Sent, Now));
        var pushId = Guid.NewGuid();
        n.SettlePush(PushStatus.Sent, Now, pushId);
        Assert.Equal(Now, n.PushedAt);
        Assert.Equal(pushId, n.PushId);
        n.SettlePush(PushStatus.Failed, Now.AddMinutes(1));
        Assert.Equal(PushStatus.Sent, n.PushStatus);

        n.MarkRead(Now);
        n.MarkRead(Now.AddDays(1));
        Assert.Equal(Now, n.ReadAt);
    }

    [Fact]
    public void Preferences_mute_kinds_and_the_master_switch_mutes_all()
    {
        var p = NotificationPreference.Default(Guid.NewGuid());
        Assert.True(p.AllowsPush(NotificationKind.ExpiryReminder));
        p.Change(null, false, null, null, null, null, Now);
        Assert.False(p.AllowsPush(NotificationKind.SavedSearchMatch));
        Assert.True(p.AllowsPush(NotificationKind.WantedMatch));
        p.Change(false, null, null, null, null, null, Now);
        Assert.False(p.AllowsPush(NotificationKind.WantedMatch));
    }

    [Fact]
    public void Message_pushes_have_their_own_switch_are_not_inbox_items_and_skip_the_cap()
    {
        var p = NotificationPreference.Default(Guid.NewGuid());
        Assert.True(p.AllowsPush(NotificationKind.MessageReceived));
        p.Change(null, null, null, null, false, null, Now);
        Assert.False(p.AllowsPush(NotificationKind.MessageReceived));
        Assert.True(p.AllowsPush(NotificationKind.SavedSearchMatch));

        var message = InboxNotification.Create(Guid.NewGuid(), Guid.NewGuid(), NotificationKind.MessageReceived, Guid.NewGuid(), "{}", false, Now, Now);
        Assert.Equal(Now, message.ReadAt);
        Assert.False(InboxNotification.IsInboxKind(NotificationKind.MessageReceived));
        Assert.False(InboxNotification.CountsTowardsCap(NotificationKind.MessageReceived));
        Assert.True(InboxNotification.CountsTowardsCap(NotificationKind.WantedMatch));
        Assert.Null(InboxNotification.Create(Guid.NewGuid(), Guid.NewGuid(), NotificationKind.WantedMatch, Guid.NewGuid(), "{}", false, Now, Now).ReadAt);
    }
}

public sealed class NotificationEventsTests
{
    private static byte[] Event(string type, object data, int version = 1, string? eventId = null) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        eventId = eventId ?? Guid.NewGuid().ToString(),
        eventType = type,
        eventVersion = version,
        occurredAt = DateTimeOffset.UnixEpoch,
        data,
    });

    [Fact]
    public void A_saved_search_alert_keeps_only_known_fields()
    {
        var user = Guid.NewGuid();
        var parsed = NotificationEvents.Parse(Event("alert.matched", new
        {
            kind = "saved_search", userId = user, savedSearchId = Guid.NewGuid(), savedSearchName = "Near work", listingId = Guid.NewGuid(),
            frequency = "daily", titleEn = "Room", titleMy = (string?)null, extra = "dropped",
        }))!;

        Assert.Equal(user, parsed.UserId);
        Assert.Equal(NotificationKind.SavedSearchMatch, parsed.Kind);
        Assert.True(parsed.Daily);
        Assert.DoesNotContain("extra", parsed.Data, StringComparison.Ordinal);
        Assert.Contains("\"savedSearchName\":\"Near work\"", parsed.Data, StringComparison.Ordinal);
    }

    [Fact]
    public void Wanted_alerts_and_expiry_reminders_parse()
    {
        var wanted = NotificationEvents.Parse(Event("alert.matched", new { kind = "wanted_request", userId = Guid.NewGuid(), requestId = Guid.NewGuid(), listingId = Guid.NewGuid(), frequency = "instant" }))!;
        Assert.Equal(NotificationKind.WantedMatch, wanted.Kind);
        var advertiser = Guid.NewGuid();
        var reminder = NotificationEvents.Parse(Event("listing.expiry_reminder_due", new { listingId = Guid.NewGuid(), advertiserId = advertiser, expiresAt = DateTimeOffset.UnixEpoch }))!;
        Assert.Equal(NotificationKind.ExpiryReminder, reminder.Kind);
        Assert.Equal(advertiser, reminder.UserId);

        var ask = NotificationEvents.Parse(Event("listing.availability_check_due", new { listingId = Guid.NewGuid(), advertiserId = advertiser, step = "ask" }))!;
        Assert.Equal((NotificationKind.ExpiryReminder, advertiser), (ask.Kind, ask.UserId));
        Assert.Contains("\"step\":\"ask\"", ask.Data, StringComparison.Ordinal);
        Assert.Throws<InvalidNotificationEventException>(() => NotificationEvents.Parse(Event("listing.availability_check_due", new { listingId = Guid.NewGuid(), advertiserId = advertiser, step = "other" })));
    }

    [Fact]
    public void A_message_event_keeps_ids_only_and_a_push_never_shows_the_text()
    {
        var recipient = Guid.NewGuid();
        var conversation = Guid.NewGuid();
        var parsed = NotificationEvents.Parse(Event("messaging.message_received", new
        {
            conversationId = conversation, recipientId = recipient, subjectKind = "listing", subjectId = Guid.NewGuid(), body = "dropped",
        }))!;
        Assert.Equal(NotificationKind.MessageReceived, parsed.Kind);
        Assert.Equal(recipient, parsed.UserId);
        Assert.False(parsed.Daily);
        Assert.DoesNotContain("dropped", parsed.Data, StringComparison.Ordinal);

        var n = InboxNotification.Create(Guid.NewGuid(), recipient, parsed.Kind, parsed.SourceEventId, parsed.Data, false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        Assert.Equal(("New message", "Open TohEain to read it."), PushTemplates.For(n, NotificationLanguage.En));
        var data = PushTemplates.Data(n);
        Assert.Equal("message_received", data["kind"]);
        Assert.Equal(conversation.ToString(), data["conversationId"]);
        Assert.Throws<InvalidNotificationEventException>(() => NotificationEvents.Parse(Event("messaging.message_received", new
        {
            conversationId = conversation, recipientId = recipient, subjectKind = "other", subjectId = Guid.NewGuid(),
        })));
    }

    [Fact]
    public void Other_types_and_versions_are_ignored()
    {
        Assert.Null(NotificationEvents.Parse(Event("listing.published", new { })));
        Assert.Null(NotificationEvents.Parse(Event("alert.matched", new { }, version: 2)));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{ "eventId": "x", "eventType": "alert.matched", "eventVersion": 1, "data": {} }""")]
    [InlineData("""{ "eventType": "alert.matched", "eventVersion": 1, "data": {} }""")]
    public void Malformed_messages_are_invalid(string json) =>
        Assert.Throws<InvalidNotificationEventException>(() => NotificationEvents.Parse(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void Bad_fields_are_invalid()
    {
        var user = Guid.NewGuid();
        Assert.Throws<InvalidNotificationEventException>(() => NotificationEvents.Parse(Event("alert.matched", new { kind = "other", userId = user, frequency = "instant" })));
        Assert.Throws<InvalidNotificationEventException>(() => NotificationEvents.Parse(Event("alert.matched", new { kind = "wanted_request", userId = user, requestId = Guid.NewGuid(), listingId = Guid.NewGuid(), frequency = "hourly" })));
        Assert.Throws<InvalidNotificationEventException>(() => NotificationEvents.Parse(Event("alert.matched", new
        {
            kind = "saved_search", userId = user, savedSearchId = Guid.NewGuid(), savedSearchName = new string('x', 201), listingId = Guid.NewGuid(), frequency = "instant",
        })));
        Assert.Throws<InvalidNotificationEventException>(() => NotificationEvents.Parse(Event("alert.matched", new
        {
            kind = "saved_search", userId = Guid.Empty, savedSearchId = Guid.NewGuid(), savedSearchName = "x", listingId = Guid.NewGuid(), frequency = "instant",
        })));
    }
}

public sealed class PushTemplateTests
{
    [Theory]
    [InlineData("rejected", "Your ad was not approved")]
    [InlineData("removed", "Your ad was removed")]
    [InlineData("photo_removed", "A photo was removed from your ad")]
    [InlineData("restored", "Your ad was given back")]
    [InlineData("appeal_declined", "Your ad was reviewed again")]
    public void A_moderation_push_says_what_happened_but_not_why(string decision, string title)
    {
        var data = $$"""{ "subjectKind": "listing", "listingId": "{{Guid.NewGuid()}}", "decision": "{{decision}}", "reason": "scam" }""";
        var n = InboxNotification.Create(Guid.NewGuid(), Guid.NewGuid(), NotificationKind.ModerationNotice, Guid.NewGuid(), data, false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        var (en, my) = (PushTemplates.For(n, NotificationLanguage.En), PushTemplates.For(n, NotificationLanguage.My));
        Assert.Equal(title, en.Title);
        Assert.DoesNotContain("scam", en.Title + en.Body, StringComparison.Ordinal);
        Assert.Contains("တို့အိမ်", my.Body, StringComparison.Ordinal);
    }

    private static InboxNotification Saved(string data) =>
        InboxNotification.Create(Guid.NewGuid(), Guid.NewGuid(), NotificationKind.SavedSearchMatch, Guid.NewGuid(), data, false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    [Fact]
    public void Texts_follow_the_device_language_and_fall_back_to_the_other_title()
    {
        var n = Saved("""{ "savedSearchId": "6f9c1f0e-1d7f-4b8e-9b51-3c4b5f6a7b8c", "savedSearchName": "Near work", "listingId": "0b9c1f0e-1d7f-4b8e-9b51-3c4b5f6a7b8c", "titleEn": "Bright room", "titleMy": null }""");
        var (titleEn, bodyEn) = PushTemplates.For(n, NotificationLanguage.En);
        // The lock screen never shows the saved search's own name.
        Assert.Equal("New room for your saved search", titleEn);
        Assert.DoesNotContain("Near work", titleEn + bodyEn, StringComparison.Ordinal);
        Assert.Equal("Bright room", bodyEn);
        var (titleMy, bodyMy) = PushTemplates.For(n, NotificationLanguage.My);
        Assert.Contains("အခန်း", titleMy, StringComparison.Ordinal);
        Assert.Equal("Bright room", bodyMy);

        var data = PushTemplates.Data(n);
        Assert.Equal("saved_search_match", data["kind"]);
        Assert.Equal("0b9c1f0e-1d7f-4b8e-9b51-3c4b5f6a7b8c", data["listingId"]);
        Assert.False(data.ContainsKey("savedSearchName"));
    }

    [Fact]
    public void Long_titles_are_clipped_and_digest_counts_use_latin_digits()
    {
        var n = Saved($$"""{ "savedSearchName": "x", "titleEn": "{{new string('a', 200)}}" }""");
        Assert.True(PushTemplates.For(n, NotificationLanguage.En).Body.Length < 120);
        Assert.Contains("3", PushTemplates.Digest(3, [], NotificationLanguage.My).Body, StringComparison.Ordinal);
        Assert.Equal("1 new room fits your saved searches today.", PushTemplates.Digest(1, [], NotificationLanguage.En).Body);
    }

    private static PushListing Ad(string basis = "per_person", decimal amount = 1650, string? station = "Serangoon") =>
        new(Guid.NewGuid(), Guid.NewGuid(), true, "Shared room", "အခန်း", new PushPrice(amount, "SGD", basis), station);

    private static InboxNotification Of(NotificationKind kind, string data) =>
        InboxNotification.Create(Guid.NewGuid(), Guid.NewGuid(), kind, Guid.NewGuid(), data, false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    [Fact]
    public void A_match_names_price_with_basis_title_and_station()
    {
        var n = Saved("""{ "savedSearchName": "Near work", "titleEn": "Old title" }""");
        Assert.Equal(("S$1,650 / month (per person)", "New room · MRT: Serangoon · Shared room"), PushTemplates.For(n, NotificationLanguage.En, Ad()));
        Assert.Equal(("တစ်လလျှင် S$1,650 (တစ်ဦးချင်း)", "အခန်းအသစ် · MRT: Serangoon · အခန်း"), PushTemplates.For(n, NotificationLanguage.My, Ad()));
        // A title that names the station does not name it twice; cents are kept.
        Assert.Equal(("S$899.50 / month (whole room)", "New room · Shared room"), PushTemplates.For(n, NotificationLanguage.En, Ad("per_room", 899.5m, "shared ROOM")));
        // A price without a known basis is never shown.
        Assert.Equal("New room for your saved search", PushTemplates.For(n, NotificationLanguage.En, Ad("per_week")).Title);
    }

    [Fact]
    public void Every_other_push_says_which_ad_it_is_about()
    {
        var singapore = TimeZoneInfo.FindSystemTimeZoneById("Asia/Singapore");
        // 17:00 UTC is already the next day in Singapore.
        var expiry = Of(NotificationKind.ExpiryReminder, """{ "expiresAt": "2027-01-04T17:00:00+00:00" }""");
        Assert.Equal(("Your ad expires on Jan 5", "Shared room: Repost it to keep it online, or mark it as rented."), PushTemplates.For(expiry, NotificationLanguage.En, Ad(), singapore));
        Assert.StartsWith("သင့်ကြော်ငြာ ဇန် 5 တွင်", PushTemplates.For(expiry, NotificationLanguage.My, Ad(), singapore).Title, StringComparison.Ordinal);
        Assert.Equal("Your ad expires soon", PushTemplates.For(Of(NotificationKind.ExpiryReminder, "{}"), NotificationLanguage.En, null, singapore).Title);

        var ask = Of(NotificationKind.ExpiryReminder, """{ "step": "ask" }""");
        Assert.Equal(("Is the room still available?", "Shared room: Open TohEain to answer. Without an answer the ad will be paused."), PushTemplates.For(ask, NotificationLanguage.En, Ad(), singapore));
        Assert.StartsWith("အခန်း ငှားရန် ရှိသေးပါသလား။", PushTemplates.For(ask, NotificationLanguage.My, Ad(), singapore).Title, StringComparison.Ordinal);
        var paused = Of(NotificationKind.ExpiryReminder, """{ "step": "paused" }""");
        Assert.Equal(("Your ad is paused", "Shared room: Still available? Open TohEain to show it again."), PushTemplates.For(paused, NotificationLanguage.En, Ad(), singapore));

        Assert.Equal(("New message", "About: Shared room"), PushTemplates.For(Of(NotificationKind.MessageReceived, """{ "subjectKind": "listing" }"""), NotificationLanguage.En, Ad()));
        Assert.Equal(("New message", "About a room request"), PushTemplates.For(Of(NotificationKind.MessageReceived, """{ "subjectKind": "wanted_request" }"""), NotificationLanguage.En));
        var chat = Of(NotificationKind.MessageReceived, """{ "subjectKind": "listing" }""");
        Assert.Equal(("Shared room", "Hello, is it free? Thanks"), PushTemplates.For(chat, NotificationLanguage.En, Ad(), message: "Hello,\nis it  free?\n\nThanks"));
        Assert.Equal(("New message", "Hello"), PushTemplates.For(chat, NotificationLanguage.En, message: "Hello"));
        Assert.Equal(("အခန်းရှာဖွေမှု အကြောင်း", "မင်္ဂလာပါ"), PushTemplates.For(Of(NotificationKind.MessageReceived, """{ "subjectKind": "wanted_request" }"""), NotificationLanguage.My, message: "မင်္ဂလာပါ"));
        Assert.Equal(("New message", "About: Shared room"), PushTemplates.For(chat, NotificationLanguage.En, Ad(), message: " \n "));
        var cut = PushTemplates.For(chat, NotificationLanguage.En, Ad(), message: string.Concat(Enumerable.Repeat("👨‍👩‍👧", 40))).Body;
        Assert.True(cut.Length <= PushTemplates.MaxMessageLength, "Longer than a push shows.");
        Assert.Equal(string.Concat(Enumerable.Repeat("👨‍👩‍👧", 18)) + "…", cut);
        Assert.Equal(new string('a', PushTemplates.MaxMessageLength), PushTemplates.For(chat, NotificationLanguage.En, message: new string('a', PushTemplates.MaxMessageLength)).Body);
        Assert.Equal("Your ad: Shared room", PushTemplates.For(Of(NotificationKind.WantedMatch, "{}"), NotificationLanguage.En, Ad()).Body);
        Assert.Equal("Shared room: Open TohEain to see why.", PushTemplates.For(Of(NotificationKind.ModerationNotice, """{ "decision": "removed" }"""), NotificationLanguage.En, Ad()).Body);
    }

    [Fact]
    public void A_digest_names_the_first_rooms_and_counts_the_others()
    {
        var (title, body) = PushTemplates.Digest(5, [Ad(), Ad("per_room", 900)], NotificationLanguage.En);
        Assert.Equal("5 new rooms for your saved searches", title);
        Assert.Equal("S$1,650 / month (per person) · Shared room\nS$900 / month (whole room) · Shared room\nand 3 more", body);
        Assert.EndsWith("နောက်ထပ် 1 ခု", PushTemplates.Digest(2, [Ad()], NotificationLanguage.My).Body, StringComparison.Ordinal);
    }
}

public sealed class FcmPushSenderTests
{
    [Fact]
    public void The_assertion_is_an_rs256_jwt_for_the_messaging_scope()
    {
        using var rsa = RSA.Create(2048);
        var key = new ServiceAccountKey("sender@example.iam.gserviceaccount.com", rsa.ExportPkcs8PrivateKeyPem(), FcmPushSender.TokenEndpoint.ToString());
        using var http = new HttpClient();
        using var sender = new FcmPushSender(http, key, "demo-project", TimeProvider.System, NullLogger<FcmPushSender>.Instance);
        var now = new DateTimeOffset(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);

        var parts = sender.Assertion(now).Split('.');
        Assert.Equal(3, parts.Length);
        static byte[] Decode(string s) => Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '='));
        var claims = JsonDocument.Parse(Decode(parts[1])).RootElement;
        Assert.Equal(FcmPushSender.Scope, claims.GetProperty("scope").GetString());
        Assert.Equal(now.AddHours(1).ToUnixTimeSeconds(), claims.GetProperty("exp").GetInt64());
        Assert.True(rsa.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), Decode(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    /// <summary>Answers the token request, then keeps the push request.</summary>
    private sealed class Google : HttpMessageHandler
    {
        public Uri? Address { get; private set; }

        public string Push { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri == FcmPushSender.TokenEndpoint)
            {
                return new HttpResponseMessage { Content = new StringContent("""{ "access_token": "trial", "expires_in": 3600 }""", Encoding.UTF8, "application/json") };
            }

            Address = request.RequestUri;
            Push = await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return new HttpResponseMessage { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task A_push_goes_to_the_installation_id_with_the_text_and_ids_only()
    {
        using var rsa = RSA.Create(2048);
        var key = new ServiceAccountKey("sender@example.iam.gserviceaccount.com", rsa.ExportPkcs8PrivateKeyPem(), FcmPushSender.TokenEndpoint.ToString());
        using var google = new Google();
        using var http = new HttpClient(google);
        using var sender = new FcmPushSender(http, key, "demo-project", TimeProvider.System, NullLogger<FcmPushSender>.Instance);

        var data = new Dictionary<string, string> { ["kind"] = "message_received" };
        Assert.Equal(PushResult.Sent, await sender.SendAsync(new PushMessage("install-1", DevicePlatform.Android, "New message", "Open TohEain to read it.", data), CancellationToken.None));

        Assert.Equal("https://fcm.googleapis.com/v1/projects/demo-project/messages:send", google.Address!.ToString());
        var message = JsonDocument.Parse(google.Push).RootElement.GetProperty("message");
        Assert.Equal(["fid", "notification", "data", "android", "apns"], message.EnumerateObject().Select(p => p.Name));
        Assert.Equal("install-1", message.GetProperty("fid").GetString());
        Assert.Equal("New message", message.GetProperty("notification").GetProperty("title").GetString());
        Assert.Equal("message_received", message.GetProperty("data").GetProperty("kind").GetString());
        Assert.False(message.GetProperty("notification").TryGetProperty("image", out _));
        Assert.Equal("""{"payload":{"aps":{"sound":"default"}}}""", message.GetProperty("apns").GetRawText());

        await sender.SendAsync(new PushMessage("install-1", DevicePlatform.Android, "New message", "About: Room", data, "https://web.example/a.jpg"), CancellationToken.None);
        var pictured = JsonDocument.Parse(google.Push).RootElement.GetProperty("message");
        Assert.Equal("https://web.example/a.jpg", pictured.GetProperty("notification").GetProperty("image").GetString());
        Assert.Equal("""{"payload":{"aps":{"sound":"default","mutable-content":1}},"fcm_options":{"image":"https://web.example/a.jpg"}}""", pictured.GetProperty("apns").GetRawText());
    }

    [Fact]
    public void A_key_file_pointing_elsewhere_is_refused()
    {
        using var rsa = RSA.Create(2048);
        var key = new ServiceAccountKey("x@example.com", rsa.ExportPkcs8PrivateKeyPem(), "https://attacker.example/token");
        using var http = new HttpClient();
        Assert.Throws<InvalidOperationException>(() => new FcmPushSender(http, key, "demo-project", TimeProvider.System, NullLogger<FcmPushSender>.Instance));
    }

    [Theory]
    [InlineData(404, """{"error":{"code":404,"message":"Requested entity was not found.","status":"NOT_FOUND","details":[{"@type":"type.googleapis.com/google.firebase.fcm.v1.FcmError","errorCode":"UNREGISTERED"}]}}""", true)]
    [InlineData(400, """{"error":{"code":400,"message":"The registration token is not a valid FCM registration token","status":"INVALID_ARGUMENT","details":[{"@type":"type.googleapis.com/google.firebase.fcm.v1.FcmError","errorCode":"INVALID_ARGUMENT"}]}}""", true)]
    // A wrong project ID or an outage is a failure, never a reason to delete the device.
    [InlineData(404, """{"error":{"code":404,"message":"Requested entity was not found.","status":"NOT_FOUND"}}""", false)]
    [InlineData(404, "<html>Not Found</html>", false)]
    [InlineData(400, """{"error":{"code":400,"message":"Invalid JSON payload","status":"INVALID_ARGUMENT","details":[{"errorCode":"INVALID_ARGUMENT"}]}}""", false)]
    [InlineData(500, """{"error":{"details":[{"errorCode":"UNREGISTERED"}]}}""", false)]
    public void Only_an_unregistered_or_invalid_token_answer_removes_a_device(int status, string body, bool invalid) =>
        Assert.Equal(invalid, FcmPushSender.IsInvalidToken((System.Net.HttpStatusCode)status, body));
}
