using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ShweEain.Core.Api.Mail;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>E-mails to staff about what waits in the portal (K-219), with the real queues and database rights.</summary>
public sealed partial class AdminApiTests
{
    [Fact]
    public async Task Staff_are_told_once_about_each_kind_of_waiting_work() => await WithFeedbackAsync(async () =>
    {
        _settings["StaffNotices:To"] = "staff@example.test";
        _settings["StaffNotices:PortalUrl"] = "https://staff.example.test";
        _clock.Now = new DateTimeOffset(DatabaseFixture.Now.Date.AddDays(1).AddHours(3), TimeSpan.Zero); // 11:00 in Singapore
        await db.ExecuteAsync("admin", "DELETE FROM admin.staff_notice");
        try
        {
            // Other tests leave work in the queues: it is told first and is not new any more.
            var (owner, listingId) = await PublishedListingAsync();
            await LookForStaffAsync();
            Assert.False(await LookForStaffAsync());
            _mail.Sent.Clear();

            _clock.Now = _clock.Now.AddHours(1);
            await HeldRequestAsync(owner);
            await FeedbackAsync("idea", "Show the lift.");
            Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listingId}", User().Token, """{ "reason": "scam" }""")).Status);
            await db.ExecuteAsync("admin", $"UPDATE listing.listing SET state = 'pending_review' WHERE id = '{listingId}'");
            await Task.WhenAll(LookForStaffAsync(), LookForStaffAsync()); // two copies of the server at the same time

            var (to, _, text) = Assert.Single(_mail.Sent);
            Assert.Equal("staff@example.test", to);
            Assert.Matches(@"- \d+ room ads? \(1 new\)\n- \d+ room requests? \(1 new\)\n- \d+ reports? \(1 new, \d+ urgent\)\n", text);
            Assert.Contains("- 1 website message (1 new)\n", text, StringComparison.Ordinal);
            Assert.DoesNotContain("lift", text, StringComparison.Ordinal);

            // The e-mail fails: nothing is noted, and the next look sends it.
            _clock.Now = _clock.Now.AddHours(1);
            await FeedbackAsync("idea", "Show the gym.");
            _mail.Fail = true;
            await Assert.ThrowsAsync<MailUnavailableException>(LookForStaffAsync);
            _mail.Fail = false;
            Assert.True(await LookForStaffAsync());
            Assert.Contains("- 2 website messages (1 new)\n", _mail.Sent[1].Text, StringComparison.Ordinal);
        }
        finally
        {
            await db.ExecuteAsync("admin", "DELETE FROM admin.staff_notice");
        }
    });

    [Fact]
    public async Task Without_an_address_staff_get_nothing()
    {
        Assert.False(await LookForStaffAsync());
        Assert.Empty(_mail.Sent);
    }

    private async Task<bool> LookForStaffAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<StaffNoticeRun>().RunOnceAsync(CancellationToken.None);
    }
}
