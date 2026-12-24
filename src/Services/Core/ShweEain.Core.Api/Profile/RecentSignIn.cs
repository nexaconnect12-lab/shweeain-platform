using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Hosting.Security;

namespace ShweEain.Core.Api.Profile;

/// <summary>How recent a sign-in must be for actions that hand over or destroy an account's data (section <c>RecentSignIn</c>, K-55).</summary>
internal sealed class RecentSignInOptions
{
    public const string SectionName = "RecentSignIn";

    [Range(1, 60)] public int MaxAgeMinutes { get; set; } = 5;
}

internal static class RecentSignIn
{
    public const string Code = "auth.recent_sign_in_required";

    private static readonly object Marker = new RequiredMetadata();

    /// <summary>
    /// 403 <c>auth.recent_sign_in_required</c> unless the person entered their credentials within
    /// <see cref="RecentSignInOptions.MaxAgeMinutes"/> (token claim <c>auth_time</c>): a stolen or borrowed session is not enough.
    /// </summary>
    public static RouteHandlerBuilder RequireRecentSignIn(this RouteHandlerBuilder builder) => builder.WithMetadata(Marker);

    /// <summary>Runs before the rate limiter, so refused calls cannot use up the real person's limits.</summary>
    public static IApplicationBuilder UseRecentSignIn(this IApplicationBuilder app) => app.Use(static async (context, next) =>
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<RequiredMetadata>() is not null)
        {
            var services = context.RequestServices;
            var maxAge = TimeSpan.FromMinutes(services.GetRequiredService<IOptions<RecentSignInOptions>>().Value.MaxAgeMinutes);
            var signedInAt = services.GetRequiredService<ICurrentUser>().AuthenticatedAt;
            if (signedInAt is not { } at || services.GetRequiredService<TimeProvider>().GetUtcNow() - at > maxAge)
            {
                await ProfileEndpoints.Problem(StatusCodes.Status403Forbidden, Code, "Sign in again to confirm it is you.").ExecuteAsync(context).ConfigureAwait(false);
                return;
            }
        }

        await next(context).ConfigureAwait(false);
    });

    private sealed class RequiredMetadata;
}
