using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ShweEain.Core.Api.Export;
using ShweEain.Core.Api.Mail;
using ShweEain.Profile.Application;
using ShweEain.Profile.Domain;

namespace ShweEain.Core.Api.Tests;

public sealed class DeletionMailTests
{
    private static readonly DeletionNotice English = new(Guid.CreateVersion7(), Language.En, Suspended: false);
    private static readonly DateTimeOffset Planned = new(2027, 1, 14, 17, 0, 0, TimeSpan.Zero); // the 15th in Singapore

    [Fact]
    public void The_texts_name_the_dates_the_page_and_the_way_back()
    {
        var (subject, text) = DeletionMail.Requested(English, Planned, Planned.AddDays(16));
        Assert.Equal("Your TohEain account will be deleted", subject);
        Assert.Contains("planned for 15 January 2027 and is finished by 31 January 2027 at the latest", text, StringComparison.Ordinal);
        Assert.Contains("\"Keep my account\"", text, StringComparison.Ordinal);
        Assert.Contains("\n\nhttps://web.example.test/en/account-deletion\n\nYou can open a new account", DeletionMail.Finished(English, "https://web.example.test/").Text, StringComparison.Ordinal);

        var my = English with { Language = Language.My };
        Assert.Contains("15.1.2027 တွင် ဖျက်ရန် စီစဉ်ထားပြီး နောက်ဆုံး 31.1.2027", DeletionMail.Requested(my, Planned, Planned.AddDays(16)).Text, StringComparison.Ordinal);
        Assert.Contains("\n\nhttps://web.example.test/my/account-deletion\n\n", DeletionMail.Finished(my, "https://web.example.test").Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Language.En)]
    [InlineData(Language.My)]
    public void A_suspended_person_is_not_told_to_open_the_app_or_a_new_account(Language language)
    {
        var suspended = new DeletionNotice(English.UserId, language, Suspended: true);
        // Greeting, one paragraph (and the page), name.
        Assert.Equal(3, DeletionMail.Requested(suspended, Planned, Planned).Text.Split("\n\n").Length);
        Assert.Equal(4, DeletionMail.Finished(suspended, "https://web.example.test").Text.Split("\n\n").Length);
    }

    [Fact]
    public async Task A_failed_mail_is_tried_again_given_up_after_three_and_never_blocks_the_next()
    {
        var mail = new FlakyMail { Failures = 2 };
        using var mailer = Mailer(mail);
        await mailer.StartAsync(CancellationToken.None);
        mailer.Finished(English, "a@example.test");
        Assert.Equal("a@example.test", await mail.NextAsync());
        Assert.Equal(3, mail.Tries);

        mail.Failures = 3;
        mailer.Finished(English, "lost@example.test");
        mailer.Finished(English, "b@example.test");
        Assert.Equal("b@example.test", await mail.NextAsync());
        await mailer.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Nothing_is_looked_up_or_sent_where_mail_is_not_set_up()
    {
        using var mailer = Mailer(new FlakyMail { Enabled = false });
        Assert.Null(await mailer.AddressAsync(English.UserId, CancellationToken.None)); // the empty container would throw
        mailer.Requested(English, Planned, Planned);
    }

    [Fact]
    public async Task An_address_that_cannot_be_read_does_not_stop_the_deletion()
    {
        using var mailer = Mailer(new FlakyMail());
        Assert.Null(await mailer.AddressAsync(English.UserId, CancellationToken.None));
    }

    private static DeletionMailer Mailer(IMailSender mail) => new(
        new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), mail,
        new DataLinkOptions { WebBaseUrl = "https://web.example.test" }, NullLogger<DeletionMailer>.Instance)
    {
        RetryDelays = [TimeSpan.Zero, TimeSpan.Zero],
    };

    private sealed class FlakyMail : IMailSender
    {
        private readonly BlockingCollection<string> _sent = [];

        public bool Enabled { get; init; } = true;

        public int Failures { get; set; }

        public int Tries { get; private set; }

        public Task<string> NextAsync() => Task.Run(() => _sent.TryTake(out var to, TimeSpan.FromSeconds(10)) ? to : "nothing arrived");

        public Task SendAsync(string to, string subject, string text, CancellationToken cancellationToken)
        {
            Tries++;
            if (Failures > 0)
            {
                Failures--;
                throw new MailUnavailableException("synthetic");
            }

            _sent.Add(to, CancellationToken.None);
            return Task.CompletedTask;
        }
    }
}
