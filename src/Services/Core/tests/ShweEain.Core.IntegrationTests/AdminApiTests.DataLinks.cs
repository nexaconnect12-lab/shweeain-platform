using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ShweEain.Core.Api.Mail;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>Suspended people get at their data with a link sent to the account's own address (K-203, ADR-0032).</summary>
public sealed partial class AdminApiTests
{
    private const string LinkPath = "/profile/v1/data-link";

    [Fact]
    public async Task Staff_find_an_account_by_its_address_and_the_search_is_recorded_without_it()
    {
        var person = User();
        var address = $"{person.Subject:N}@example.test";
        _identity.Emails[person.Subject] = address;
        var staff = Guid.CreateVersion7();
        var support = TestTokens.Admin(staff, ["support"]);

        var found = await SendAsync(HttpMethod.Post, "/admin/v1/users/find", support, JsonSerializer.Serialize(new { email = $" {address.ToUpperInvariant()} " }));
        Assert.Equal((HttpStatusCode.OK, person.Subject), (found.Status, found.Body.GetProperty("userId").GetGuid()));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, "/admin/v1/users/find", support, """{ "email": "nobody@example.test" }""")).Status);
        foreach (var bad in new[] { "{}", """{ "email": "" }""", """{ "email": "a, b@example.test" }""", """{ "email": "Name <a@example.test>" }""" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, "/admin/v1/users/find", support, bad)).Status);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, "/admin/v1/users/find", person.Token, JsonSerializer.Serialize(new { email = address }))).Status);
        Assert.Equal(1L, await CountAsync("admin.audit_log", $"action = 'account.searched' AND actor_id = '{staff}' AND target_id = '{person.Subject}'"));
        Assert.Equal(1L, await CountAsync("admin.audit_log", $"action = 'account.searched' AND actor_id = '{staff}' AND target_id = 'not_found'"));
        Assert.Equal(0L, await CountAsync("admin.audit_log", $"actor_id = '{staff}' AND to_jsonb(audit_log)::text ILIKE '%@example.test%'"));

        _identity.Fail = true;
        Assert.Equal(HttpStatusCode.BadGateway, (await SendAsync(HttpMethod.Post, "/admin/v1/users/find", support, JsonSerializer.Serialize(new { email = address }))).Status);
    }

    [Fact]
    public async Task A_suspended_person_downloads_and_deletes_with_the_link_and_staff_never_see_it()
    {
        var (person, admin) = await SuspendedAsync("en");
        var sent = await SendLinkAsync(person, admin);
        Assert.True(sent.Status == HttpStatusCode.OK, sent.Raw);
        var (to, subject, text) = Assert.Single(_mail.Sent);
        Assert.Equal((_identity.Emails[person.Subject], "Your TohEain data"), (to, subject));
        var token = TokenOf(text, "en");
        Assert.DoesNotContain(token, sent.Raw, StringComparison.Ordinal);
        Assert.Equal(0L, await CountAsync("profile.data_link", $"encode(token_hash, 'escape') LIKE '%{token}%'"));

        var body = JsonSerializer.Serialize(new { token });
        var check = await SendAsync(HttpMethod.Post, $"{LinkPath}/check", null, body);
        Assert.Equal((HttpStatusCode.OK, "no-store"), (check.Status, check.CacheControl));
        Assert.Equal(DatabaseFixture.Now.AddHours(72), check.Body.GetProperty("expiresAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, check.Body.GetProperty("deletionScheduledFor").ValueKind);

        using (var client = Factory.CreateClient())
        {
            using var response = await client.PostAsync($"{LinkPath}/export", new StringContent(body, Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var zip = new ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
            var data = JsonDocument.Parse(Bytes(zip, "data.json")).RootElement;
            Assert.Equal(person.Subject, data.GetProperty("account").GetProperty("id").GetGuid());
            Assert.Equal(_identity.Emails[person.Subject], data.GetProperty("account").GetProperty("email").GetString());
            Assert.Single(data.GetProperty("listings").EnumerateArray());

            Assert.Equal(person.Subject, Assert.Single(data.GetProperty("savedRooms").EnumerateArray()).GetProperty("listingId").GetGuid());
            Assert.DoesNotContain("without signing in", Encoding.UTF8.GetString(Bytes(zip, "README.txt")), StringComparison.Ordinal);
        }

        var deletion = await SendAsync(HttpMethod.Post, $"{LinkPath}/deletion", null, body);
        Assert.Equal((HttpStatusCode.OK, DatabaseFixture.Now.AddDays(14)), (deletion.Status, deletion.Body.GetProperty("deletionScheduledFor").GetDateTimeOffset()));
        Assert.Equal(1L, await CountAsync("profile.user_profile", $"user_id = '{person.Subject}' AND deletion_scheduled_for IS NOT NULL"));
        var kept = await SendAsync(HttpMethod.Post, $"{LinkPath}/deletion/cancel", null, body);
        Assert.Equal((HttpStatusCode.OK, JsonValueKind.Null), (kept.Status, kept.Body.GetProperty("deletionScheduledFor").ValueKind));
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(HttpMethod.Post, $"{LinkPath}/deletion/cancel", null, body)).Status);
        Assert.Equal("account.data_exported,account.deletion_requested,account.deletion_cancelled", await db.ScalarAsync<string>("admin",
            $"SELECT string_agg(action, ',' ORDER BY sequence) FROM admin.audit_log WHERE actor_id = '{person.Subject}' AND details = 'data link'"));
        Assert.Equal(1L, await CountAsync("admin.audit_log", $"action = 'account.data_link_sent' AND target_id = '{person.Subject}'"));

        // Once the account is erased the link is gone with it.
        await SendAsync(HttpMethod.Post, $"{LinkPath}/deletion", null, body);
        await db.ExecuteAsync("admin", $"DELETE FROM profile.user_profile WHERE user_id = '{person.Subject}'");
        Assert.Equal(0L, await CountAsync("profile.data_link", $"user_id = '{person.Subject}'"));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"{LinkPath}/check", null, body)).Status);
    }

    [Fact]
    public async Task Saved_rooms_missing_from_a_download_are_named_and_a_failure_is_an_error_that_costs_no_download()
    {
        _settings["DataLink:MaxDownloads"] = "1";
        var (person, admin) = await SuspendedAsync("en");
        await SendLinkAsync(person, admin);
        var token = TokenOf(_mail.Sent[0].Text, "en");
        _saved.Fail = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await UseAsync("export", token));
        _saved.Fail = false;

        // Without the key: not in the file, and it says so, never an empty list as if nothing was saved.
        _saved.NoKey = true;
        using var client = Factory.CreateClient();
        using var response = await client.PostAsync($"{LinkPath}/export", new StringContent(JsonSerializer.Serialize(new { token }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var zip = new ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
        Assert.False(JsonDocument.Parse(Bytes(zip, "data.json")).RootElement.TryGetProperty("savedRooms", out _));
        Assert.Contains("saved rooms and searches are not in it", Encoding.UTF8.GetString(Bytes(zip, "README.txt")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_link_ends_with_time_a_newer_link_the_suspension_or_too_many_downloads()
    {
        _settings["DataLink:MaxDownloads"] = "1";
        var (person, admin) = await SuspendedAsync("my");
        await SendLinkAsync(person, admin);
        var first = TokenOf(_mail.Sent[0].Text, "my");
        Assert.Equal("data_link.sent_recently", (await SendLinkAsync(person, admin)).Body.GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.OK, await UseAsync("export", first));
        Assert.Equal(HttpStatusCode.TooManyRequests, await UseAsync("export", first));
        Assert.Equal(HttpStatusCode.OK, await UseAsync("check", first));

        _clock.Now = _clock.Now.AddMinutes(11);
        Assert.Equal(HttpStatusCode.OK, (await SendLinkAsync(person, admin)).Status);
        var second = TokenOf(_mail.Sent[1].Text, "my");
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.OK), (await UseAsync("check", first), await UseAsync("check", second)));

        _clock.Now = _clock.Now.AddHours(72);
        foreach (var call in new[] { "check", "export", "deletion", "deletion/cancel" })
        {
            Assert.Equal(HttpStatusCode.NotFound, await UseAsync(call, second));
        }

        Assert.Equal(HttpStatusCode.OK, (await SendLinkAsync(person, admin)).Status);
        var third = TokenOf(_mail.Sent[2].Text, "my");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{person.Subject}/unsuspend", admin, "{}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, await UseAsync("check", third));
        Assert.Equal("data_link.not_suspended", (await SendLinkAsync(person, admin)).Body.GetProperty("code").GetString());

        foreach (var wrong in new[] { "", "x", new string('A', 43), new string('A', 1000) })
        {
            Assert.Equal(HttpStatusCode.NotFound, await UseAsync("check", wrong));
        }
    }

    [Fact]
    public async Task A_link_that_cannot_be_sent_leaves_nothing_behind()
    {
        var (person, admin) = await SuspendedAsync("en");
        Assert.Equal(HttpStatusCode.Forbidden, (await SendLinkAsync(person, TestTokens.Admin(Guid.CreateVersion7(), ["support"]))).Status);
        _mail.Fail = true;
        Assert.Equal("data_link.mail_failed", (await SendLinkAsync(person, admin)).Body.GetProperty("code").GetString());
        Assert.Equal(0L, await CountAsync("profile.data_link", $"user_id = '{person.Subject}'"));
        _mail.Fail = false;
        _mail.Enabled = false;
        Assert.Equal("data_link.not_set_up", (await SendLinkAsync(person, admin)).Body.GetProperty("code").GetString());
        _mail.Enabled = true;
        _identity.Emails.Remove(person.Subject);
        Assert.Equal("data_link.no_address", (await SendLinkAsync(person, admin)).Body.GetProperty("code").GetString());
        Assert.Empty(_mail.Sent);
        Assert.Equal(0L, await CountAsync("admin.audit_log", $"action = 'account.data_link_sent' AND target_id = '{person.Subject}'"));
    }

    private Task<Response> SendLinkAsync(Caller person, string staff) => SendAsync(HttpMethod.Post, $"/admin/v1/users/{person.Subject}/data-link", staff, "{}");

    private async Task<HttpStatusCode> UseAsync(string call, string token) =>
        (await SendAsync(HttpMethod.Post, $"{LinkPath}/{call}", null, JsonSerializer.Serialize(new { token }))).Status;

    private async Task<(Caller Person, string Admin)> SuspendedAsync(string language)
    {
        var (person, _) = await PublishedListingAsync();
        await SendAsync(HttpMethod.Patch, "/profile/v1/me", person.Token, JsonSerializer.Serialize(new { language }));
        _identity.Emails[person.Subject] = $"{person.Subject:N}@example.test";
        _identity.Roles[person.Subject] = ["user"];
        var admin = TestTokens.Admin(Guid.CreateVersion7(), ["admin"]);
        var suspended = await SendAsync(HttpMethod.Post, $"/admin/v1/users/{person.Subject}/suspend", admin, """{ "reason": "spam" }""");
        Assert.True(suspended.Status == HttpStatusCode.Created, suspended.Raw);
        return (person, admin);
    }

    private static string TokenOf(string text, string language)
    {
        var match = Regex.Match(text, $@"https://web\.example\.test/{language}/my-data#([A-Za-z0-9_-]{{43}})\s");
        Assert.True(match.Success, text);
        return match.Groups[1].Value;
    }

    private sealed class FakeMail : IMailSender
    {
        public bool Enabled { get; set; } = true;

        public bool Fail { get; set; }

        public List<(string To, string Subject, string Text)> Sent { get; } = [];

        public Task SendAsync(string to, string subject, string text, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new MailUnavailableException("The mail server did not accept the message.");
            }

            Sent.Add((to, subject, text));
            return Task.CompletedTask;
        }
    }
}
