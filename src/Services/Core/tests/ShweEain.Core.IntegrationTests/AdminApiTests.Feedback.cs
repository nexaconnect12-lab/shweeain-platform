using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ShweEain.Core.Api.Retention;
using ShweEain.Testing;
using SkiaSharp;

namespace ShweEain.Core.IntegrationTests;

/// <summary>The website's feedback form: anybody writes, only staff read, and everything goes after 180 days.</summary>
public sealed partial class AdminApiTests
{
    private const string FeedbackPath = "/admin/v1/feedback";

    [Fact]
    public async Task Feedback_with_a_screenshot_is_read_by_staff_only_marked_done_and_erased_after_180_days() => await WithFeedbackAsync(async () =>
    {
        var sent = await FeedbackAsync("problem", "The map is empty.\r\nမြေပုံ မပေါ်ပါ။\u200B", "someone@example.test", DraftApiTests.Jpeg(1080, 2400));
        Assert.True(sent.Status == HttpStatusCode.Created, sent.Raw);
        _clock.Now = _clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.Created, (await FeedbackAsync("idea", "Show the lift.")).Status);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, FeedbackPath, null)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, FeedbackPath, User().Token)).Status);
        var support = TestTokens.Admin(Guid.CreateVersion7(), ["support"]);
        var list = (await SendAsync(HttpMethod.Get, FeedbackPath, support)).Body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["problem", "idea"], list.Select(i => i.GetProperty("topic").GetString()));
        Assert.Equal("The map is empty.\nမြေပုံ မပေါ်ပါ။", list[0].GetProperty("text").GetString());
        Assert.Equal("someone@example.test", list[0].GetProperty("email").GetString());
        Assert.False(list[1].GetProperty("hasScreenshot").GetBoolean());
        Assert.Equal(2, (await SendAsync(HttpMethod.Get, "/admin/v1/dashboard", support)).Body.GetProperty("newFeedback").GetInt32());

        // The picture is drawn anew and smaller; members never get it.
        var path = $"{FeedbackPath}/{list[0].GetProperty("id").GetGuid()}";
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, path + "/screenshot", null)).Status);
        using (var client = Factory.CreateClient())
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", support);
            using var response = await client.GetAsync(new Uri(path + "/screenshot", UriKind.Relative));
            Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
            using var picture = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync());
            Assert.Equal((720, 1600), (picture.Width, picture.Height));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{FeedbackPath}/{list[1].GetProperty("id").GetGuid()}/screenshot", support)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, path + "/done", support, "{}")).Status);
        var moderator = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal("done", (await SendAsync(HttpMethod.Post, path + "/done", moderator, "{}")).Body.GetProperty("status").GetString());
        }

        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM admin.audit_log WHERE action = 'feedback.done' AND target_id = '{list[0].GetProperty("id").GetGuid()}'"));
        Assert.Single((await SendAsync(HttpMethod.Get, FeedbackPath, support)).Body.GetProperty("items").EnumerateArray());
        Assert.Single((await SendAsync(HttpMethod.Get, FeedbackPath + "?status=done", support)).Body.GetProperty("items").EnumerateArray());

        // What was written cannot be changed, even by the service.
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", "UPDATE admin.feedback SET text = 'x'"));

        _clock.Now = _clock.Now.AddDays(179);
        await RetainAsync();
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM admin.feedback_screenshot"));
        _clock.Now = _clock.Now.AddDays(2);
        Assert.Equal(2, (await RetainAsync()).Feedback);
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", "SELECT (SELECT count(*) FROM admin.feedback) + (SELECT count(*) FROM admin.feedback_screenshot)"));
    });

    [Fact]
    public async Task Feedback_can_be_deleted_for_good_by_those_who_handle_reports() => await WithFeedbackAsync(async () =>
    {
        Assert.Equal(HttpStatusCode.Created, (await FeedbackAsync("problem", "Please delete this.", "someone@example.test", DraftApiTests.Jpeg(400, 300))).Status);
        Assert.Equal(HttpStatusCode.Created, (await FeedbackAsync("idea", "Keep this.")).Status);
        var id = await db.ScalarAsync<Guid>("admin", "SELECT id FROM admin.feedback WHERE topic = 'problem'");
        var path = $"{FeedbackPath}/{id}/delete";
        foreach (var (token, status) in new[] { (null, HttpStatusCode.Unauthorized), (User().Token, HttpStatusCode.Forbidden), (TestTokens.Admin(Guid.CreateVersion7(), ["support"]), HttpStatusCode.Forbidden) })
        {
            Assert.Equal(status, (await SendAsync(HttpMethod.Post, path, token, "{}")).Status);
        }

        var moderator = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, path, moderator, "{}")).Status);
        Assert.Equal("idea 0", await db.ScalarAsync<string>("admin", "SELECT string_agg(topic, ',') || ' ' || (SELECT count(*) FROM admin.feedback_screenshot) FROM admin.feedback"));
        Assert.Equal((HttpStatusCode.NotFound, "feedback.not_found"), await SendAsync(HttpMethod.Post, path, moderator, "{}") is var again ? (again.Status, again.Body.GetProperty("code").GetString()) : default);

        // Once in the audit log, without anything of what was written.
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM admin.audit_log a WHERE action = 'feedback.deleted' AND target_id = '{id}' AND a::text NOT LIKE '%delete this%' AND a::text NOT LIKE '%someone@%'"));
    });

    [Fact]
    public async Task Feedback_that_is_not_usable_is_refused_and_nothing_is_stored() => await WithFeedbackAsync(async () =>
    {
        _settings["Feedback:PerVisitorPerMinute"] = "60";
        _settings["Feedback:PerVisitorPerDay"] = "60";
        _settings["Feedback:MaxScreenshotBytes"] = "200000";
        Assert.Equal(HttpStatusCode.BadRequest, (await FeedbackAsync("praise", "x")).Status);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await SendAsync(HttpMethod.Post, "/feedback/v1", null, "{}")).Status);
        async Task Refused(string code, HttpStatusCode status, Task<Response> answer)
        {
            var r = await answer;
            Assert.True(r.Status == status, r.Raw);
            Assert.Equal(code, r.Body.GetProperty("code").GetString());
        }

        await Refused("feedback.text_required", HttpStatusCode.UnprocessableEntity, FeedbackAsync("idea", " \r\n "));
        await Refused("feedback.text_too_long", HttpStatusCode.UnprocessableEntity, FeedbackAsync("idea", new string('က', 2001)));
        await Refused("feedback.email_invalid", HttpStatusCode.UnprocessableEntity, FeedbackAsync("idea", "x", "someone at example"));
        await Refused("media.unsupported_image", HttpStatusCode.UnprocessableEntity, FeedbackAsync("idea", "x", null, "<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray()));
        await Refused("feedback.screenshot_too_large", HttpStatusCode.RequestEntityTooLarge, FeedbackAsync("idea", "x", null, new byte[200_001]));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM admin.feedback"));
    });

    [Fact]
    public async Task Feedback_has_limits_for_a_visitor_and_for_everybody() => await WithFeedbackAsync(async () =>
    {
        _settings["Feedback:PerVisitorPerMinute"] = "5";
        _settings["Feedback:PerDay"] = "3";
        _settings["Feedback:ScreenshotsPerDay"] = "1";
        Assert.Equal(HttpStatusCode.Created, (await FeedbackAsync("other", "1", null, DraftApiTests.Jpeg(400, 300))).Status);
        Assert.Equal("feedback.screenshot_limit", (await FeedbackAsync("other", "2", null, DraftApiTests.Jpeg(400, 300))).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Created, (await FeedbackAsync("other", "2")).Status);
        Assert.Equal(HttpStatusCode.Created, (await FeedbackAsync("other", "3")).Status);
        var full = await FeedbackAsync("other", "4");
        Assert.Equal((HttpStatusCode.TooManyRequests, "feedback.daily_limit"), (full.Status, full.Body.GetProperty("code").GetString()));
        Assert.NotEqual("feedback.daily_limit", (await FeedbackAsync("other", "5")) is { Status: HttpStatusCode.TooManyRequests, Body: { ValueKind: System.Text.Json.JsonValueKind.Object } b } && b.TryGetProperty("code", out var c) ? c.GetString() : null);
        Assert.Equal(3L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM admin.feedback"));
    });

    private async Task<RetentionResult> RetainAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<RetentionRun>().RunOnceAsync(CancellationToken.None);
    }

    private async Task<Response> FeedbackAsync(string topic, string text, string? email = null, byte[]? screenshot = null)
    {
        using var form = new MultipartFormDataContent { { new StringContent(topic), "topic" }, { new StringContent(text), "text" }, { new StringContent(email ?? string.Empty), "email" }, { new StringContent("en"), "language" } };
        form.Add(new ByteArrayContent(screenshot ?? []), "screenshot", "screen.png");
        using var client = Factory.CreateClient();
        using var response = await client.PostAsync(new Uri("/feedback/v1", UriKind.Relative), form);
        var raw = await response.Content.ReadAsStringAsync();
        return new Response(response.StatusCode, raw.StartsWith('{') ? System.Text.Json.JsonDocument.Parse(raw).RootElement.Clone() : default, raw, response.Headers.CacheControl?.ToString() ?? string.Empty);
    }

    private async Task WithFeedbackAsync(Func<Task> test)
    {
        await db.ExecuteAsync("admin", "DELETE FROM admin.feedback");
        try
        {
            await test();
        }
        finally
        {
            await db.ExecuteAsync("admin", "DELETE FROM admin.feedback");
        }
    }
}
