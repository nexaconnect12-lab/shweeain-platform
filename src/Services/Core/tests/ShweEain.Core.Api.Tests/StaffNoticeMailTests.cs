using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.Core.Api.Mail;

namespace ShweEain.Core.Api.Tests;

public sealed class StaffNoticeMailTests
{
    private static readonly StaffNoticeOptions Options = new() { To = "staff@example.test", PortalUrl = "https://staff.example.test" };

    [Fact]
    public void The_e_mail_has_numbers_and_the_link()
    {
        var (subject, text) = StaffNoticeMail.Write(new StaffNoticeSummary(
            [new WaitingCount(WaitingKind.Listing, 2, 1, 0), new WaitingCount(WaitingKind.Report, 1, 1, 1), new WaitingCount(WaitingKind.Feedback, 3, 0, 0)], Reminder: false), Options);
        Assert.Equal("2 room ads, 1 report and 3 website messages waiting in the staff portal", subject);
        Assert.Equal("""
            Hello,

            This is waiting in the staff portal:

            - 2 room ads (1 new)
            - 1 report (1 new, 1 urgent)
            - 3 website messages

            https://staff.example.test

            TohEain
            """.ReplaceLineEndings("\n"), text);
    }

    [Fact]
    public void A_reminder_says_so()
    {
        var (subject, text) = StaffNoticeMail.Write(new StaffNoticeSummary([new WaitingCount(WaitingKind.Appeal, 1, 0, 0)], Reminder: true), Options);
        Assert.Equal("Reminder: 1 appeal waiting in the staff portal", subject);
        Assert.Contains("\n\nSome of it has been waiting for more than 24 hours.\n\n", text, StringComparison.Ordinal);
    }
}
