using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Core.Api.Export;
using ShweEain.Media.Application;
using ShweEain.Profile.Application;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>The data export, the recent sign-in it needs, and the deletion that waits for an urgent report (ADR-0020).</summary>
public sealed partial class AdminApiTests
{
    private const string ExportPath = "/profile/v1/me/export";
    private static readonly string[] AdSections = ["listings", "roomRequests", "photos", "unitNumbers"];

    [Fact]
    public async Task The_export_holds_everything_of_the_person_and_nothing_of_others()
    {
        var (me, listingId) = await PublishedListingAsync();
        var (other, otherListing) = await PublishedListingAsync();
        await PostRequestAsync(me);
        await SendAsync(HttpMethod.Patch, "/profile/v1/me", me.Token, """{ "displayName": "မောင်မောင်" }""");
        var mine = await StartConversationAsync(me, otherListing);
        var incoming = await StartConversationAsync(other, listingId);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, $"/messaging/v1/conversations/{mine}/messages", other.Token, """{ "body": "secret words of the other person" }""")).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{otherListing}", me.Token, """{ "reason": "other", "details": "my own report" }""")).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listingId}", other.Token, """{ "reason": "other", "details": "a report about me" }""")).Status);
        await db.ExecuteAsync("admin", $"""
            INSERT INTO notification.device (id, user_id, token, platform, language, created_at, last_seen_at) VALUES ('{Guid.CreateVersion7()}', '{me.Subject}', 'push-token-{me.Subject}', 'android', 'my', now(), now());
            INSERT INTO profile.user_block (id, user_id, blocked_user_id, source_listing_id, created_at) VALUES ('{Guid.CreateVersion7()}', '{me.Subject}', '{other.Subject}', '{otherListing}', now());
            """);
        var (photo, gone) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await AddPhotoAsync(me.Subject, photo, [1, 2, 3]);
        await AddPhotoAsync(me.Subject, gone, null);
        await AddPhotoAsync(other.Subject, Guid.CreateVersion7(), [9]);
        await db.ExecuteAsync("admin", $"UPDATE listing.listing SET photo_ids = ARRAY['{photo}', '{gone}']::uuid[] WHERE id = '{listingId}'");

        var token = TestTokens.Create(me.Subject, extraClaims: new Dictionary<string, object> { ["email"] = "me@example.test" });
        using var zip = await ExportAsync(token);

        Assert.Equal(["README.txt", "data.json", "messages.json", $"photos/{photo}.jpg", "photos/not-available.txt"], zip.Entries.Select(e => e.FullName));
        Assert.Equal([1, 2, 3], Bytes(zip, $"photos/{photo}.jpg"));
        Assert.Equal(gone + "\n", Encoding.UTF8.GetString(Bytes(zip, "photos/not-available.txt")));
        var raw = Encoding.UTF8.GetString(Bytes(zip, "data.json"));
        var data = JsonDocument.Parse(raw).RootElement;
        Assert.Equal("me@example.test", data.GetProperty("account").GetProperty("email").GetString());
        Assert.Equal("မောင်မောင်", data.GetProperty("profile").GetProperty("displayName").GetString());
        Assert.Contains("မောင်မောင်", raw, StringComparison.Ordinal); // readable, not escaped
        Assert.Equal("owner", data.GetProperty("advertiser").GetProperty("type").GetString());
        var ad = Assert.Single(data.GetProperty("listings").EnumerateArray());
        Assert.Equal(listingId, ad.GetProperty("id").GetGuid());
        Assert.Equal("990002", ad.GetProperty("property").GetProperty("postalCode").GetString());
        Assert.NotEmpty(ad.GetProperty("history").EnumerateArray());
        Assert.StartsWith("#13-", Assert.Single(data.GetProperty("unitNumbers").GetProperty("properties").EnumerateArray()).GetProperty("unitNumber").GetString(), StringComparison.Ordinal);
        Assert.Single(data.GetProperty("roomRequests").EnumerateArray());
        var conversations = data.GetProperty("conversations").EnumerateArray().ToDictionary(c => c.GetProperty("id").GetGuid());
        Assert.Equal(new[] { mine, incoming }.Order(), conversations.Keys.Order());
        var messagesRaw = Encoding.UTF8.GetString(Bytes(zip, "messages.json"));
        var message = Assert.Single(JsonDocument.Parse(messagesRaw).RootElement.EnumerateArray());
        Assert.Equal((mine, "Hi, is it available?"), (message.GetProperty("conversationId").GetGuid(), message.GetProperty("body").GetString()));
        Assert.DoesNotContain("secret words", messagesRaw, StringComparison.Ordinal);
        Assert.Equal("my own report", Assert.Single(data.GetProperty("adReports").EnumerateArray()).GetProperty("details").GetString());
        Assert.Single(data.GetProperty("devices").EnumerateArray());
        Assert.Single(data.GetProperty("blocks").EnumerateArray());
        Assert.Equal(token, _saved.Token);
        Assert.Equal(1, data.GetProperty("savedRooms").GetArrayLength());

        Assert.DoesNotContain("secret words", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("a report about me", raw, StringComparison.Ordinal);
        Assert.DoesNotContain(other.Subject.ToString(), raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("push-token", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("review", raw, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1L, await CountAsync("admin.audit_log", $"action = 'account.data_exported' AND actor_id = '{me.Subject}'"));
    }

    [Fact]
    public async Task The_export_and_the_profile_do_not_tell_that_someone_was_reported()
    {
        // The same history for two people; only the first one's ads were reported and are therefore still stored.
        var results = new List<string>();
        foreach (var reported in new[] { true, false })
        {
            var (person, deleted) = await PublishedListingAsync();
            var ended = await PublishAsAsync(person);
            var request = await PostRequestAsync(person);
            var (deletedPhoto, endedPhoto) = (Guid.CreateVersion7(), Guid.CreateVersion7());
            await AddPhotoAsync(person.Subject, deletedPhoto, [1]);
            await AddPhotoAsync(person.Subject, endedPhoto, [2]);
            foreach (var path in reported ? new[] { $"listings/{deleted}", $"listings/{ended}", $"wanted/{request}" } : [])
            {
                Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/{path}", User().Token, """{ "reason": "scam" }""")).Status);
            }

            await db.ExecuteAsync("admin", $"""
                UPDATE listing.listing SET photo_ids = ARRAY['{deletedPhoto}']::uuid[], state = 'archived', deleted_at = '2026-08-01', updated_at = '2026-08-01' WHERE id = '{deleted}';
                UPDATE listing.listing SET photo_ids = ARRAY['{endedPhoto}']::uuid[], state = 'expired', updated_at = '2025-10-01' WHERE id = '{ended}';
                UPDATE wanted.wanted_ad SET state = 'archived', deleted_at = '2026-08-01', updated_at = '2026-08-01' WHERE id = '{request}';
                DELETE FROM notification.notification WHERE user_id = '{person.Subject}';
                """);
            await RunRetentionAsync();
            Assert.Equal(reported ? 2L : 0L, await CountAsync("listing.listing", $"advertiser_id = '{person.Subject}'"));

            using var zip = await ExportAsync(person.Token);
            var data = JsonDocument.Parse(Bytes(zip, "data.json")).RootElement;
            results.Add(string.Join('|', zip.Entries.Select(e => e.FullName)) + "|" + string.Join('|', AdSections.Select(s => data.GetProperty(s).GetRawText())));
        }

        Assert.Equal(results[1], results[0]);
    }

    [Fact]
    public async Task Long_conversations_are_exported_completely_and_in_order()
    {
        var (_, listingId) = await PublishedListingAsync();
        var me = User();
        var conversation = await StartConversationAsync(me, listingId);
        await db.ExecuteAsync("admin", $"""
            INSERT INTO messaging.message (id, conversation_id, sender_id, seq, body, sent_at)
            SELECT gen_random_uuid(), '{conversation}', '{me.Subject}', n, 'message ' || n, now() FROM generate_series(2, 1200) n
            """);
        using var zip = await ExportAsync(me.Token);
        var messages = JsonDocument.Parse(Bytes(zip, "messages.json")).RootElement.EnumerateArray().Select(m => m.GetProperty("body").GetString()).ToList();
        Assert.Equal(1200, messages.Count);
        Assert.Equal(["message 500", "message 501", "message 502"], messages.Skip(499).Take(3));
        Assert.Equal("message 1200", messages[^1]);
    }

    [Fact]
    public async Task A_photo_that_fails_while_streaming_never_yields_a_file_that_looks_complete()
    {
        var export = Factory.Services;
        var person = Guid.CreateVersion7();
        var (first, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await AddPhotoAsync(person, first, [1]);
        await AddPhotoAsync(person, second, [2]);
        _storage.FailKey = $"{second}/large";
        await using var scope = export.CreateAsyncScope();
        using var output = new MemoryStream();
        await Assert.ThrowsAsync<MediaStorageUnavailableException>(() => scope.ServiceProvider.GetRequiredService<DataExport>()
            .WriteAsync(new PreparedExport(person, DatabaseFixture.Now, "{}"u8.ToArray(), [first, second]), output, CancellationToken.None));
        output.Position = 0;
        Assert.Throws<InvalidDataException>(() => new ZipArchive(output, ZipArchiveMode.Read));
    }

    [Fact]
    public void One_export_runs_per_person_and_a_few_per_process()
    {
        var gate = new ExportGate(Microsoft.Extensions.Options.Options.Create(new ExportOptions { MaxConcurrent = 2 }));
        var (a, b, c) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var place = gate.TryEnter(a)!;
        Assert.Null(gate.TryEnter(a));
        using var other = gate.TryEnter(b);
        Assert.NotNull(other);
        Assert.Null(gate.TryEnter(c));
        place.Dispose();
        Assert.NotNull(gate.TryEnter(c));
    }

    [Fact]
    public async Task A_person_with_nothing_yet_still_gets_a_valid_export()
    {
        using var zip = await ExportAsync(User().Token);
        var data = JsonDocument.Parse(Bytes(zip, "data.json")).RootElement;
        Assert.Equal(JsonValueKind.Null, data.GetProperty("advertiser").ValueKind);
        Assert.Equal(0, data.GetProperty("listings").GetArrayLength());
    }

    [Fact]
    public async Task Deleting_and_exporting_need_a_recent_sign_in_and_cancelling_does_not()
    {
        var subject = Guid.CreateVersion7();
        var policy = (await SendAsync(HttpMethod.Get, "/profile/v1/account-policy", User().Token)).Body;
        Assert.Equal((14, 30, 5), (policy.GetProperty("deletionGraceDays").GetInt32(), policy.GetProperty("deletionMaxDays").GetInt32(), policy.GetProperty("recentSignInMinutes").GetInt32()));

        var stale = SignedInAt(subject, DatabaseFixture.Now.AddMinutes(-6).ToUnixTimeSeconds());
        foreach (var token in new[] { stale, SignedInAt(subject, "soon"), SignedInAt(subject, 0) })
        {
            foreach (var path in new[] { ExportPath, "/profile/v1/me/deletion" })
            {
                var refused = await SendAsync(HttpMethod.Post, path, token);
                Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
                Assert.Equal("auth.recent_sign_in_required", refused.Body.GetProperty("code").GetString());
            }
        }

        for (var i = 0; i < 12; i++) // refused calls do not use up the limits (10 an hour)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, "/profile/v1/me/deletion", stale)).Status);
        }

        var fresh = SignedInAt(subject, DatabaseFixture.Now.AddMinutes(-4).ToUnixTimeSeconds());
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, "/profile/v1/me/deletion", fresh)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Delete, "/profile/v1/me/deletion", stale)).Status);
    }

    [Fact]
    public async Task An_export_that_would_lack_something_is_an_error_and_exports_are_limited()
    {
        _settings["ProfileRateLimits:ExportsPerDay"] = "3";
        var person = User();
        _saved.Fail = true;
        var refused = await SendAsync(HttpMethod.Post, ExportPath, person.Token);
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "profile.export_unavailable"), (refused.Status, refused.Body.GetProperty("code").GetString()));

        _saved.Fail = false;
        var photo = Guid.CreateVersion7();
        await AddPhotoAsync(person.Subject, photo, [1]);
        await db.ExecuteAsync("admin", $"UPDATE media.media_asset SET created_at = '2027-01-01' WHERE id = '{photo}'"); // a recent upload, not in an ad yet
        _storage.Fail = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await SendAsync(HttpMethod.Post, ExportPath, person.Token)).Status);
        Assert.Equal(0L, await CountAsync("admin.audit_log", $"action = 'account.data_exported' AND actor_id = '{person.Subject}'"));

        _storage.Fail = false;
        (await ExportAsync(person.Token)).Dispose();
        Assert.Equal(HttpStatusCode.TooManyRequests, (await SendAsync(HttpMethod.Post, ExportPath, person.Token)).Status);
    }

    [Fact]
    public async Task An_undecided_scam_report_delays_the_deletion_until_the_decision_but_at_most_thirty_days()
    {
        var (decided, first) = await PublishedListingAsync();
        var (undecided, second) = await PublishedListingAsync();
        var (minor, third) = await PublishedListingAsync();
        foreach (var (listing, reason) in new[] { (first, "scam"), (second, "scam"), (third, "other") })
        {
            Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listing}", User().Token, $$"""{ "reason": "{{reason}}", "details": "synthetic" }""")).Status);
        }

        foreach (var person in new[] { decided, undecided, minor })
        {
            var asked = await SendAsync(HttpMethod.Post, "/profile/v1/me/deletion", person.Token);
            Assert.Equal(HttpStatusCode.Accepted, asked.Status);
            Assert.DoesNotContain("report", asked.Raw, StringComparison.OrdinalIgnoreCase); // nobody learns that they were reported
        }

        var before = (await SendAsync(HttpMethod.Get, "/profile/v1/me", undecided.Token)).Raw;
        _clock.Now = DatabaseFixture.Now.AddDays(15);
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountDeletionService>().RunAsync(null, CancellationToken.None);
        }

        Assert.Equal(before, (await SendAsync(HttpMethod.Get, "/profile/v1/me", undecided.Token)).Raw); // the delay leaves no trace
        Assert.Equal(1L, await CountAsync("profile.user_profile", $"user_id = '{undecided.Subject}' AND deletion_retry_at > '{_clock.Now:O}'"));
        Assert.Equal(0L, await CountAsync("profile.user_profile", $"user_id = '{minor.Subject}'"));
        Assert.False(await TryDeleteAsync(decided));
        Assert.False(await TryDeleteAsync(undecided));
        Assert.False(await TryDeleteAsync(minor)); // already gone: only urgent reports hold a deletion

        await db.ExecuteAsync("admin", $"UPDATE admin.report_case SET status = 'dismissed', closed_at = now(), closed_by = '{Guid.CreateVersion7()}' WHERE subject_id = '{first}'");
        _clock.Now = _clock.Now.AddHours(2);
        Assert.True(await TryDeleteAsync(decided));
        Assert.False(await TryDeleteAsync(undecided));

        _clock.Now = DatabaseFixture.Now.AddDays(30).AddMinutes(1);
        Assert.True(await TryDeleteAsync(undecided));
        Assert.Equal(0L, await CountAsync("profile.user_profile", $"user_id = '{undecided.Subject}'"));
    }

    [Fact]
    public async Task The_person_gets_an_e_mail_when_deletion_is_asked_for_and_when_it_is_done()
    {
        var (person, _) = await PublishedListingAsync();
        _identity.Emails[person.Subject] = $"{person.Subject:N}@example.test";
        await SendAsync(HttpMethod.Patch, "/profile/v1/me", person.Token, """{ "language": "en" }""");
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, "/profile/v1/me/deletion", person.Token)).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, "/profile/v1/me/deletion", person.Token)).Status);
        var asked = await MailAsync(1);
        Assert.Equal((_identity.Emails[person.Subject], "Your TohEain account will be deleted"), (asked.To, asked.Subject));

        _clock.Now = DatabaseFixture.Now.AddDays(14);
        Assert.True(await TryDeleteAsync(person));
        var done = await MailAsync(2);
        Assert.Equal((_identity.Emails[person.Subject], "Your TohEain account is deleted"), (done.To, done.Subject));
        Assert.Contains("https://web.example.test/en/account-deletion", done.Text, StringComparison.Ordinal);
        Assert.Equal(2, _mail.Sent.Count); // asking twice sends once
    }

    private async Task<(string To, string Subject, string Text)> MailAsync(int number)
    {
        for (var i = 0; i < 100 && _mail.Sent.Count < number; i++)
        {
            await Task.Delay(50);
        }

        Assert.True(_mail.Sent.Count >= number, "The e-mail did not arrive.");
        return _mail.Sent[number - 1];
    }

    [Fact]
    public async Task A_delayed_deletion_can_still_be_cancelled()
    {
        var (person, listing) = await PublishedListingAsync();
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listing}", User().Token, """{ "reason": "scam", "details": "synthetic" }""")).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, "/profile/v1/me/deletion", person.Token)).Status);
        _clock.Now = DatabaseFixture.Now.AddDays(15);
        Assert.False(await TryDeleteAsync(person));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Delete, "/profile/v1/me/deletion", person.Token)).Status);

        _clock.Now = DatabaseFixture.Now.AddDays(31);
        Assert.False(await TryDeleteAsync(person));
        Assert.Equal(1L, await CountAsync("profile.user_profile", $"user_id = '{person.Subject}' AND deletion_requested_at IS NULL"));
    }

    private async Task<bool> TryDeleteAsync(Caller person)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AccountDeletionService>().DeleteAsync(person.Subject, CancellationToken.None);
    }

    private static string SignedInAt(Guid subject, object authTime) =>
        TestTokens.Create(subject, extraClaims: new Dictionary<string, object> { ["auth_time"] = authTime });

    private async Task AddPhotoAsync(Guid owner, Guid id, byte[]? content)
    {
        await db.ExecuteAsync("admin", $"""
            INSERT INTO media.media_asset (id, owner_id, content_hash, original_bytes, created_at) VALUES ('{id}', '{owner}', '{Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(id.ToByteArray()))}', 10, '2026-12-01'::timestamptz + interval '1 second' * {Interlocked.Increment(ref _price)});
            INSERT INTO media.media_variant (asset_id, name, width, height, bytes, storage_key)
            SELECT '{id}', name, 400, 400, 3, '{id}/' || name FROM unnest(ARRAY['thumb', 'medium', 'large']) AS name;
            """);
        if (content is not null)
        {
            _storage.Objects[$"{id}/large"] = content;
        }
    }

    private async Task<ZipArchive> ExportAsync(string token)
    {
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ExportPath, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return new ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync()), ZipArchiveMode.Read);
    }

    private static byte[] Bytes(ZipArchive zip, string name)
    {
        using var stream = zip.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed class FakeSavedItems : ISavedItemsReader
    {
        public bool Fail { get; set; }

        public string? Token { get; private set; }

        /// <summary>As on a server without <c>Export:SavedItemsKey</c>.</summary>
        public bool NoKey { get; set; }

        public Task<IReadOnlyList<PersonalDataSection>> ReadAsync(string bearerToken, CancellationToken cancellationToken)
        {
            Token = bearerToken;
            return Fail
                ? throw new HttpRequestException("Search.Api is unavailable.")
                : Task.FromResult<IReadOnlyList<PersonalDataSection>>([new("savedRooms", """[{ "listingId": "x" }]"""), new("savedSearches", "[]")]);
        }

        public Task<IReadOnlyList<PersonalDataSection>?> ReadByLinkAsync(Guid userId, CancellationToken cancellationToken) =>
            NoKey ? Task.FromResult<IReadOnlyList<PersonalDataSection>?>(null)
            : Fail ? throw new HttpRequestException("Search.Api is unavailable.")
            : Task.FromResult<IReadOnlyList<PersonalDataSection>?>([new("savedRooms", $$"""[{ "listingId": "{{userId}}" }]"""), new("savedSearches", "[]")]);
    }

    private sealed class FakeStorage : IMediaStorage
    {
        public System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> Objects { get; } = new(StringComparer.Ordinal);

        public bool Fail { get; set; }

        public string? FailKey { get; set; }

        public Task PutAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken)
        {
            Objects[key] = content;
            return Task.CompletedTask;
        }

        public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken) => Fail || key == FailKey
            ? throw new MediaStorageUnavailableException("Media storage could not be read.")
            : Task.FromResult<Stream?>(Objects.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);

        public Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
        {
            foreach (var key in keys)
            {
                Objects.TryRemove(key, out _);
            }

            return Task.CompletedTask;
        }
    }
}
