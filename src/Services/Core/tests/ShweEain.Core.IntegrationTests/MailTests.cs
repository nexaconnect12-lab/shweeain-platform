using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;
using ShweEain.Core.Api.Mail;

namespace ShweEain.Core.IntegrationTests;

/// <summary>The e-mail sender against a tiny mail server in this process (without TLS, which needs the real one).</summary>
public sealed class MailTests
{
    [Fact]
    public async Task A_mail_reaches_one_recipient_with_readable_myanmar_text()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var received = ReceiveAsync(server, accept: true);
        await Sender(((IPEndPoint)server.LocalEndpoint).Port).SendAsync("someone@example.test", "သင့် အချက်အလက်", "မင်္ဂလာပါ။\nhttps://web.example.test/my/my-data#abc_-1", CancellationToken.None);
        var lines = await received;

        Assert.Equal(["RCPT TO:<someone@example.test>"], lines.Where(l => l.StartsWith("RCPT", StringComparison.Ordinal)));
        Assert.Contains(lines, l => l.StartsWith("MAIL FROM:<no-reply@example.test>", StringComparison.Ordinal));
        var body = string.Concat(lines.SkipWhile(l => l.Length > 0).Skip(1).TakeWhile(l => l != "."));
        Assert.Equal("မင်္ဂလာပါ။\nhttps://web.example.test/my/my-data#abc_-1", Encoding.UTF8.GetString(Convert.FromBase64String(body)).Trim().ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task A_refused_mail_fails_without_naming_the_recipient()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var received = ReceiveAsync(server, accept: false);
        var error = await Assert.ThrowsAsync<MailUnavailableException>(() => Sender(((IPEndPoint)server.LocalEndpoint).Port).SendAsync("someone@example.test", "s", "t", CancellationToken.None));
        Assert.DoesNotContain("someone", error.ToString(), StringComparison.Ordinal);
        await received;
        await Assert.ThrowsAsync<MailUnavailableException>(() => new SmtpMailSender(Options.Create(new EmailOptions())).SendAsync("someone@example.test", "s", "t", CancellationToken.None));
    }

    private static SmtpMailSender Sender(int port) =>
        new(Options.Create(new EmailOptions { Host = "127.0.0.1", Port = port, From = "no-reply@example.test", RequireTls = false, TimeoutSeconds = 10 }));

    private static async Task<List<string>> ReceiveAsync(TcpListener server, bool accept)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var client = await server.AcceptTcpClientAsync(limit.Token);
        using var reader = new StreamReader(client.GetStream(), Encoding.ASCII);
        await using var writer = new StreamWriter(client.GetStream(), Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 test");
        var lines = new List<string>();
        var data = false;
        while (await reader.ReadLineAsync(limit.Token) is { } line)
        {
            lines.Add(line);
            if (data)
            {
                data = line != ".";
                if (!data)
                {
                    await writer.WriteLineAsync("250 ok");
                    break;
                }
            }
            else if (line == "DATA")
            {
                data = true;
                await writer.WriteLineAsync("354 go");
            }
            else if (line.StartsWith("RCPT", StringComparison.Ordinal) && !accept)
            {
                await writer.WriteLineAsync("550 no such mailbox someone@example.test");
                break;
            }
            else
            {
                await writer.WriteLineAsync("250 ok");
            }
        }

        return lines;
    }
}
