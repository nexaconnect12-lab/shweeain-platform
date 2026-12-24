using Microsoft.Extensions.Caching.Memory;
using ShweEain.Admin.Application;
using ShweEain.BuildingBlocks.Hosting.Security;

namespace ShweEain.Core.Api.Admin;

/// <summary>
/// Before a member's first change (any method other than GET, HEAD, OPTIONS), the account is compared once with the
/// addresses of people who deleted a suspended account (K-142, ADR-0019). A match is suspended at once; the request then
/// goes on and is refused like any other of a suspended account. While the check cannot be made, changes get 503: an
/// unchecked account must not post or message. Off without <c>BlockedIdentity:Key</c>.
/// </summary>
internal sealed partial class AccountScreeningMiddleware(RequestDelegate next, IMemoryCache cache, ILogger<AccountScreeningMiddleware> logger)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(6);

    /// <summary>After a failed check, or for an account without a verified address, the identity provider is not asked again so soon.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(15);

    public async Task InvokeAsync(HttpContext context, ICurrentUser user, AccountScreening screening)
    {
        if (screening.Enabled && context.GetEndpoint() is not null && user.Id is { } userId && Permissions.Has(context.User, Permissions.ProfileManage) && IsChange(context.Request.Method)
            && !(cache.TryGetValue(Key(userId), out bool allowed) && allowed))
        {
            if (cache.TryGetValue(Key(userId), out _))
            {
                await RefuseAsync(context).ConfigureAwait(false);
                return;
            }

            try
            {
                var screened = await screening.ScreenAsync(userId, context.RequestAborted).ConfigureAwait(false);
                cache.Set(Key(userId), true, screened ? CacheFor : RetryAfter);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !context.RequestAborted.IsCancellationRequested)
            {
                LogUnavailable(ex);
                cache.Set(Key(userId), false, RetryAfter);
                await RefuseAsync(context).ConfigureAwait(false);
                return;
            }
        }

        await next(context).ConfigureAwait(false);
    }

    private static (Type, Guid) Key(Guid userId) => (typeof(AccountScreeningMiddleware), userId);

    private static Task RefuseAsync(HttpContext context)
    {
        context.Response.Headers.RetryAfter = "15";
        return TypedResults.Problem(
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "The account cannot be checked right now; try again shortly.",
            extensions: new Dictionary<string, object?> { ["code"] = "account.check_unavailable" }).ExecuteAsync(context);
    }

    private static bool IsChange(string method) => !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method);

    [LoggerMessage(EventId = 2103, Level = LogLevel.Error, Message = "An account could not be compared with the blocked identities; its changes are refused until it can.")]
    private partial void LogUnavailable(Exception ex);
}
