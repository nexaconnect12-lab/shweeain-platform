using System.ComponentModel.DataAnnotations;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Tests;

/// <summary>When staff are told by e-mail what waits in the portal (K-219).</summary>
public sealed class StaffNoticeTests
{
    private static readonly WaitingItem Ad = new(WaitingKind.Listing, Guid.CreateVersion7());
    private static readonly WaitingItem SecondAd = new(WaitingKind.Listing, Guid.CreateVersion7());
    private static readonly WaitingItem Report = new(WaitingKind.Report, Guid.CreateVersion7(), Urgent: true);

    private readonly Clock _clock = new();
    private readonly Notices _notices = new();
    private readonly List<StaffNoticeSummary> _sent = [];
    private readonly StaffNoticeOptions _options = new();

    [Fact]
    public async Task An_ad_is_told_once_and_later_ones_wait_until_an_hour_has_passed()
    {
        Assert.False(await LookAsync());
        Assert.True(await LookAsync(Ad));
        Assert.Equal([new WaitingCount(WaitingKind.Listing, 1, 1, 0)], _sent[0].Waiting);
        _clock.Add(minutes: 50);
        Assert.False(await LookAsync(Ad, SecondAd));
        _clock.Add(minutes: 10);
        Assert.True(await LookAsync(Ad, SecondAd));
        Assert.Equal([new WaitingCount(WaitingKind.Listing, 2, 1, 0)], _sent[1].Waiting);
        _clock.Add(hours: 2);
        Assert.False(await LookAsync(Ad, SecondAd));
    }

    [Fact]
    public async Task The_hour_also_counts_when_the_told_ad_was_handled_meanwhile()
    {
        await LookAsync(Ad);
        _clock.Add(minutes: 20);
        Assert.False(await LookAsync(SecondAd));
        _clock.Add(minutes: 40);
        Assert.True(await LookAsync(SecondAd));
    }

    [Fact]
    public async Task At_night_only_a_report_is_told_and_the_ads_come_in_the_morning()
    {
        _clock.Singapore(22, 0);
        Assert.False(await LookAsync(Ad));
        Assert.True(await LookAsync(Ad, Report));
        Assert.Equal([new WaitingCount(WaitingKind.Listing, 1, 1, 0), new WaitingCount(WaitingKind.Report, 1, 1, 1)], _sent[0].Waiting);
        Assert.False(await LookAsync(Ad, SecondAd, Report));
        _clock.Add(hours: 9, minutes: 59);
        Assert.False(await LookAsync(Ad, SecondAd, Report));
        _clock.Add(minutes: 1); // 08:00
        Assert.True(await LookAsync(Ad, SecondAd, Report));
    }

    [Fact]
    public async Task A_report_does_not_wait_for_the_hour()
    {
        await LookAsync(Ad);
        _clock.Add(minutes: 10);
        Assert.True(await LookAsync(Ad, Report));
    }

    [Fact]
    public async Task What_still_waits_after_a_day_is_reminded_once_and_not_at_night()
    {
        _clock.Singapore(21, 30);
        await LookAsync(Ad);
        Assert.False(_sent[0].Reminder);
        _clock.Add(hours: 24, minutes: 30); // 22:00
        Assert.False(await LookAsync(Ad));
        _clock.Add(hours: 10);
        Assert.True(await LookAsync(Ad));
        Assert.True(_sent[1].Reminder);
        Assert.Equal([new WaitingCount(WaitingKind.Listing, 1, 0, 0)], _sent[1].Waiting);
        _clock.Add(hours: 48);
        Assert.False(await LookAsync(Ad));
    }

    [Fact]
    public async Task An_ad_that_waits_again_is_told_again_and_old_rows_are_removed()
    {
        await LookAsync(Ad);
        _clock.Add(hours: 2);
        await LookAsync();
        Assert.True(await LookAsync(Ad));
        _clock.Add(hours: 1);
        await LookAsync();
        Assert.Single(_notices.Rows);
        _clock.Add(hours: 24);
        await LookAsync();
        Assert.Empty(_notices.Rows);
    }

    [Fact]
    public async Task A_failed_e_mail_is_tried_again_at_the_next_look()
    {
        var service = new StaffNoticeService(_notices, new Direct(), _options, _clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RunOnceAsync([Ad], (_, _) => throw new InvalidOperationException(), CancellationToken.None));
        Assert.Empty(_notices.Rows);
        Assert.True(await LookAsync(Ad));
    }

    [Theory]
    [InlineData("", "", true)]
    [InlineData("staff@example.test", "https://staff.example.test", true)]
    [InlineData("staff@example.test", "", false)]
    [InlineData("staff@example.test", "http://staff.example.test", false)]
    [InlineData("nobody", "https://staff.example.test", false)]
    public void The_settings_are_checked(string to, string portal, bool valid)
    {
        var options = new StaffNoticeOptions { To = to, PortalUrl = portal };
        Assert.Equal(valid, Validator.TryValidateObject(options, new ValidationContext(options), null, validateAllProperties: true));
    }

    [Fact]
    public void The_same_hour_twice_means_no_quiet_time()
    {
        _options.QuietFromHour = _options.QuietUntilHour = 8;
        _clock.Singapore(3, 0);
        Assert.False(_options.IsQuiet(_clock.GetUtcNow()));
    }

    private Task<bool> LookAsync(params WaitingItem[] waiting) =>
        new StaffNoticeService(_notices, new Direct(), _options, _clock).RunOnceAsync(waiting, (summary, _) =>
        {
            _sent.Add(summary);
            return Task.CompletedTask;
        }, CancellationToken.None);

    private sealed class Notices : IStaffNoticeRepository
    {
        public List<StaffNotice> Rows { get; } = [];

        public Task TakeTurnAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<List<StaffNotice>> AllAsync(CancellationToken cancellationToken) => Task.FromResult(Rows.ToList());

        public void Add(StaffNotice notice) => Rows.Add(notice);

        public void Remove(StaffNotice notice) => Rows.Remove(notice);
    }

    private sealed class Direct : IAdminUnitOfWork
    {
        public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) => work(cancellationToken);
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = new(2027, 1, 4, 10, 0, 0, TimeSpan.FromHours(8));

        public override DateTimeOffset GetUtcNow() => _now.ToUniversalTime();

        public void Add(int hours = 0, int minutes = 0) => _now += new TimeSpan(hours, minutes, 0);

        public void Singapore(int hour, int minute) => _now = new(2027, 1, 4, hour, minute, 0, TimeSpan.FromHours(8));
    }
}
