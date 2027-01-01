using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Listings;
using Microsoft.AspNetCore.Http.Features;
using ShweEain.Core.Api.Profile;
using ShweEain.Listing.Application;
using ShweEain.Media.Application;
using ShweEain.Media.Domain;

namespace ShweEain.Core.Api.Media;

/// <summary>
/// Photos (API_DESIGN.md §6.2, Phase 13, ADR-0013). Upload is the raw image body (<c>image/jpeg</c>, <c>image/png</c>
/// or <c>image/webp</c>) through the API, because every file is re-encoded on the server anyway. Reading a photo needs
/// no token while a public listing shows it; otherwise only its owner may (404 for everyone else).
/// </summary>
internal static class MediaEndpoints
{
    public static IEndpointRouteBuilder MapMediaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/media/v1/photos").WithTags("Media");
        group.MapPost("/", UploadAsync).WithName("UploadPhoto").RequireTerms().RequirePermission(Permissions.ListingManage).RequireRateLimiting(DraftEndpoints.UploadPolicy);
        group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeletePhoto").RequirePermission(Permissions.ListingManage).RequireRateLimiting(DraftEndpoints.WritePolicy);
        group.MapGet("/{id:guid}/{variant}", GetAsync).WithName("GetPhoto").AllowAnonymous().RequireRateLimiting(DraftEndpoints.PhotoPolicy);
        return app;
    }

    /// <summary>Relative URLs of a photo's variants (the gateway routes <c>/media</c> to Core.Api).</summary>
    public static PhotoUrls Urls(Guid id) => new($"/media/v1/photos/{id}/thumb", $"/media/v1/photos/{id}/medium", $"/media/v1/photos/{id}/large");

    private static async Task<IResult> UploadAsync(HttpContext http, ICurrentUser user, MediaService media, MediaOptions options, ListingService listings, CancellationToken cancellationToken)
    {
        var request = http.Request;
        if (!MediaService.IsAcceptedType(request.ContentType))
        {
            return ProfileEndpoints.Problem(StatusCodes.Status415UnsupportedMediaType, "media.unsupported_type", "Send the photo as image/jpeg, image/png or image/webp.");
        }

        // Refuse what is announced as too large before reading it, and let Kestrel stop anything longer (T-59).
        if (request.ContentLength > options.MaxUploadBytes)
        {
            return ProfileEndpoints.Problem(StatusCodes.Status413PayloadTooLarge, "media.too_large", $"A photo may be at most {options.MaxUploadBytes / (1024 * 1024)} MB.");
        }

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodyLimit)
        {
            bodyLimit.MaxRequestBodySize = options.MaxUploadBytes + 1L;
        }

        // Like drafts, uploads need an advertiser profile: an account that cannot post cannot fill storage either.
        if (!await listings.IsAdvertiserAsync(ProfileEndpoints.UserId(user), cancellationToken).ConfigureAwait(false))
        {
            return ProfileEndpoints.Problem(StatusCodes.Status403Forbidden, "listing.advertiser_required", "Set up an advertiser profile first.");
        }

        return await HandleAsync(async () =>
        {
            var photo = await media.UploadPhotoAsync(ProfileEndpoints.UserId(user), request.Body, cancellationToken).ConfigureAwait(false);
            return TypedResults.Created($"/media/v1/photos/{photo.Id}/large", new PhotoResponse(photo.Id, photo.Width, photo.Height, Urls(photo.Id)));
        }).ConfigureAwait(false);
    }

    private static Task<IResult> DeleteAsync(Guid id, ICurrentUser user, MediaService media, CancellationToken cancellationToken) =>
        HandleAsync(async () => await media.DeletePhotoAsync(ProfileEndpoints.UserId(user), id, cancellationToken).ConfigureAwait(false)
            ? TypedResults.NoContent()
            : NotFound());

    private static async Task<IResult> GetAsync(Guid id, string variant, HttpContext http, ICurrentUser user, MediaService media, MediaOptions options, CancellationToken cancellationToken)
    {
        if (VariantNamed(variant) is not { } name)
        {
            return NotFound();
        }

        return await HandleAsync(async () =>
        {
            var content = await media.OpenPhotoAsync(id, name, user.Id, user.Id is not null && user.Has(Permissions.ListingModerate), cancellationToken).ConfigureAwait(false);
            if (content is null)
            {
                return NotFound();
            }

            var headers = http.Response.Headers;
            // Public photos may be cached briefly (a removed listing's photos stop being served after this time); a
            // photo only its owner can see is never stored by shared caches.
            headers.CacheControl = content.IsPublic ? $"public, max-age={options.PublicCacheSeconds}" : "private, no-store";
            headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            headers.XContentTypeOptions = "nosniff";
            headers.ContentDisposition = "inline";
            if (!content.IsPublic)
            {
                headers.Vary = "Authorization";
            }

            return Results.Stream(content.Content, MediaService.JpegContentType);
        }).ConfigureAwait(false);
    }

    private static PhotoVariant? VariantNamed(string variant) => variant switch
    {
        "thumb" => PhotoVariant.Thumb,
        "medium" => PhotoVariant.Medium,
        "large" => PhotoVariant.Large,
        _ => null,
    };

    private static async Task<IResult> HandleAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (MediaDomainException ex)
        {
            return ex.Code switch
            {
                "media.too_large" => ProfileEndpoints.Problem(StatusCodes.Status413PayloadTooLarge, ex.Code, ex.Message),
                "media.photo_limit" or "media.in_use" => ProfileEndpoints.Problem(StatusCodes.Status409Conflict, ex.Code, ex.Message),
                "media.busy" => ProfileEndpoints.Problem(StatusCodes.Status503ServiceUnavailable, ex.Code, ex.Message),
                _ => ProfileEndpoints.Problem(StatusCodes.Status422UnprocessableEntity, ex.Code, ex.Message),
            };
        }
        catch (MediaStorageUnavailableException)
        {
            return ProfileEndpoints.Problem(StatusCodes.Status503ServiceUnavailable, "media.storage_unavailable", "Photos cannot be stored or read at the moment; try again later.");
        }
    }

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult NotFound() => ProfileEndpoints.Problem(StatusCodes.Status404NotFound, "media.not_found", "Photo not found.");
}

internal sealed record PhotoUrls(string Thumb, string Medium, string Large);

internal sealed record PhotoResponse(Guid Id, int Width, int Height, PhotoUrls Urls);
