using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ShweEain.Ai.Application;
using ShweEain.Core.Api.Retention;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>AI help with a room ad's text (FR-AI-01, FR-AI-02, ADR-0027): what is sent, the limits, the settings and the records.</summary>
public sealed partial class AdminApiTests
{
    private const string AiPath = "/ai/v1/listing-text";
    private const string AiSettingsPath = "/admin/v1/settings/ai";

    private const string RoomAnswers = """
        "postalCode": "990002", "unitNumber": "05-123",
        "property": { "propertyType": "hdb", "flatType": "four_room", "ownerStaying": "unknown" },
        "rooms": [ { "roomType": "common", "bathroomType": "shared", "bedType": "queen", "furnishing": "full", "maxOccupancy": 2 } ],
        "offer": { "arrangement": "whole_room", "roomIndexes": [0], "priceAmount": 1200, "priceBasis": "per_room", "deposit": { "status": "unknown" }, "cooking": "light", "availableFrom": "2027-01-15" },
        "contactChannels": [ "in_app_chat", "phone" ]
        """;

    private static readonly string[] NeverSent = ["990002", "05-123", "phone", "chat", "own words", "nknown", "Deposit", "owner lives"];
    private static readonly string[] AiSettingsRewrites = ["UPDATE admin.ai_settings SET monthly_budget_usd = 100", "DELETE FROM admin.ai_settings"];

    private static readonly string[] InvalidAiRequests =
    [
        """{ "task": "translate", "data": {} }""", """{ "task": "write", "target": "my", "data": {} }""", """{ "task": "poem", "data": {} }""",
        """{ "task": "write", "data": { "nope": 1 } }""", """{ "task": "write", "data": {}, "prompt": "x" }""", "[]",
    ];

    [Fact]
    public async Task Ai_help_is_off_without_a_key_and_needs_a_member()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/ai/v1/status", null)).Status);
        var me = User();
        var status = await SendAsync(HttpMethod.Get, "/ai/v1/status", me.Token);
        Assert.False(status.Body.GetProperty("available").GetBoolean());
        await ProblemAsync(HttpStatusCode.ServiceUnavailable, "ai.unavailable", me, "write");
        Assert.Empty(_ai.Prompts);
    }

    [Fact]
    public async Task Writing_sends_the_answers_but_no_address_contact_or_unknowns_and_stores_no_text() => await WithAiAsync(async () =>
    {
        var me = User();
        var result = await SendAsync(HttpMethod.Post, AiPath, me.Token, $$"""{ "task": "write", "data": { {{RoomAnswers}}, "text": { "titleEn": "my own words" } } }""");
        Assert.True(result.Status == HttpStatusCode.OK, result.Raw);
        Assert.Equal("no-store", result.CacheControl);
        Assert.Equal("Room for rent", result.Body.GetProperty("titleEn").GetString());
        Assert.Equal(4, result.Body.GetProperty("remainingToday").GetInt32());

        var sent = Assert.Single(_ai.Prompts).User;
        Assert.Contains("- Rent: S$1200 per room per month", sent, StringComparison.Ordinal);
        Assert.Contains("- Room: common room, shared bathroom, queen bed, fully furnished, for at most 2 person(s)", sent, StringComparison.Ordinal);
        Assert.Contains("- Nearest MRT or LRT station: ", sent, StringComparison.Ordinal);
        foreach (var absent in NeverSent.Append(me.Subject.ToString()))
        {
            Assert.DoesNotContain(absent, sent, StringComparison.OrdinalIgnoreCase);
        }

        var street = await db.ScalarAsync<string>("admin", "SELECT street FROM location.postal_lookup WHERE postal_code = '990002'");
        Assert.DoesNotContain(street, sent, StringComparison.OrdinalIgnoreCase);

        // 2000 input and 1000 output tokens at US$4 and US$20 a million.
        Assert.Equal("write|completed|28000|2000|1000", await db.ScalarAsync<string>("admin",
            $"SELECT concat_ws('|', task, status, cost_micros, input_tokens, output_tokens) FROM ai.request WHERE user_id = '{me.Subject}'"));
    });

    [Theory]
    [InlineData("Call 9123 4567", "ai.contact_details")]
    [InlineData("Room at Blk 123, near the station", "ai.contact_details")]
    [InlineData("Postal code 990002", "ai.contact_details")]
    [InlineData("Ask for Thiri Test", "ai.contact_details")]
    [InlineData("", "ai.text_missing")]
    public async Task Own_text_with_personal_details_is_never_sent(string text, string code) => await WithAiAsync(async () =>
    {
        var me = User();
        await SendAsync(HttpMethod.Patch, "/profile/v1/me", me.Token, """{ "displayName": "Thiri Test" }""");
        await ProblemAsync(HttpStatusCode.UnprocessableEntity, code, me, "improve", text);
        Assert.Empty(_ai.Prompts);
    });

    [Fact]
    public async Task Own_text_with_the_street_of_the_ad_is_never_sent() => await WithAiAsync(async () =>
    {
        var street = await db.ScalarAsync<string>("admin", "SELECT street FROM location.postal_lookup WHERE postal_code = '990002'");
        await ProblemAsync(HttpStatusCode.UnprocessableEntity, "ai.contact_details", User(), "improve", $"Nice room in {street.ToUpperInvariant()}.");
        Assert.Empty(_ai.Prompts);
    });

    [Fact]
    public async Task A_translation_needs_its_language_and_unknown_fields_are_refused() => await WithAiAsync(async () =>
    {
        var me = User();
        foreach (var body in InvalidAiRequests)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, AiPath, me.Token, body)).Status);
        }

        var translated = await SendAsync(HttpMethod.Post, AiPath, me.Token, """{ "task": "translate", "target": "my", "data": { "text": { "titleEn": "Room" } } }""");
        Assert.Equal("အခန်းငှားရန်", translated.Body.GetProperty("titleMy").GetString());
        Assert.Equal(JsonValueKind.Null, translated.Body.GetProperty("titleEn").ValueKind);
    });

    [Fact]
    public async Task An_answer_with_an_invented_price_is_paid_for_but_not_shown() => await WithAiAsync(async () =>
    {
        _ai.English = "Only S$700 a month";
        var me = User();
        await ProblemAsync(HttpStatusCode.BadGateway, "ai.answer_unusable", me, "write");
        Assert.Equal("rejected|28000", await db.ScalarAsync<string>("admin", $"SELECT status || '|' || cost_micros FROM ai.request WHERE user_id = '{me.Subject}'"));
    });

    [Fact]
    public async Task Only_calls_that_cost_nothing_do_not_count() => await WithAiAsync(async () =>
    {
        var me = User();
        _ai.Failure = new AiProviderException("overloaded", mayBeCharged: false);
        await ProblemAsync(HttpStatusCode.BadGateway, "ai.no_answer", me, "write");
        Assert.Equal(5, (await SendAsync(HttpMethod.Get, "/ai/v1/status", me.Token)).Body.GetProperty("remainingToday").GetInt32());

        _ai.Failure = new AiProviderException("timeout", mayBeCharged: true);
        await ProblemAsync(HttpStatusCode.BadGateway, "ai.no_answer", me, "write");
        Assert.Equal(4, (await SendAsync(HttpMethod.Get, "/ai/v1/status", me.Token)).Body.GetProperty("remainingToday").GetInt32());
        Assert.True(await db.ScalarAsync<long>("admin", $"SELECT cost_micros FROM ai.request WHERE user_id = '{me.Subject}' AND status = 'unanswered'") > 160_000);
    });

    [Fact]
    public async Task Parallel_requests_cannot_pass_the_daily_limit_and_the_next_day_starts_anew() => await WithAiAsync(async () =>
    {
        _settings["Ai:RequestsPerMinute"] = "100";
        _settings["Ai:MaxConcurrent"] = "20";
        var me = User();
        var results = await Task.WhenAll(Enumerable.Range(0, 9).Select(_ => SendAsync(HttpMethod.Post, AiPath, me.Token, $$"""{ "task": "write", "data": { {{RoomAnswers}} } }""")));
        Assert.Equal(5, results.Count(r => r.Status == HttpStatusCode.OK));
        Assert.All(results.Where(r => r.Status != HttpStatusCode.OK), r => Assert.Equal((HttpStatusCode.TooManyRequests, "ai.daily_limit"), (r.Status, r.Body.GetProperty("code").GetString())));

        _clock.Now = _clock.Now.AddDays(1);
        Assert.Equal(5, (await SendAsync(HttpMethod.Get, "/ai/v1/status", me.Token)).Body.GetProperty("remainingToday").GetInt32());
    });

    [Fact]
    public async Task The_budget_holds_for_everybody_together_and_starts_anew_with_the_month() => await WithAiAsync(async () =>
    {
        // US$4.90 spent: one request more could pass US$5.
        await db.ExecuteAsync("admin", $"INSERT INTO ai.request (id, task, model, status, cost_micros, started_at, finished_at) VALUES ('{Guid.CreateVersion7()}', 'write', 'm', 'completed', 4900000, '{_clock.Now:O}', now())");
        var me = User();
        Assert.False((await SendAsync(HttpMethod.Get, "/ai/v1/status", me.Token)).Body.GetProperty("available").GetBoolean());
        await ProblemAsync(HttpStatusCode.ServiceUnavailable, "ai.budget_used", me, "write");
        Assert.Empty(_ai.Prompts);

        // 31 December 16:00 UTC is 1 January in Singapore.
        _clock.Now = new DateTimeOffset(2026, 12, 31, 16, 0, 0, TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, AiPath, me.Token, $$"""{ "task": "write", "data": { {{RoomAnswers}} } }""")).Status);
    });

    [Fact]
    public async Task Administrators_change_the_ai_settings_and_see_the_months_cost() => await WithAiAsync(async () =>
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, AiSettingsPath, TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]))).Status);
        var me = User();
        await SendAsync(HttpMethod.Post, AiPath, me.Token, $$"""{ "task": "write", "data": { {{RoomAnswers}} } }""");

        var current = (await SendAsync(HttpMethod.Get, AiSettingsPath, Admin)).Body;
        Assert.Equal((0, true, 5, 5), (current.GetProperty("revision").GetInt64(), current.GetProperty("enabled").GetBoolean(), current.GetProperty("monthlyBudgetUsd").GetInt32(), current.GetProperty("requestsPerDay").GetInt32()));
        Assert.Equal((1, 0.03m), (current.GetProperty("thisMonth").GetProperty("requests").GetInt32(), current.GetProperty("thisMonth").GetProperty("costUsd").GetDecimal()));
        Assert.True(current.GetProperty("service").GetProperty("configured").GetBoolean());

        foreach (var (body, status) in new[] {
            ("""{ "revision": 0, "enabled": true, "monthlyBudgetUsd": 101, "requestsPerDay": 5 }""", HttpStatusCode.UnprocessableEntity),
            ("""{ "revision": 0, "enabled": true, "monthlyBudgetUsd": 5, "requestsPerDay": 0 }""", HttpStatusCode.UnprocessableEntity),
            ("""{ "revision": 0, "enabled": true, "monthlyBudgetUsd": 5 }""", HttpStatusCode.BadRequest),
            ("""{ "revision": 7, "enabled": true, "monthlyBudgetUsd": 6, "requestsPerDay": 5 }""", HttpStatusCode.Conflict) })
        {
            Assert.Equal(status, (await SendAsync(HttpMethod.Post, AiSettingsPath, Admin, body)).Status);
        }

        var saved = await SendAsync(HttpMethod.Post, AiSettingsPath, Admin, """{ "revision": 0, "enabled": false, "monthlyBudgetUsd": 8, "requestsPerDay": 5 }""");
        Assert.Equal("AI help: on → off; monthly budget in US$: 5 → 8", saved.Body.GetProperty("summary").GetString());
        await ProblemAsync(HttpStatusCode.ServiceUnavailable, "ai.unavailable", me, "write");
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM admin.audit_log WHERE action = 'settings.ai_changed'"));
        foreach (var sql in AiSettingsRewrites)
        {
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", sql))).SqlState);
        }
    });

    [Fact]
    public async Task Deleting_an_account_keeps_the_cost_without_the_person_and_old_records_are_erased() => await WithAiAsync(async () =>
    {
        var me = User();
        await SendAsync(HttpMethod.Get, "/profile/v1/me", me.Token);
        await SendAsync(HttpMethod.Post, AiPath, me.Token, $$"""{ "task": "write", "data": { {{RoomAnswers}} } }""");
        using (var zip = await ExportAsync(me.Token))
        {
            using var data = JsonDocument.Parse(Bytes(zip, "data.json"));
            Assert.Equal("write", Assert.Single(data.RootElement.GetProperty("aiRequests").EnumerateArray()).GetProperty("task").GetString());
        }

        await DeleteAccountAsync(me);
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM ai.request WHERE user_id = '{me.Subject}'"));
        Assert.Equal(28000L, await db.ScalarAsync<long>("admin", "SELECT sum(cost_micros)::bigint FROM ai.request"));

        _clock.Now = _clock.Now.AddDays(91);
        await using var scope = Factory.Services.CreateAsyncScope();
        Assert.Equal(1, (await scope.ServiceProvider.GetRequiredService<RetentionRun>().RunOnceAsync(CancellationToken.None)).AiRequests);
    });

    /// <summary>With a stand-in provider and empty records; the database is shared by all test classes.</summary>
    private async Task WithAiAsync(Func<Task> test)
    {
        _ai.IsConfigured = true;
        await db.ExecuteAsync("admin", "DELETE FROM ai.request; DELETE FROM admin.ai_settings");
        try
        {
            await test();
        }
        finally
        {
            await db.ExecuteAsync("admin", "DELETE FROM ai.request; DELETE FROM admin.ai_settings");
        }
    }

    private async Task ProblemAsync(HttpStatusCode status, string code, Caller me, string task, string? text = null)
    {
        var data = $"{{ {RoomAnswers}{(text is null ? string.Empty : $", \"text\": {{ \"descriptionEn\": {JsonSerializer.Serialize(text)} }}")} }}";
        var response = await SendAsync(HttpMethod.Post, AiPath, me.Token, $$"""{ "task": "{{task}}", "data": {{data}} }""");
        Assert.True(response.Status == status, response.Raw);
        Assert.Equal(code, response.Body.GetProperty("code").GetString());
    }

    /// <summary>Stand-in for the provider: off unless a test turns it on.</summary>
    private sealed class FakeAiProvider : IAiTextProvider
    {
        public bool IsConfigured { get; set; }

        public ConcurrentBag<AiPrompt> Prompts { get; } = [];

        public string English { get; set; } = "Room for rent";

        public Exception? Failure { get; set; }

        public Task<AiReply> GenerateAsync(AiPrompt prompt, CancellationToken cancellationToken)
        {
            Prompts.Add(prompt);
            return Failure is not null ? throw Failure : Task.FromResult(new AiReply(prompt.Fields.ToDictionary(f => f, f => f.EndsWith("My", StringComparison.Ordinal) ? "အခန်းငှားရန်" : English), 2000, 1000));
        }
    }
}
