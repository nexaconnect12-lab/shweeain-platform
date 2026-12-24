using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ShweEain.Admin.Application;
using ShweEain.Core.Api.Retention;
using ShweEain.Listing.Application;
using ShweEain.Profile.Application;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>Retention, erasure on account deletion and returning suspended people (Phase 21, ADR-0019), through the real host.</summary>
public sealed partial class AdminApiTests
{
    [Fact]
    public async Task Deleting_an_account_erases_its_ads_but_keeps_reported_ones_until_their_case_is_erased()
    {
        var (advertiser, reported) = await PublishedListingAsync();
        var plain = await PublishAsAsync(advertiser);
        var request = await PostRequestAsync(advertiser);
        var reportedRequest = await PostRequestAsync(advertiser);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{reported}", User().Token, """{ "reason": "scam" }""")).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/wanted/{reportedRequest}", User().Token, """{ "reason": "scam" }""")).Status);
        var (evidence, unused) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await db.ExecuteAsync("admin", $"UPDATE listing.listing SET photo_ids = ARRAY['{evidence}']::uuid[] WHERE id = '{reported}'; UPDATE listing.listing SET photo_ids = ARRAY['{unused}']::uuid[] WHERE id = '{plain}'");

        await DeleteAccountAsync(advertiser);

        Assert.Equal(0L, await CountAsync("listing.listing", $"id = '{plain}'"));
        Assert.Equal(0L, await CountAsync("listing.listing_history", $"listing_id = '{plain}'"));
        Assert.Equal(0L, await CountAsync("listing.listing_publication", $"listing_id = '{plain}'"));
        Assert.Equal(0L, await CountAsync("listing.rental_offer", $"listing_id = '{plain}'"));
        Assert.Equal(1L, await CountAsync("listing.property", $"advertiser_id = '{advertiser.Subject}'")); // the reported one's
        Assert.Equal(0L, await CountAsync("wanted.wanted_ad", $"id = '{request}'"));

        // The reported ads stay as evidence, closed, with their photos and without the unit number.
        Assert.Equal("archived", await db.ScalarAsync<string>("admin", $"SELECT state FROM listing.listing WHERE id = '{reported}'"));
        Assert.Equal(1L, await CountAsync("listing.property", $"advertiser_id = '{advertiser.Subject}' AND unit_number_enc IS NULL"));
        Assert.Equal(1L, await CountAsync("wanted.wanted_ad", $"id = '{reportedRequest}' AND deleted_at IS NOT NULL AND state = 'archived'"));
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            Assert.Equal([evidence], await scope.ServiceProvider.GetRequiredService<ListingService>().PhotosInUseAsync([evidence, unused], CancellationToken.None));
        }

        // Even long after, an open case holds them.
        await db.ExecuteAsync("admin", $"UPDATE listing.listing SET updated_at = '2024-01-01' WHERE id = '{reported}'; UPDATE wanted.wanted_ad SET updated_at = '2024-01-01' WHERE id = '{reportedRequest}'");
        await RunRetentionAsync();
        Assert.Equal(1L, await CountAsync("listing.listing", $"id = '{reported}'"));
        Assert.Equal(1L, await CountAsync("wanted.wanted_ad", $"id = '{reportedRequest}'"));

        await db.ExecuteAsync("admin", $"UPDATE wanted.wanted_ad SET updated_at = '2026-12-16' WHERE id = '{reportedRequest}'"); // recent: erased because the owner is gone

        // The cases close and pass their two years: cases and ads go in one run.
        await db.ExecuteAsync("admin", $"UPDATE admin.report_case SET status = 'dismissed', closed_at = '2024-02-01', closed_by = '{Guid.CreateVersion7()}' WHERE subject_id IN ('{reported}', '{reportedRequest}')");
        var result = await RunRetentionAsync();
        Assert.True(result is { Cases: >= 2, Listings: >= 1, Requests: >= 1 });
        Assert.Equal(0L, await CountAsync("admin.report_case", $"subject_id IN ('{reported}', '{reportedRequest}')"));
        Assert.Equal(0L, await CountAsync("admin.user_report", $"subject_id IN ('{reported}', '{reportedRequest}')"));
        Assert.Equal(0L, await CountAsync("listing.listing", $"advertiser_id = '{advertiser.Subject}'"));
        Assert.Equal(0L, await CountAsync("listing.property", $"advertiser_id = '{advertiser.Subject}'"));
        Assert.Equal(0L, await CountAsync("wanted.wanted_ad", $"owner_id = '{advertiser.Subject}'"));
        Assert.True(await CountAsync("admin.audit_log", "action = 'retention.records_erased' AND target_id = 'cases' AND actor_roles = 'system'") >= 1);
    }

    [Fact]
    public async Task Ended_ads_of_active_people_are_erased_after_their_period_and_live_ones_never()
    {
        var (advertiser, live) = await PublishedListingAsync();
        var ids = new Dictionary<string, Guid>();
        foreach (var name in new[] { "deletedOld", "deletedRecent", "expiredOld", "expiredRecent" })
        {
            ids[name] = await PublishAsAsync(advertiser);
        }

        // Clock of the host: 17 December 2026. Deleted ads go after 90 days, ended ones after 365.
        await db.ExecuteAsync("admin", $"""
            UPDATE listing.listing SET state = 'archived', deleted_at = '2026-09-01', updated_at = '2026-09-01' WHERE id = '{ids["deletedOld"]}';
            UPDATE listing.listing SET state = 'archived', deleted_at = '2026-10-15', updated_at = '2026-10-15' WHERE id = '{ids["deletedRecent"]}';
            UPDATE listing.listing SET state = 'expired', updated_at = '2025-12-01' WHERE id = '{ids["expiredOld"]}';
            UPDATE listing.listing SET state = 'expired', updated_at = '2026-01-15' WHERE id = '{ids["expiredRecent"]}';
            UPDATE listing.listing SET updated_at = '2024-01-01' WHERE id = '{live}';
            """);
        var (oldRequest, liveRequest) = (await PostRequestAsync(advertiser), await PostRequestAsync(advertiser));
        await db.ExecuteAsync("admin", $"UPDATE wanted.wanted_ad SET state = 'expired', updated_at = '2025-12-01' WHERE id = '{oldRequest}'; UPDATE wanted.wanted_ad SET updated_at = '2024-01-01' WHERE id = '{liveRequest}'");

        await RunRetentionAsync(batchSize: 1); // one per page, so the paging is exercised too

        var left = await db.ScalarAsync<string>("admin", $"SELECT string_agg(id::text, ',' ORDER BY id) FROM listing.listing WHERE advertiser_id = '{advertiser.Subject}'");
        Assert.Equal(new[] { live, ids["deletedRecent"], ids["expiredRecent"] }.Select(i => i.ToString()).Order(StringComparer.Ordinal), left.Split(',').Order(StringComparer.Ordinal));
        Assert.Equal(0L, await CountAsync("wanted.wanted_ad", $"id = '{oldRequest}'"));
        Assert.Equal(1L, await CountAsync("wanted.wanted_ad", $"id = '{liveRequest}'"));

        // The runtime role still cannot touch the history itself, and the function refuses a live listing.
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", $"DELETE FROM listing.listing_history WHERE listing_id = '{live}'"))).SqlState);
        Assert.Equal(0, await db.ScalarAsync<int>("shweeain_core", $"SELECT listing.erase_ended_listings(ARRAY['{live}']::uuid[], 'infinity')"));
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_search", $"SELECT listing.erase_ended_listings(ARRAY['{live}']::uuid[], 'infinity')"))).SqlState);
    }

    [Fact]
    public async Task Idle_conversations_reveals_and_the_evidence_of_old_cases_are_erased()
    {
        var (_, listingId) = await PublishedListingAsync();
        var (quiet, active) = (User(), User());
        var idle = await StartConversationAsync(quiet, listingId);
        var recent = await StartConversationAsync(active, listingId);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/messaging/v1/conversations/{idle}/report", quiet.Token, """{ "reason": "scam" }""")).Status);
        await IngestReportAsync(idle);

        await db.ExecuteAsync("admin", $"""
            UPDATE messaging.conversation SET created_at = '2025-11-01', last_message_at = '2025-12-01' WHERE id = '{idle}';
            INSERT INTO messaging.contact_reveal (user_id, listing_id, advertiser_id, revealed_at) VALUES ('{quiet.Subject}', '{listingId}', '{Guid.CreateVersion7()}', '2025-12-01'), ('{active.Subject}', '{listingId}', '{Guid.CreateVersion7()}', '2026-12-01');
            """);
        await RunRetentionAsync(batchSize: 1);
        Assert.Equal(0L, await CountAsync("messaging.conversation", $"id = '{idle}'"));
        Assert.Equal(0L, await CountAsync("messaging.message", $"conversation_id = '{idle}'"));
        Assert.Equal(1L, await CountAsync("messaging.conversation", $"id = '{recent}'"));
        Assert.Equal(0L, await CountAsync("messaging.contact_reveal", $"user_id = '{quiet.Subject}'"));
        Assert.Equal(1L, await CountAsync("messaging.contact_reveal", $"user_id = '{active.Subject}'"));
        Assert.Equal(1L, await CountAsync("messaging.report", $"conversation_id = '{idle}'")); // evidence stays with its case

        // Less than a year after closing, the database refuses whatever the caller asks for.
        await db.ExecuteAsync("admin", $"UPDATE admin.report_case SET status = 'dismissed', closed_at = now() - interval '300 days', closed_by = '{Guid.CreateVersion7()}' WHERE subject_id = '{idle}'");
        Assert.Equal(0, await db.ScalarAsync<int>("shweeain_core", $"SELECT admin.erase_closed_cases(ARRAY(SELECT id FROM admin.report_case WHERE subject_id = '{idle}'), 'infinity')"));
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", $"DELETE FROM admin.report_case WHERE subject_id = '{idle}'"))).SqlState);

        await db.ExecuteAsync("admin", $"UPDATE admin.report_case SET closed_at = '2024-06-01' WHERE subject_id = '{idle}'");
        await RunRetentionAsync();
        Assert.Equal(0L, await CountAsync("messaging.report", $"conversation_id = '{idle}'"));
        Assert.Equal(0L, await CountAsync("admin.report_case", $"subject_id = '{idle}'"));
    }

    [Fact]
    public async Task A_chat_report_keeps_the_ad_it_was_about_and_the_evidence_when_both_people_leave()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var tenant = User();
        var conversation = await StartConversationAsync(tenant, listingId);
        var reply = await SendAsync(HttpMethod.Post, $"/messaging/v1/conversations/{conversation}/messages", advertiser.Token, """{ "body": "Pay a deposit to my bank first." }""");
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/messaging/v1/conversations/{conversation}/report", tenant.Token,
            JsonSerializer.Serialize(new { reason = "scam", messageId = reply.Body.GetProperty("message").GetProperty("id").GetGuid() }))).Status);
        await IngestReportAsync(conversation);

        await DeleteAccountAsync(advertiser);
        await DeleteAccountAsync(tenant);
        Assert.Equal(1L, await CountAsync("listing.listing", $"id = '{listingId}'"));

        var moderator = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        var caseId = await db.ScalarAsync<Guid>("admin", $"SELECT id FROM admin.report_case WHERE subject_id = '{conversation}'");
        var report = Assert.Single((await SendAsync(HttpMethod.Get, $"/admin/v1/reports/{caseId}", moderator)).Body.GetProperty("reports").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, report.GetProperty("reporterId").ValueKind);
        Assert.Equal("Pay a deposit to my bank first.", report.GetProperty("evidence").GetProperty("evidence").GetString());
        Assert.Equal(listingId, report.GetProperty("evidence").GetProperty("subjectId").GetGuid());
        Assert.Equal(0L, await CountAsync("messaging.report", $"reporter_id = '{tenant.Subject}'"));

        await db.ExecuteAsync("admin", $"UPDATE admin.report_case SET status = 'dismissed', closed_at = '2024-02-01', closed_by = '{Guid.CreateVersion7()}' WHERE id = '{caseId}'");
        // The ad only just closed, but its owner is gone: it goes with the case, without another year of waiting.
        await RunRetentionAsync();
        Assert.Equal(0L, await CountAsync("listing.listing", $"id = '{listingId}'"));
        Assert.Equal(0L, await CountAsync("messaging.report", $"conversation_id = '{conversation}'"));
    }

    [Fact]
    public async Task Someone_who_deletes_a_suspended_account_is_suspended_again_with_the_same_address_until_staff_lift_it()
    {
        UseBlockedIdentityKey();
        const string address = "returning.person@example.test";
        var first = User();
        Register(first, address);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", first.Token, WantedRequest())).Status);
        Assert.Equal(1L, await CountAsync("admin.screened_account", $"user_id = '{first.Subject}'"));
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, "/profile/v1/me/deletion", first.Token)).Status);
        var admin = TestTokens.Admin(Guid.CreateVersion7(), ["admin"]);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{first.Subject}/suspend", admin, """{ "reason": "scam" }""")).Status);
        await FinishDeletionAsync(first);

        // Only a code of the address is kept, never the address.
        var hash = await db.ScalarAsync<string>("admin", "SELECT email_hash::text FROM admin.blocked_identity ORDER BY created_at DESC LIMIT 1");
        Assert.Matches("^[0-9a-f]{64}$", hash);
        Assert.NotEqual(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(address))), hash);
        Assert.Equal(0L, await CountAsync("admin.screened_account", $"user_id = '{first.Subject}'"));
        Assert.Equal(1L, await CountAsync("admin.suspension", $"user_id = '{first.Subject}' AND account_deleted_at IS NOT NULL"));

        // Someone else is not affected; the same address (whatever its case) is stopped at the first change.
        var other = User();
        Register(other, "someone.else@example.test");
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", other.Token, WantedRequest())).Status);
        var second = User();
        Register(second, " Returning.Person@Example.test");
        Assert.NotEqual(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", second.Token, WantedRequest())).Status);
        Assert.Contains((second.Subject, false), _identity.Switched);
        Assert.Equal("scam|00000000-0000-0000-0000-000000000001", await db.ScalarAsync<string>("admin", $"SELECT reason || '|' || suspended_by FROM admin.suspension WHERE user_id = '{second.Subject}'"));
        Assert.Equal(1L, await CountAsync("admin.audit_log", $"action = 'account.suspended' AND target_id = '{second.Subject}' AND actor_roles = 'system'"));

        // Staff lift it: the address is free again, also for a later account.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{second.Subject}/unsuspend", admin, "{}")).Status);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", second.Token, WantedRequest())).Status);
        Assert.Equal(0L, await CountAsync("admin.blocked_identity", $"email_hash = '{hash}'"));
    }

    [Fact]
    public async Task Staff_with_a_blocked_address_are_not_suspended_and_a_failed_step_does_not_stop_the_others()
    {
        UseBlockedIdentityKey();
        var staff = User();
        Register(staff, "staff.member@example.test");
        _identity.Roles[staff.Subject] = ["user", "moderator"];
        var hash = Factory.Services.GetRequiredService<BlockedIdentityOptions>().HashOf("staff.member@example.test");
        await db.ExecuteAsync("admin", $"INSERT INTO admin.blocked_identity (email_hash, reason, created_at, expires_at) VALUES ('{hash}', 'scam', '2026-12-01', '2028-12-01')");
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", staff.Token, WantedRequest())).Status);
        Assert.Equal(0L, await CountAsync("admin.suspension", $"user_id = '{staff.Subject}'"));

        // The listing step fails (no permission); the room request after it is erased all the same.
        var request = await PostRequestAsync(User());
        var (_, listingId) = await PublishedListingAsync();
        await db.ExecuteAsync("admin", $"UPDATE wanted.wanted_ad SET state = 'expired', updated_at = '2025-12-01' WHERE id = '{request}'; UPDATE listing.listing SET state = 'expired', updated_at = '2025-12-01' WHERE id = '{listingId}'; REVOKE EXECUTE ON FUNCTION listing.erase_ended_listings(uuid[], timestamptz) FROM shweeain_core");
        try
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<RetentionRun>().RunOnceAsync(CancellationToken.None);
            Assert.Single(result.Failures);
        }
        finally
        {
            await db.ExecuteAsync("admin", "GRANT EXECUTE ON FUNCTION listing.erase_ended_listings(uuid[], timestamptz) TO shweeain_core");
        }

        Assert.Equal(0L, await CountAsync("wanted.wanted_ad", $"id = '{request}'"));
        Assert.Equal(1L, await CountAsync("listing.listing", $"id = '{listingId}'"));
        await RunRetentionAsync();
        Assert.Equal(0L, await CountAsync("listing.listing", $"id = '{listingId}'"));
    }

    [Fact]
    public async Task An_expired_block_no_longer_matches_and_old_suspensions_are_erased()
    {
        UseBlockedIdentityKey();
        var options = Factory.Services.GetRequiredService<BlockedIdentityOptions>();
        var hash = options.HashOf("expired.block@example.test");
        var (old, recent) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await db.ExecuteAsync("admin", $"""
            INSERT INTO admin.blocked_identity (email_hash, reason, created_at, expires_at) VALUES ('{hash}', 'scam', '2024-12-01', '2026-12-01');
            INSERT INTO admin.suspension (id, user_id, reason, suspended_by, suspended_at, account_deleted_at) VALUES
              ('{Guid.CreateVersion7()}', '{old}', 'scam', '{old}', '2024-01-01', '2024-02-01'), ('{Guid.CreateVersion7()}', '{recent}', 'scam', '{old}', '2024-01-01', '2026-02-01');
            """);
        var person = User();
        Register(person, "expired.block@example.test");
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", person.Token, WantedRequest())).Status);

        await RunRetentionAsync();
        Assert.Equal(0L, await CountAsync("admin.blocked_identity", $"email_hash = '{hash}'"));
        Assert.Equal(0L, await CountAsync("admin.suspension", $"user_id = '{old}'"));
        Assert.Equal(1L, await CountAsync("admin.suspension", $"user_id = '{recent}'"));
    }

    [Fact]
    public async Task While_an_account_cannot_be_checked_it_can_read_but_not_change_anything()
    {
        UseBlockedIdentityKey();
        var person = User();
        Register(person, "unchecked@example.test");
        _identity.Fail = true;
        var refused = await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", person.Token, WantedRequest());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Equal("account.check_unavailable", refused.Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/profile/v1/me", person.Token)).Status);

        // The failure is remembered for a few seconds, so repeated requests do not load Keycloak.
        _identity.Fail = false;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", person.Token, WantedRequest())).Status);
        Factory.Services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>().Remove((typeof(ShweEain.Core.Api.Admin.AccountScreeningMiddleware), person.Subject));
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", person.Token, WantedRequest())).Status);
        _identity.Fail = true; // checked once: Keycloak is not asked again
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", person.Token, WantedRequest())).Status);
    }

    private void UseBlockedIdentityKey() => _settings["BlockedIdentity:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private void Register(Caller person, string email)
    {
        _identity.Roles[person.Subject] = ["user"];
        _identity.Emails[person.Subject] = email;
    }

    private Task<long> CountAsync(string table, string where) => db.ScalarAsync<long>("admin", $"SELECT count(*) FROM {table} WHERE {where}");

    private async Task<Guid> PostRequestAsync(Caller owner)
    {
        var posted = await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", owner.Token, WantedRequest());
        Assert.True(posted.Status == HttpStatusCode.Created, posted.Raw);
        return posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
    }

    private async Task IngestReportAsync(Guid conversationId)
    {
        var payload = await db.ScalarAsync<string>("admin", $"SELECT payload::text FROM messaging.outbox WHERE event_type = 'messaging.report_filed' AND payload->'data'->>'conversationId' = '{conversationId}'");
        await using var scope = Factory.Services.CreateAsyncScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<AdminService>().IngestMessageReportAsync(AdminEvents.Parse(Encoding.UTF8.GetBytes(payload))!, CancellationToken.None));
    }

    private async Task<Guid> StartConversationAsync(Caller tenant, Guid listingId)
    {
        var started = await SendAsync(HttpMethod.Post, "/messaging/v1/conversations", tenant.Token, JsonSerializer.Serialize(new { subjectKind = "listing", subjectId = listingId, body = "Hi, is it available?" }));
        Assert.True(started.Status == HttpStatusCode.Created, started.Raw);
        return started.Body.GetProperty("conversation").GetProperty("id").GetGuid();
    }

    private async Task DeleteAccountAsync(Caller person)
    {
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, "/profile/v1/me/deletion", person.Token)).Status);
        await FinishDeletionAsync(person);
    }

    private async Task FinishDeletionAsync(Caller person)
    {
        // Asked for more than 30 days ago, so an open urgent report no longer delays it (AdminApiTests.Export covers the delay).
        await db.ExecuteAsync("admin", $"UPDATE profile.user_profile SET deletion_requested_at = '2026-11-01', deletion_scheduled_for = '2026-12-01' WHERE user_id = '{person.Subject}'");
        await using var scope = Factory.Services.CreateAsyncScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<AccountDeletionService>().DeleteAsync(person.Subject, CancellationToken.None));
    }

    private async Task<RetentionResult> RunRetentionAsync(int batchSize = 200)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<RetentionOptions>>().Value.BatchSize = batchSize;
        var result = await scope.ServiceProvider.GetRequiredService<RetentionRun>().RunOnceAsync(CancellationToken.None);
        Assert.Empty(result.Failures);
        return result;
    }
}
