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
using Npgsql;
using ShweEain.Admin.Application;
using ShweEain.Profile.Application;
using ShweEain.Core.Api.Export;
using ShweEain.Media.Application;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Administration and moderation through the real Core.Api host (FR-ADM-01, FR-ADM-04, Phase 20, ADR-0018): admin-portal
/// tokens only, moderation with reasons, notices and the audit log, member reports and the queue, conversation reports
/// from Messaging's event, suspensions and their effects, and the tamper-evident audit log.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed partial class AdminApiTests(DatabaseFixture db) : IDisposable
{
    private static readonly int[] FirstRoom = [0];
    private static readonly int[] NoStations = [];
    private static readonly string[] NoStrings = [];
    private static readonly string[] NightShifts = ["works_night_shifts"];
    private static readonly string[] QuietHome = ["quiet_home"];
    private static readonly string[] ChatOnly = ["in_app_chat"];
    private static int _price = 4_100;

    private readonly MovableClock _clock = new(DatabaseFixture.Now);
    private readonly FakeIdentity _identity = new();
    private readonly FakeSavedItems _saved = new();
    private readonly FakeStorage _storage = new();
    private readonly Dictionary<string, string?> _settings = [];
    private ApiFactory? _factory;

    private readonly FakeAiProvider _ai = new();
    private readonly FakeMail _mail = new();

    private ApiFactory Factory => _factory ??= new ApiFactory(db, _clock, _identity, _saved, _storage, _settings, _ai, _mail);

    public void Dispose() => _factory?.Dispose();

    [Fact]
    public async Task Only_admin_portal_tokens_signed_in_with_a_second_factor_reach_the_admin_api()
    {
        var person = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/admin/v1/me", null)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "/admin/v1/me", TestTokens.Create(person, ["user", "admin"]))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "/admin/v1/me", TestTokens.Admin(person, ["admin"], acr: "pwd"))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "/admin/v1/me", TestTokens.Admin(person, ["user"]))).Status);

        var me = await SendAsync(HttpMethod.Get, "/admin/v1/me", TestTokens.Admin(person, ["user", "support"]));
        Assert.Equal(HttpStatusCode.OK, me.Status);
        Assert.Equal("no-store", me.CacheControl);
        Assert.Equal(["support"], Strings(me.Body.GetProperty("roles")));
        Assert.Contains("reports.view", Strings(me.Body.GetProperty("permissions")));
        Assert.DoesNotContain("reports.handle", Strings(me.Body.GetProperty("permissions")));

        // Support can look but not decide; moderators cannot suspend or read the audit log.
        var support = TestTokens.Admin(person, ["support"]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/admin/v1/dashboard", support)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, $"/admin/v1/reports/{Guid.CreateVersion7()}/dismiss", support, "{}")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "/admin/v1/listings/review", support)).Status);
        var moderator = TestTokens.Admin(person, ["moderator"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{Guid.CreateVersion7()}/suspend", moderator, """{ "reason": "scam" }""")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "/admin/v1/audit", moderator)).Status);

        // And an admin-portal token is no member token.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "/profile/v1/me", TestTokens.Admin(person, ["user", "admin"]))).Status);
    }

    [Fact]
    public async Task Removing_a_live_listing_needs_a_reason_is_audited_and_tells_the_advertiser_why()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var moderator = Guid.CreateVersion7();
        var token = TestTokens.Admin(moderator, ["moderator"]);

        var view = await SendAsync(HttpMethod.Get, $"/admin/v1/listings/{listingId}", token);
        Assert.Equal(HttpStatusCode.OK, view.Status);
        Assert.Equal("active", view.Body.GetProperty("state").GetString());
        Assert.Equal(advertiser.Subject, view.Body.GetProperty("advertiserId").GetGuid());

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/remove", token, """{ "reason": "because" }""")).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/remove", token, JsonSerializer.Serialize(new { reason = "scam", note = new string('x', 1001) }))).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null)).Status);

        var removed = await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/remove", token, """{ "reason": "scam", "note": "Asked for a deposit before viewing." }""");
        Assert.Equal(HttpStatusCode.NoContent, removed.Status);
        Assert.Equal(HttpStatusCode.Gone, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/remove", token, """{ "reason": "scam" }""")).Status);

        Assert.Equal("scam|Asked for a deposit before viewing.|moderator", await db.ScalarAsync<string>("admin",
            $"SELECT reason || '|' || details || '|' || actor_roles FROM admin.audit_log WHERE action = 'listing.removed' AND target_id = '{listingId}' AND actor_id = '{moderator}'"));

        var inbox = await SendAsync(HttpMethod.Get, "/notifications/v1/inbox", advertiser.Token);
        var notice = inbox.Body.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("kind").GetString() == "moderation_notice");
        Assert.Equal(listingId, notice.GetProperty("data").GetProperty("listingId").GetGuid());
        Assert.Equal("removed", notice.GetProperty("data").GetProperty("decision").GetString());
        Assert.Equal("scam", notice.GetProperty("data").GetProperty("reason").GetString());
        Assert.DoesNotContain("deposit", notice.GetRawText(), StringComparison.Ordinal); // the internal note stays internal
    }

    [Fact]
    public async Task Removing_one_photo_keeps_the_ad_online_is_audited_and_tells_the_advertiser_why()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        Guid[] photos = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        await db.ExecuteAsync("admin", $"UPDATE listing.listing SET photo_ids = ARRAY['{photos[0]}','{photos[1]}']::uuid[] WHERE id = '{listingId}'");
        var moderator = Guid.CreateVersion7();
        var token = TestTokens.Admin(moderator, ["moderator"]);
        var path = $"/admin/v1/listings/{listingId}/photos/{photos[0]}/remove";

        const string body = """{ "reason": "prohibited", "note": "Shows a face." }""";
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, path, token, """{ "reason": "because" }""")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, path, TestTokens.Admin(Guid.CreateVersion7(), ["support"]), body)).Status);
        Assert.Equal("listing.own_listing", (await SendAsync(HttpMethod.Post, path, TestTokens.Admin(advertiser.Subject, ["moderator"]), body)).Body.GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, path, token, body)).Status);
        var again = await SendAsync(HttpMethod.Post, path, token, body);
        Assert.Equal(HttpStatusCode.NotFound, again.Status);
        Assert.Equal("listing.photo_not_found", again.Body.GetProperty("code").GetString());

        var shown = await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null);
        Assert.Equal(HttpStatusCode.OK, shown.Status);
        Assert.Equal(photos[1], Assert.Single(shown.Body.GetProperty("photos").EnumerateArray()).GetProperty("id").GetGuid());

        Assert.Equal($"prohibited|photo {photos[0]}: Shows a face.", await db.ScalarAsync<string>("admin",
            $"SELECT reason || '|' || details FROM admin.audit_log WHERE action = 'listing.photo_removed' AND target_id = '{listingId}' AND actor_id = '{moderator}'"));
        var inbox = await SendAsync(HttpMethod.Get, "/notifications/v1/inbox", advertiser.Token);
        var notice = inbox.Body.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("kind").GetString() == "moderation_notice");
        Assert.Equal("photo_removed", notice.GetProperty("data").GetProperty("decision").GetString());
        Assert.DoesNotContain("face", notice.GetRawText(), StringComparison.Ordinal);
        var history = await SendAsync(HttpMethod.Get, $"/listings/v1/my-listings/{listingId}/history", advertiser.Token);
        Assert.Contains("photo_removed", history.Raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Members_report_listings_and_requests_once_and_moderators_work_the_queue()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var tenant = User();
        var other = User();

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listingId}", null, """{ "reason": "scam" }""")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listingId}", tenant.Token, """{ "reason": "harassment" }""")).Status);
        var unverified = TestTokens.Create(Guid.CreateVersion7(), emailVerified: false);
        Assert.Equal("report.email_unverified", (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listingId}", unverified, """{ "reason": "scam" }""")).Body.GetProperty("code").GetString());
        Assert.Equal("report.own_content", (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listingId}", advertiser.Token, """{ "reason": "scam" }""")).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{Guid.CreateVersion7()}", tenant.Token, """{ "reason": "scam" }""")).Status);

        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listingId}", tenant.Token, """{ "reason": "wrong_information", "details": "The room is smaller than shown." }""")).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listingId}", tenant.Token, """{ "reason": "scam" }""")).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listingId}", other.Token, """{ "reason": "scam" }""")).Status);

        var seeker = User();
        var posted = await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", seeker.Token, WantedRequest());
        Assert.True(posted.Status == HttpStatusCode.Created, posted.Raw);
        var requestId = posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/wanted/{requestId}", tenant.Token, """{ "reason": "danger" }""")).Status);

        var moderator = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        var queue = await SendAsync(HttpMethod.Get, "/admin/v1/reports?kind=listing", moderator);
        Assert.Equal(HttpStatusCode.OK, queue.Status);
        var listingCase = queue.Body.GetProperty("items").EnumerateArray().Single(c => c.GetProperty("subjectId").GetGuid() == listingId);
        Assert.Equal(2, listingCase.GetProperty("reportCount").GetInt32()); // the repeat by the same tenant was not counted
        Assert.True(listingCase.GetProperty("urgent").GetBoolean());
        Assert.Equal(advertiser.Subject, listingCase.GetProperty("reportedUserId").GetGuid());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, "/admin/v1/reports?status=pending", moderator)).Status);
        Assert.Contains((await SendAsync(HttpMethod.Get, "/admin/v1/reports?kind=wanted_request", moderator)).Body.GetProperty("items").EnumerateArray(),
            c => c.GetProperty("subjectId").GetGuid() == requestId && c.GetProperty("urgent").GetBoolean());

        var caseId = listingCase.GetProperty("id").GetGuid();
        var detail = await SendAsync(HttpMethod.Get, $"/admin/v1/reports/{caseId}", moderator);
        var reports = detail.Body.GetProperty("reports").EnumerateArray().ToList();
        Assert.Equal(2, reports.Count);
        Assert.Contains(reports, r => r.GetProperty("details").GetString() == "The room is smaller than shown.");

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, $"/admin/v1/reports/{caseId}/resolve", moderator, """{ "outcome": "fixed" }""")).Status);
        var resolved = await SendAsync(HttpMethod.Post, $"/admin/v1/reports/{caseId}/resolve", moderator, """{ "outcome": "advertiser_contacted", "note": "Asked for real photos." }""");
        Assert.Equal(HttpStatusCode.OK, resolved.Status);
        Assert.Equal("resolved", resolved.Body.GetProperty("status").GetString());
        Assert.Equal("admin.case_closed", (await SendAsync(HttpMethod.Post, $"/admin/v1/reports/{caseId}/dismiss", moderator, "{}")).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/admin/v1/reports/{Guid.CreateVersion7()}", moderator)).Status);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM admin.audit_log WHERE action = 'case.resolved' AND target_id = '{caseId}'"));

        // The runtime role cannot delete reports.
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", $"DELETE FROM admin.user_report WHERE case_id = '{caseId}'"));
        Assert.Equal("42501", denied.SqlState);
    }

    [Fact]
    public async Task Concurrent_reports_on_one_listing_join_one_case_and_count_each_report()
    {
        var (_, listingId) = await PublishedListingAsync();
        var reporters = Enumerable.Range(0, 8).Select(_ => User()).ToList();
        var results = await Task.WhenAll(reporters.Select(r => SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listingId}", r.Token, """{ "reason": "wrong_information" }""")));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.Accepted, r.Status));
        Assert.Equal("1|8|8", await db.ScalarAsync<string>("admin",
            $"SELECT count(*) || '|' || max(c.report_count) || '|' || (SELECT count(*) FROM admin.user_report r WHERE r.subject_id = '{listingId}') FROM admin.report_case c WHERE c.subject_id = '{listingId}'"));
    }

    [Fact]
    public async Task A_conversation_report_reaches_the_queue_through_messagings_event_with_its_evidence()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var tenant = User();
        var started = await SendAsync(HttpMethod.Post, "/messaging/v1/conversations", tenant.Token,
            JsonSerializer.Serialize(new { subjectKind = "listing", subjectId = listingId, body = "Hi, is it available?" }));
        var conversationId = started.Body.GetProperty("conversation").GetProperty("id").GetGuid();
        var reply = await SendAsync(HttpMethod.Post, $"/messaging/v1/conversations/{conversationId}/messages", advertiser.Token, """{ "body": "Pay a deposit to my bank first." }""");
        var messageId = reply.Body.GetProperty("message").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/messaging/v1/conversations/{conversationId}/report", tenant.Token,
            JsonSerializer.Serialize(new { reason = "danger", messageId }))).Status);

        // The outbox event (as the consumer receives it) carries IDs and the reason, never the evidence.
        var payload = await db.ScalarAsync<string>("admin", $"SELECT payload::text FROM messaging.outbox WHERE event_type = 'messaging.report_filed' AND payload->'data'->>'conversationId' = '{conversationId}'");
        Assert.DoesNotContain("deposit", payload, StringComparison.Ordinal);
        var filed = AdminEvents.Parse(Encoding.UTF8.GetBytes(payload))!;
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var admin = scope.ServiceProvider.GetRequiredService<AdminService>();
            Assert.True(await admin.IngestMessageReportAsync(filed, CancellationToken.None));
            Assert.False(await admin.IngestMessageReportAsync(filed, CancellationToken.None)); // redelivery
        }

        var moderator = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        var queue = await SendAsync(HttpMethod.Get, "/admin/v1/reports?kind=conversation", moderator);
        var item = queue.Body.GetProperty("items").EnumerateArray().Single(c => c.GetProperty("subjectId").GetGuid() == conversationId);
        Assert.Equal(advertiser.Subject, item.GetProperty("reportedUserId").GetGuid());
        Assert.True(item.GetProperty("urgent").GetBoolean());
        var detail = await SendAsync(HttpMethod.Get, $"/admin/v1/reports/{item.GetProperty("id").GetGuid()}", moderator);
        var evidence = Assert.Single(detail.Body.GetProperty("reports").EnumerateArray()).GetProperty("evidence");
        Assert.Equal("Pay a deposit to my bank first.", evidence.GetProperty("evidence").GetString());
        Assert.Equal(listingId, evidence.GetProperty("subjectId").GetGuid());
    }

    [Fact]
    public async Task A_suspension_hides_the_accounts_content_stops_it_and_signs_it_out_and_lifting_lets_it_back_in()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var posted = await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", advertiser.Token, WantedRequest());
        var requestId = posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
        var adminId = Guid.CreateVersion7();
        var admin = TestTokens.Admin(adminId, ["admin"]);
        _identity.Roles[advertiser.Subject] = ["user"];

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{advertiser.Subject}/suspend", admin, """{ "reason": "rude" }""")).Status);
        Assert.Equal("admin.account_not_found", (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{Guid.CreateVersion7()}/suspend", admin, """{ "reason": "scam" }""")).Body.GetProperty("code").GetString());

        // A Keycloak failure is reported; the decision stands and repeating the command applies it.
        _identity.Fail = true;
        var failed = await SendAsync(HttpMethod.Post, $"/admin/v1/users/{advertiser.Subject}/suspend", admin, """{ "reason": "fake_listings", "note": "Same photos on five ads." }""");
        Assert.Equal(HttpStatusCode.BadGateway, failed.Status);
        _identity.Fail = false;
        var suspended = await SendAsync(HttpMethod.Post, $"/admin/v1/users/{advertiser.Subject}/suspend", admin, """{ "reason": "fake_listings" }""");
        Assert.Equal(HttpStatusCode.OK, suspended.Status); // already recorded
        Assert.True(suspended.Body.GetProperty("active").GetBoolean());
        Assert.Equal("Same photos on five ads.", suspended.Body.GetProperty("note").GetString());
        Assert.Contains((advertiser.Subject, false), _identity.Switched);
        Assert.Contains(advertiser.Subject, _identity.SignedOut);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/wanted/v1/requests/{requestId}", User().Token)).Status);
        // The remaining access token is refused where it matters until it lapses.
        Assert.Equal("report.account_restricted", (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{(await PublishedListingAsync()).ListingId}", advertiser.Token, """{ "reason": "scam" }""")).Body.GetProperty("code").GetString());
        Assert.NotEqual(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", advertiser.Token, WantedRequest())).Status);

        var account = await SendAsync(HttpMethod.Get, $"/admin/v1/users/{advertiser.Subject}", admin);
        Assert.Equal(HttpStatusCode.OK, account.Status);
        Assert.NotEqual(JsonValueKind.Null, account.Body.GetProperty("suspendedAt").ValueKind);
        Assert.Equal(1, account.Body.GetProperty("listings").GetProperty("paused").GetInt32());
        Assert.Equal("fake_listings", account.Body.GetProperty("suspensions")[0].GetProperty("reason").GetString());
        Assert.True((await SendAsync(HttpMethod.Get, "/admin/v1/dashboard", admin)).Body.GetProperty("activeSuspensions").GetInt32() >= 1);

        Assert.Equal("admin.self", (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{adminId}/suspend", admin, """{ "reason": "other" }""")).Body.GetProperty("code").GetString());

        var lifted = await SendAsync(HttpMethod.Post, $"/admin/v1/users/{advertiser.Subject}/unsuspend", admin, """{ "note": "Appeal accepted." }""");
        Assert.Equal(HttpStatusCode.OK, lifted.Status);
        Assert.False(lifted.Body.GetProperty("active").GetBoolean());
        Assert.Contains((advertiser.Subject, true), _identity.Switched);
        Assert.Equal("admin.not_suspended", (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{advertiser.Subject}/unsuspend", admin, "{}")).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", advertiser.Token, WantedRequest())).Status);

        var actions = await db.ScalarAsync<string>("admin",
            $"SELECT string_agg(action, ',' ORDER BY sequence) FROM admin.audit_log WHERE target_id = '{advertiser.Subject}' AND actor_id = '{adminId}'");
        Assert.Equal("account.suspended,account.viewed,account.unsuspended", actions);
    }

    [Fact]
    public async Task Staff_accounts_need_a_super_admin_and_a_suspended_administrator_is_refused_at_once()
    {
        var moderatorId = Guid.CreateVersion7();
        _identity.Roles[moderatorId] = ["moderator"];
        var moderator = TestTokens.Admin(moderatorId, ["moderator"]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/admin/v1/me", moderator)).Status);

        var admin = TestTokens.Admin(Guid.CreateVersion7(), ["admin"]);
        Assert.Equal("admin.target_protected", (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{moderatorId}/suspend", admin, """{ "reason": "other" }""")).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{moderatorId}/suspend", admin, """{ "reason": "other", "extra": 1 }""")).Status);

        // A staff account without a profile can be suspended by a super admin; it is refused at once, not after its token lapses.
        // Keycloak lets nobody switch its sign-in off from here (T-90), which must not look like a failed suspension.
        var root = TestTokens.Admin(Guid.CreateVersion7(), ["super_admin"]);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{moderatorId}/suspend", root, """{ "reason": "other", "note": "Account compromised." }""")).Status);
        Assert.Equal("admin.actor_suspended", (await SendAsync(HttpMethod.Get, "/admin/v1/me", moderator)).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{moderatorId}/unsuspend", root, "{}")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/admin/v1/me", moderator)).Status);
    }

    [Fact]
    public async Task The_audit_log_is_append_only_for_the_runtime_role_and_verification_finds_a_change_made_around_it()
    {
        var admin = TestTokens.Admin(Guid.CreateVersion7(), ["admin"]);
        await SendAsync(HttpMethod.Get, $"/admin/v1/users/{Guid.CreateVersion7()}", admin); // writes account.viewed

        var page = await SendAsync(HttpMethod.Get, "/admin/v1/audit", admin);
        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Equal("no-store", page.CacheControl);
        var latest = page.Body.GetProperty("items")[0];
        Assert.Equal("account.viewed", latest.GetProperty("action").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, "/admin/v1/audit?target=a%20b", admin)).Status);

        var valid = await SendAsync(HttpMethod.Post, "/admin/v1/audit/verify", admin);
        Assert.True(valid.Body.GetProperty("valid").GetBoolean(), valid.Raw);

        var sequence = latest.GetProperty("sequence").GetInt64();
        foreach (var sql in new[] { $"UPDATE admin.audit_log SET details = 'x' WHERE sequence = {sequence}", $"DELETE FROM admin.audit_log WHERE sequence = {sequence}", "TRUNCATE admin.audit_log" })
        {
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", sql))).SqlState);
        }

        // Even the owner cannot change it while the triggers are on.
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("admin", $"UPDATE admin.audit_log SET details = 'x' WHERE sequence = {sequence}"));

        // A change made by switching the trigger off is found by the hash chain; the original is put back afterwards.
        var original = await db.ScalarAsync<string>("admin", $"SELECT target_id FROM admin.audit_log WHERE sequence = {sequence}");
        await Tamper($"UPDATE admin.audit_log SET target_id = 'someone-else' WHERE sequence = {sequence}");
        try
        {
            var broken = await SendAsync(HttpMethod.Post, "/admin/v1/audit/verify", admin);
            Assert.False(broken.Body.GetProperty("valid").GetBoolean());
            Assert.Equal(sequence, broken.Body.GetProperty("firstInvalidSequence").GetInt64());
        }
        finally
        {
            await Tamper($"UPDATE admin.audit_log SET target_id = '{original}' WHERE sequence = {sequence}");
        }

        Assert.Equal(2L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM admin.audit_log WHERE action = 'audit.verified' AND sequence > " + sequence));
        Assert.True((await SendAsync(HttpMethod.Post, "/admin/v1/audit/verify", admin)).Body.GetProperty("valid").GetBoolean());
    }

    private Task Tamper(string sql) => db.ExecuteAsync("admin",
        $"ALTER TABLE admin.audit_log DISABLE TRIGGER USER; {sql}; ALTER TABLE admin.audit_log ENABLE TRIGGER USER;");

    private static List<string?> Strings(JsonElement array) => [.. array.EnumerateArray().Select(e => e.GetString())];

    private static Caller User()
    {
        var subject = Guid.CreateVersion7();
        return new Caller(subject, TestTokens.Create(subject, emailVerified: true));
    }

    private static string WantedRequest(string moveIn = "2027-02-01") => JsonSerializer.Serialize(new
    {
        kind = "room_wanted",
        criteria = new { stationIds = NoStations, lineCodes = NoStrings, budget = new { max = 900, basis = "per_room" }, roomTypes = NoStrings, groupSize = 1, moveIn, flexibleDays = 7 },
        lifestyle = new { aboutMe = NightShifts, lookingFor = QuietHome },
        description = new { en = "Quiet nurse looking for a common room." },
        contactChannels = ChatOnly,
    });

    private async Task<(Caller Advertiser, Guid ListingId)> PublishedListingAsync()
    {
        var advertiser = User();
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", advertiser.Token, """{ "advertiserType": "owner" }""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/profile/v1/me/advertiser/declarations", advertiser.Token, """{ "version": 1 }""")).Status);
        return (advertiser, await PublishAsAsync(advertiser));
    }

    private async Task<Guid> PublishAsAsync(Caller advertiser, string description = "Bright common room, shared bathroom, near the station.")
    {
        var created = await SendAsync(HttpMethod.Post, "/listings/v1/drafts", advertiser.Token, $$"""{ "data": {{DraftJson(description: description)}} }""");
        Assert.True(created.Status == HttpStatusCode.Created, created.Raw);
        var published = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{created.Body.GetProperty("id").GetGuid()}/publish", advertiser.Token, """{ "version": 1 }""");
        Assert.True(published.Status == HttpStatusCode.Created, published.Raw);
        return published.Body.GetProperty("listingId").GetGuid();
    }

    /// <summary>A complete draft for a home of its own; <paramref name="photos"/> are quoted IDs.</summary>
    private static string DraftJson(string photos = "", string description = "Bright common room, shared bathroom, near the station.")
    {
        var price = Interlocked.Increment(ref _price);
        return JsonSerializer.Serialize(new
        {
            countryCode = "SG",
            postalCode = "990002",
            unitNumber = $"#13-{price}",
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
                availableFrom = "2027-01-05",
                minLeaseMonths = 6,
            },
            text = new { titleEn = "Common room near the MRT", descriptionEn = description },
            contactChannels = ChatOnly,
            photoIds = JsonSerializer.Deserialize<Guid[]>($"[{photos}]"),
        });
    }

    private async Task<Response> SendAsync(HttpMethod method, string path, string? token, string? json = null)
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
        var body = raw.Length == 0 || !raw.StartsWith('{') ? default : JsonDocument.Parse(raw).RootElement.Clone();
        return new Response(response.StatusCode, body, raw, response.Headers.CacheControl?.ToString() ?? string.Empty);
    }

    private sealed record Response(HttpStatusCode Status, JsonElement Body, string Raw, string CacheControl);

    private sealed record Caller(Guid Subject, string Token);

    /// <summary>Keycloak's admin API as the suspension sees it; it can be made to fail.</summary>
    private sealed class FakeIdentity : IIdentityAccountSwitch, IIdentityProviderAdmin
    {
        public Dictionary<Guid, string> Emails { get; } = [];

        public Task<string?> EmailAsync(Guid userId, CancellationToken cancellationToken)
        {
            Check();
            return Task.FromResult(Emails.GetValueOrDefault(userId));
        }

        public Task<Guid?> FindByEmailAsync(string email, CancellationToken cancellationToken)
        {
            Check();
            return Task.FromResult<Guid?>(Emails.Where(e => string.Equals(e.Value, email, StringComparison.OrdinalIgnoreCase)).Select(e => (Guid?)e.Key).FirstOrDefault());
        }

        public bool Fail { get; set; }

        public List<(Guid UserId, bool Enabled)> Switched { get; } = [];

        public List<Guid> SignedOut { get; } = [];

        /// <summary>Accounts that exist at the identity provider, with their realm roles.</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<Guid, string[]> Roles { get; } = new();

        public Task<IReadOnlyList<string>?> RealmRolesAsync(Guid userId, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<string>?>(Roles.TryGetValue(userId, out var roles) ? roles : null);
        }

        public Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken cancellationToken)
        {
            if (!enabled && Roles.TryGetValue(userId, out var held) && held.Contains("moderator"))
            {
                throw new ShweEain.Profile.Infrastructure.StaffAccountProtectedException("As Keycloak does after limit-account-admin.sh.");
            }

            Check();
            lock (Switched)
            {
                Switched.Add((userId, enabled));
            }

            return Task.CompletedTask;
        }

        public Task SignOutEverywhereAsync(Guid userId, CancellationToken cancellationToken)
        {
            Check();
            lock (SignedOut)
            {
                SignedOut.Add(userId);
            }

            return Task.CompletedTask;
        }

        public Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

        private void Check()
        {
            if (Fail)
            {
                throw new HttpRequestException("Keycloak is unavailable.");
            }
        }
    }

    private sealed class ApiFactory(DatabaseFixture db, TimeProvider clock, FakeIdentity identity, FakeSavedItems saved, FakeStorage storage, Dictionary<string, string?> settings, FakeAiProvider? ai = null, FakeMail? mail = null) : WebApplicationFactory<Program>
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
                ["Admin:ReportWritesPerMinute"] = "60",
                ["Admin:AuditVerifiesPerMinute"] = "60",
                ["KeycloakAdmin:Enabled"] = "false",
                ["Auth:Authority"] = TestTokens.Issuer,
                ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
                ["Retention:Enabled"] = "false",
                ["DataLink:WebBaseUrl"] = "https://web.example.test/",
            }).AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(clock);
                services.Replace(ServiceDescriptor.Singleton<IIdentityAccountSwitch>(identity));
                services.Replace(ServiceDescriptor.Singleton<IIdentityProviderAdmin>(identity));
                services.Replace(ServiceDescriptor.Singleton<ISavedItemsReader>(saved));
                services.Replace(ServiceDescriptor.Singleton<IMediaStorage>(storage));
                services.Replace(ServiceDescriptor.Singleton<ShweEain.Ai.Application.IAiTextProvider>(ai ?? new FakeAiProvider()));
                services.Replace(ServiceDescriptor.Singleton<ShweEain.Core.Api.Mail.IMailSender>(mail ?? new FakeMail()));
                TestTokens.UseTestKeys(services);
            });
        }
    }
}
