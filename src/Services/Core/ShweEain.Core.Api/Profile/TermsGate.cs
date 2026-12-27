using Microsoft.Extensions.Caching.Memory;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Profile.Application;

namespace ShweEain.Core.Api.Profile;

/// <summary>
/// Members accept the terms of use before anything they write or upload is stored for others to see (ADR-0031, Google Play's
/// rule for content made by users). Reading, reporting, blocking, and hiding or deleting one's own content never need it.
/// </summary>
internal sealed class TermsGate(IMemoryCache cache, ProfileService profiles, ProfileOptions options)
{
    public const string Code = "profile.terms_required";

    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(1);

    /// <summary>Only a yes is remembered, so an acceptance counts at once.</summary>
    public async Task<bool> AcceptedAsync(Guid userId, CancellationToken cancellationToken)
    {
        var key = (typeof(TermsGate), userId, options.TermsVersion);
        if (options.TermsVersion == 0 || cache.TryGetValue(key, out _))
        {
            return true;
        }

        if (!await profiles.HasAcceptedTermsAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        cache.Set(key, true, CacheFor);
        return true;
    }

    public static IResult Refusal() =>
        ProfileEndpoints.Problem(StatusCodes.Status403Forbidden, Code, "Read and accept the terms of use first.");
}

internal static class TermsGateExtensions
{
    private static readonly object Marker = new RequiredMetadata();

    /// <summary>403 <c>profile.terms_required</c> until the person accepted the current terms of use.</summary>
    public static RouteHandlerBuilder RequireTerms(this RouteHandlerBuilder builder) => builder.WithMetadata(Marker);

    public static IApplicationBuilder UseTermsGate(this IApplicationBuilder app) => app.Use(static async (context, next) =>
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<RequiredMetadata>() is not null
            && context.RequestServices.GetRequiredService<ICurrentUser>().Id is { } userId
            && !await context.RequestServices.GetRequiredService<TermsGate>().AcceptedAsync(userId, context.RequestAborted).ConfigureAwait(false))
        {
            await TermsGate.Refusal().ExecuteAsync(context).ConfigureAwait(false);
            return;
        }

        await next(context).ConfigureAwait(false);
    });

    private sealed class RequiredMetadata;
}
