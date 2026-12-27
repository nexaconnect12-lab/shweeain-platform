using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Http.HttpResults;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Admin;
using ShweEain.Core.Api.Mail;
using ShweEain.Core.Api.Profile;
using ShweEain.Profile.Application;
using ShweEain.Profile.Domain;
using ShweEain.Profile.Infrastructure;

namespace ShweEain.Core.Api.Export;

/// <summary>
/// The rights of suspended people, who cannot sign in, over their data (K-203, ADR-0032). Staff find the account by its
/// e-mail address and have a link sent to that address; they never see the link or the data. With the link the person
/// downloads or deletes on the website. The secret travels in request bodies and, in the link, after <c>#</c>, which
/// browsers do not send: it reaches no server log.
/// </summary>
internal static partial class DataLinkEndpoints
{
    private const string Path = "/profile/v1/data-link";
    private static readonly string[] MemberRoles = ["user"];
    private static readonly TimeSpan Singapore = TimeSpan.FromHours(8);

    public static WebApplicationBuilder AddDataLinks(this WebApplicationBuilder builder)
    {
        builder.AddMail();
        builder.Services.AddOptions<DataLinkOptions>().Bind(builder.Configuration.GetSection(DataLinkOptions.SectionName)).ValidateDataAnnotations()
            .Validate(o => o.WebBaseUrl.Length == 0 || Uri.TryCreate(o.WebBaseUrl, UriKind.Absolute, out var url) && url.Scheme is "https" or "http", "DataLink:WebBaseUrl must be a web address.")
            .ValidateOnStart();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<DataLinkOptions>>().Value);
        builder.Services.AddScoped<DataLinkService>();
        return builder;
    }

    public static IEndpointRouteBuilder MapDataLinkEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapAdminGroup("/users", "Admin");
        admin.MapPost("/find", FindAsync).RequirePermission(Permissions.UsersView).WithName("FindUserByEmail").WithMetadata(new RequestSizeLimitAttribute(2048));
        admin.MapPost("/{id:guid}/data-link", SendAsync).RequirePermission(Permissions.ReportsHandle).WithName("SendDataLink").WithMetadata(new RequestSizeLimitAttribute(2048));

        var group = app.MapGroup(Path).WithTags("Profile").RequireRateLimiting(ProfileEndpoints.DataLinkPolicy).WithMetadata(new RequestSizeLimitAttribute(2048));
        group.MapPost("/check", (HttpContext http, DataLinkRequest body, DataLinkService links, CancellationToken ct) => LinkAsync(http, async () =>
            TypedResults.Ok(DataLinkResponse.From(await links.OpenAsync(body.Token, ct).ConfigureAwait(false))))).WithName("CheckDataLink");
        group.MapPost("/export", ExportAsync).WithName("ExportByDataLink");
        group.MapPost("/deletion", (HttpContext http, DataLinkRequest body, DataLinkService links, ProfileService profiles, AdminService audit, CancellationToken ct) => LinkAsync(http, async () =>
        {
            var link = await links.OpenAsync(body.Token, ct).ConfigureAwait(false);
            var view = await profiles.RequestDeletionAsync(link.UserId, ct).ConfigureAwait(false);
            await AuditAsync(audit, http, link.UserId, AuditActions.DeletionRequested, ct).ConfigureAwait(false);
            return TypedResults.Ok(DataLinkResponse.From(link with { DeletionScheduledFor = view.Deletion?.ScheduledFor }));
        })).WithName("RequestDeletionByDataLink");
        group.MapPost("/deletion/cancel", (HttpContext http, DataLinkRequest body, DataLinkService links, ProfileService profiles, AdminService audit, CancellationToken ct) => LinkAsync(http, async () =>
        {
            var link = await links.OpenAsync(body.Token, ct).ConfigureAwait(false);
            await profiles.CancelDeletionAsync(link.UserId, ct).ConfigureAwait(false);
            await AuditAsync(audit, http, link.UserId, AuditActions.DeletionCancelled, ct).ConfigureAwait(false);
            return TypedResults.Ok(DataLinkResponse.From(link with { DeletionScheduledFor = null }));
        })).WithName("CancelDeletionByDataLink");
        return app;
    }

    private static async Task<IResult> LinkAsync(HttpContext http, Func<Task<IResult>> action)
    {
        http.Response.Headers.CacheControl = "no-store";
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (ProfileDomainException ex) when (ex.Code.StartsWith("data_link.", StringComparison.Ordinal))
        {
            var status = ex.Code switch
            {
                "data_link.invalid" => StatusCodes.Status404NotFound,
                "data_link.download_limit" => StatusCodes.Status429TooManyRequests,
                _ => StatusCodes.Status409Conflict,
            };
            return ProfileEndpoints.Problem(status, ex.Code, ex.Message);
        }
        catch (ProfileDomainException ex)
        {
            return await ProfileEndpoints.HandleAsync(() => throw ex).ConfigureAwait(false);
        }
    }

    private static Task<IResult> ExportAsync(
        HttpContext http, DataLinkRequest body, DataLinkService links, IIdentityAccountSwitch identity, DataExport export, ExportGate gate, IOptions<ExportOptions> options, AdminService audit, ILoggerFactory loggers, CancellationToken cancellationToken) =>
        LinkAsync(http, async () =>
        {
            var link = await links.OpenAsync(body.Token, cancellationToken).ConfigureAwait(false);
            return await DataExportEndpoints.SendAsync(
                http, link.UserId, gate, options.Value, loggers,
                async ct => await export.PrepareAsync(link.UserId, await identity.EmailAsync(link.UserId, ct).ConfigureAwait(false), bearerToken: null, ct).ConfigureAwait(false),
                export,
                async ct =>
                {
                    await links.OpenForDownloadAsync(body.Token, ct).ConfigureAwait(false); // counted only when there is something to send
                    await AuditAsync(audit, http, link.UserId, AuditActions.DataExported, ct).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        });

    /// <summary>The account with exactly this address. The search is audited, without the address.</summary>
    private static async Task<IResult> FindAsync(FindUserRequest body, ICurrentUser user, HttpContext http, IIdentityAccountSwitch identity, AdminService admin, CancellationToken cancellationToken)
    {
        var email = body.Email?.Trim() ?? string.Empty;
        if (email.Length is 0 or > 254 || !System.Net.Mail.MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
        {
            return ProfileEndpoints.Problem(StatusCodes.Status400BadRequest, "admin.invalid_email", "Enter one e-mail address.");
        }

        Guid? found;
        try
        {
            found = await identity.FindByEmailAsync(email, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsIdentityFailure(ex, cancellationToken))
        {
            return IdentityUnavailable();
        }

        var actor = AdminEndpoints.Actor(user, http);
        await admin.AuditAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.AccountSearched, "account", found?.ToString() ?? "not_found", CorrelationId: actor.CorrelationId), cancellationToken).ConfigureAwait(false);
        return found is { } id
            ? TypedResults.Ok(new FindUserResponse(id))
            : ProfileEndpoints.Problem(StatusCodes.Status404NotFound, "admin.account_not_found", "No account has this address.");
    }

    private static Task<IResult> SendAsync(
        Guid id, ICurrentUser user, HttpContext http, DataLinkService links, IIdentityAccountSwitch identity, IMailSender mail, DataLinkOptions options, AdminService admin, ILoggerFactory loggers, CancellationToken cancellationToken) =>
        LinkAsync(http, async () =>
        {
            if (!mail.Enabled || options.WebBaseUrl.Length == 0)
            {
                return ProfileEndpoints.Problem(StatusCodes.Status503ServiceUnavailable, "data_link.not_set_up", "Sending e-mail is not set up on this server.");
            }

            string? address;
            try
            {
                address = await identity.EmailAsync(id, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsIdentityFailure(ex, cancellationToken))
            {
                return IdentityUnavailable();
            }

            if (address is null)
            {
                return ProfileEndpoints.Problem(StatusCodes.Status409Conflict, "data_link.no_address", "The account has no confirmed e-mail address.");
            }

            var link = await links.CreateAsync(id, cancellationToken).ConfigureAwait(false);
            try
            {
                var (subject, text) = DataLinkMail.Write(link, options.WebBaseUrl, Singapore);
                await mail.SendAsync(address, subject, text, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await links.RemoveAsync(id, CancellationToken.None).ConfigureAwait(false); // the next try needs no waiting
                if (ex is not MailUnavailableException)
                {
                    throw;
                }

                LogMailFailed(loggers.CreateLogger(typeof(DataLinkEndpoints).FullName!), ex);
                return ProfileEndpoints.Problem(StatusCodes.Status502BadGateway, "data_link.mail_failed", "The e-mail could not be sent; try again.");
            }

            var actor = AdminEndpoints.Actor(user, http);
            await admin.AuditAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.DataLinkSent, "account", id.ToString(), CorrelationId: actor.CorrelationId), cancellationToken).ConfigureAwait(false);
            return TypedResults.Ok(new DataLinkSentResponse(link.ExpiresAt));
        });

    private static async Task AuditAsync(AdminService audit, HttpContext http, Guid userId, string action, CancellationToken cancellationToken) =>
        await audit.AuditAsync(new AuditRecord(userId, MemberRoles, action, "account", userId.ToString(), Details: "data link", CorrelationId: CorrelationId.Get(http)), cancellationToken).ConfigureAwait(false);

    private static bool IsIdentityFailure(Exception ex, CancellationToken cancellationToken) =>
        ex is IdentityProviderException or HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested);

    private static ProblemHttpResult IdentityUnavailable() =>
        ProfileEndpoints.Problem(StatusCodes.Status502BadGateway, "admin.identity_provider_unavailable", "The identity provider did not respond; try again.");

    [LoggerMessage(EventId = 2106, Level = LogLevel.Error, Message = "The e-mail with a data link could not be sent.")]
    private static partial void LogMailFailed(ILogger logger, Exception ex);
}

/// <summary>The e-mail in the account's language. The owner approved the Myanmar wording (2026-12-27).</summary>
internal static class DataLinkMail
{
    public static (string Subject, string Text) Write(NewDataLink link, string webBaseUrl, TimeSpan zone)
    {
        var language = link.Language == Language.En ? "en" : "my";
        var url = $"{webBaseUrl.TrimEnd('/')}/{language}/my-data#{link.Token}";
        var until = link.ExpiresAt.ToOffset(zone).ToString("d.M.yyyy HH:mm", CultureInfo.InvariantCulture);
        return language == "en"
            ? ("Your TohEain data", $"""
                Hello,

                You asked us about the data of your TohEain account. With this link you can download a copy of your data or delete your account:

                {url}

                The link works until {until} (Singapore time). Do not share it: anyone who has it can download your data.

                If you did not ask us, you can ignore this email. Nothing happens to your account.

                TohEain
                """)
            : ("သင့် တို့အိမ် အချက်အလက်များ", $"""
                မင်္ဂလာပါ။

                သင့် တို့အိမ် အကောင့်၏ အချက်အလက်များအကြောင်း ကျွန်ုပ်တို့ထံ မေးမြန်းထားပါသည်။ ဤလင့်ခ်ဖြင့် သင့်အချက်အလက်များ၏ မိတ္တူကို ဒေါင်းလုဒ်လုပ်နိုင်သည် သို့မဟုတ် သင့်အကောင့်ကို ဖျက်နိုင်ပါသည် -

                {url}

                ဤလင့်ခ်ကို {until} (စင်ကာပူ စံတော်ချိန်) အထိ အသုံးပြုနိုင်ပါသည်။ မည်သူ့ကိုမျှ မပေးပါနှင့်။ ဤလင့်ခ် ရရှိသူတိုင်း သင့်အချက်အလက်များကို ဒေါင်းလုဒ်လုပ်နိုင်ပါသည်။

                သင် မမေးမြန်းခဲ့ပါက ဤအီးမေးလ်ကို လျစ်လျူရှုနိုင်ပါသည်။ သင့်အကောင့် ပြောင်းလဲမည် မဟုတ်ပါ။

                တို့အိမ်
                """);
    }
}

internal sealed record DataLinkRequest(string? Token);

internal sealed record DataLinkResponse(DateTimeOffset ExpiresAt, DateTimeOffset? DeletionScheduledFor)
{
    public static DataLinkResponse From(DataLinkView view) => new(view.ExpiresAt, view.DeletionScheduledFor);
}

internal sealed record DataLinkSentResponse(DateTimeOffset ExpiresAt);

internal sealed record FindUserRequest(string? Email);

internal sealed record FindUserResponse(Guid UserId);
