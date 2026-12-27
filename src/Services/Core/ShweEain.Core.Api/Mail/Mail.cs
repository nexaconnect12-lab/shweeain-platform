using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Options;

namespace ShweEain.Core.Api.Mail;

/// <summary>Outgoing e-mail (section <c>Email</c>), the same account Keycloak sends with. Without a host nothing is sent.</summary>
internal sealed class EmailOptions : IValidatableObject
{
    public const string SectionName = "Email";

    public string Host { get; set; } = string.Empty;

    [Range(1, 65_535)] public int Port { get; set; } = 587;

    public string From { get; set; } = string.Empty;

    public string FromName { get; set; } = "TohEain";

    public string Username { get; set; } = string.Empty;

    /// <summary>From user secrets or the environment, never from files in Git.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>STARTTLS. False only for a local mail catcher in Development.</summary>
    public bool RequireTls { get; set; } = true;

    [Range(1, 120)] public int TimeoutSeconds { get; set; } = 20;

    public bool Enabled => Host.Length > 0;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Enabled && !MailAddress.TryCreate(From, out _))
        {
            yield return new ValidationResult("Email:From must be an e-mail address when Email:Host is set.", [nameof(From)]);
        }
    }
}

/// <summary>Sends one plain-text e-mail. Addresses and contents are never logged.</summary>
internal interface IMailSender
{
    bool Enabled { get; }

    /// <exception cref="MailUnavailableException">Not accepted by the mail server; it can be tried again.</exception>
    Task SendAsync(string to, string subject, string text, CancellationToken cancellationToken);
}

/// <summary>Without the inner exception: its text can name the recipient.</summary>
internal sealed class MailUnavailableException(string message) : Exception(message);

internal sealed class SmtpMailSender(IOptions<EmailOptions> options) : IMailSender
{
    public bool Enabled => options.Value.Enabled;

    public async Task SendAsync(string to, string subject, string text, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!Enabled || !MailAddress.TryCreate(to, out var recipient))
        {
            throw new MailUnavailableException("E-mail is not set up, or the address is not valid.");
        }

        using var message = new MailMessage
        {
            From = new MailAddress(settings.From, settings.FromName, Encoding.UTF8),
            Subject = subject,
            SubjectEncoding = Encoding.UTF8,
            Body = text,
            BodyEncoding = Encoding.UTF8,
        };
        message.To.Add(recipient);
        using var client = new SmtpClient(settings.Host, settings.Port) { EnableSsl = settings.RequireTls };
        if (settings.Username.Length > 0)
        {
            client.Credentials = new NetworkCredential(settings.Username, settings.Password);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        try
        {
            await client.SendMailAsync(message, limit.Token).ConfigureAwait(false);
        }
        catch (SmtpException ex)
        {
            throw new MailUnavailableException($"The mail server did not accept the message ({ex.StatusCode}).");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new MailUnavailableException("The mail server did not answer in time.");
        }
    }
}

internal static class MailModule
{
    public static WebApplicationBuilder AddMail(this WebApplicationBuilder builder)
    {
        var development = builder.Environment.IsDevelopment();
        builder.Services.AddOptions<EmailOptions>().Bind(builder.Configuration.GetSection(EmailOptions.SectionName)).ValidateDataAnnotations()
            .Validate(o => o.RequireTls || development, "Email:RequireTls may be false only in Development.")
            .ValidateOnStart();
        builder.Services.AddSingleton<IMailSender, SmtpMailSender>();
        return builder;
    }
}
