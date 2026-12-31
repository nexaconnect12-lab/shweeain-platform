using System.Globalization;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ShweEain.Core.Api.Export;
using ShweEain.Profile.Application;
using ShweEain.Profile.Domain;

namespace ShweEain.Core.Api.Mail;

/// <summary>
/// The two e-mails about deleting an account: asked for, and done (Apple's account deletion guidance asks for the second).
/// They are sent in the background, so neither the person nor the deletion waits for the mail server. The queue lives in
/// memory only: an address of an erased account is never stored, and what is waiting during a restart is lost.
/// </summary>
internal sealed partial class DeletionMailer(IServiceScopeFactory scopes, IMailSender mail, DataLinkOptions web, ILogger<DeletionMailer> logger)
    : BackgroundService, IAccountDeletionNotices
{
    private readonly Channel<Item> _queue = Channel.CreateBounded<Item>(new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    /// <summary>Waits before the second and third try.</summary>
    internal TimeSpan[] RetryDelays { get; init; } = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30)];

    private bool Enabled => mail.Enabled && web.WebBaseUrl.Length > 0;

    public void Requested(DeletionNotice notice, DateTimeOffset scheduledFor, DateTimeOffset latest)
    {
        ArgumentNullException.ThrowIfNull(notice);
        if (Enabled)
        {
            _queue.Writer.TryWrite(new Item(notice, null, DeletionMail.Requested(notice, scheduledFor, latest)));
        }
    }

    public async Task<string?> AddressAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (!Enabled)
        {
            return null;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IIdentityAccountSwitch>().EmailAsync(userId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogNotSent(logger, ex.GetType().Name);
            return null;
        }
    }

    public void Finished(DeletionNotice notice, string address)
    {
        ArgumentNullException.ThrowIfNull(notice);
        if (Enabled)
        {
            _queue.Writer.TryWrite(new Item(notice, address, DeletionMail.Finished(notice, web.WebBaseUrl)));
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in _queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            if ((item.Address ?? await AddressAsync(item.Notice.UserId, stoppingToken).ConfigureAwait(false)) is { } address)
            {
                await SendAsync(address, item.Mail, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    private async Task SendAsync(string address, (string Subject, string Text) content, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await mail.SendAsync(address, content.Subject, content.Text, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                if (attempt == RetryDelays.Length)
                {
                    LogNotSent(logger, ex.GetType().Name); // no message: it could name the address
                    return;
                }
            }

            await Task.Delay(RetryDelays[attempt], cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record Item(DeletionNotice Notice, string? Address, (string Subject, string Text) Mail);

    [LoggerMessage(EventId = 2107, Level = LogLevel.Warning, Message = "An e-mail about an account deletion could not be sent ({Error}).")]
    private static partial void LogNotSent(ILogger logger, string error);
}

/// <summary>
/// The texts, approved by the owner on 2026-12-31. A suspended person cannot sign in or open a new account
/// (ADR-0019, ADR-0032), so the sentences about that are left out for them.
/// </summary>
internal static class DeletionMail
{
    private static readonly TimeSpan Singapore = TimeSpan.FromHours(8);

    public static (string Subject, string Text) Requested(DeletionNotice notice, DateTimeOffset scheduledFor, DateTimeOffset latest)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var en = notice.Language == Language.En;
        var (date, last) = (Date(scheduledFor, en), Date(latest, en));
        return en
            ? ("Your TohEain account will be deleted", Letter(en,
                $"You asked us to delete your account. This is planned for {date} and is finished by {last} at the latest.",
                notice.Suspended ? null : "To keep your account, open the app before then: Account, then \"Your data\", then \"Keep my account\". If this was not you, do that now and change your password."))
            : ("သင့် တို့အိမ် အကောင့်ကို ဖျက်ပါမည်", Letter(en,
                $"သင့်အကောင့်ကို ဖျက်ရန် တောင်းဆိုထားပါသည်။ {date} တွင် ဖျက်ရန် စီစဉ်ထားပြီး နောက်ဆုံး {last} တွင် ပြီးပါမည်။",
                notice.Suspended ? null : "အကောင့်ကို ဆက်ထားလိုပါက ထိုနေ့မတိုင်မီ အက်ပ်တွင် \"အကောင့်\"၊ ထို့နောက် \"သင့်အချက်အလက်များ\" ကို ဖွင့်ပြီး \"အကောင့်ကို ဆက်ထားမည်\" ကို နှိပ်ပါ။ သင် မတောင်းဆိုခဲ့ပါက ယခုပင် ထိုသို့လုပ်ပြီး စကားဝှက်ကို ပြောင်းပါ။"));
    }

    public static (string Subject, string Text) Finished(DeletionNotice notice, string webBaseUrl)
    {
        ArgumentNullException.ThrowIfNull(notice);
        ArgumentNullException.ThrowIfNull(webBaseUrl);
        var en = notice.Language == Language.En;
        var page = $"{webBaseUrl.TrimEnd('/')}/{(en ? "en" : "my")}/account-deletion";
        return en
            ? ("Your TohEain account is deleted", Letter(en,
                "Your TohEain account and its data are erased. What we still keep, and for how long, is on this page:",
                page,
                notice.Suspended ? null : "You can open a new account at any time."))
            : ("သင့် တို့အိမ် အကောင့်ကို ဖျက်ပြီးပါပြီ", Letter(en,
                "သင့် တို့အိမ် အကောင့်နှင့် အချက်အလက်များကို ဖျက်ပြီးပါပြီ။ ဆက်လက် သိမ်းဆည်းထားသည်များနှင့် ကာလကို ဤစာမျက်နှာတွင် ကြည့်ပါ -",
                page,
                notice.Suspended ? null : "အကောင့်အသစ်ကို အချိန်မရွေး ဖွင့်နိုင်ပါသည်။"));
    }

    private static string Letter(bool en, params string?[] paragraphs) =>
        string.Join("\n\n", [en ? "Hello," : "မင်္ဂလာပါ။", .. paragraphs.OfType<string>(), en ? "TohEain" : "တို့အိမ်"]);

    private static string Date(DateTimeOffset at, bool en) =>
        at.ToOffset(Singapore).ToString(en ? "d MMMM yyyy" : "d.M.yyyy", CultureInfo.InvariantCulture);
}

internal static class DeletionMailSetup
{
    /// <summary>Requires <c>AddDataLinks()</c> (mail and the website's address).</summary>
    public static void AddDeletionMail(this IHostApplicationBuilder builder)
    {
        builder.Services.AddSingleton<DeletionMailer>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<DeletionMailer>());
        builder.Services.Replace(ServiceDescriptor.Singleton<IAccountDeletionNotices>(sp => sp.GetRequiredService<DeletionMailer>()));
    }
}
