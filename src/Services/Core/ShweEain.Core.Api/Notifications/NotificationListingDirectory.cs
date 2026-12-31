using System.Text.Json;
using Microsoft.Extensions.Options;
using ShweEain.Core.Api.Export;
using ShweEain.Listing.Application;
using ShweEain.Notification.Application;
using ShweEain.Profile.Application;

namespace ShweEain.Core.Api.Notifications;

/// <summary>
/// Listing and Search → Notification: what a push may say about an ad. The nearest station comes from the public search,
/// so a push never tells more about where a home is than the ad does. Pictures come from the website: the one for shared
/// links, or the cover photo alone.
/// </summary>
internal sealed partial class NotificationListingDirectory(ListingService listings, HttpClient search, DataLinkOptions web, ILogger<NotificationListingDirectory> logger) : INotificationListingDirectory
{
    private bool _searchDown;

    public static void Add(IServiceCollection services) =>
        services.AddHttpClient<INotificationListingDirectory, NotificationListingDirectory>((provider, http) =>
        {
            http.BaseAddress = new Uri(provider.GetRequiredService<IOptions<ExportOptions>>().Value.SearchApiBaseUrl.TrimEnd('/') + "/");
            http.Timeout = TimeSpan.FromSeconds(3);
            http.MaxResponseContentBufferSize = 64 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) });

    public async Task<PushListing?> FindAsync(Guid listingId, bool withStation, CancellationToken cancellationToken)
    {
        ListingSummary? ad;
        try
        {
            ad = await listings.FindSummaryAsync(listingId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The push is already claimed: better one without details than none.
            LogUnreadable(logger, ex, listingId);
            return null;
        }

        if (ad is null)
        {
            return null;
        }

        var found = new PushListing(ad.Id, ad.AdvertiserId, ad.Live, ad.TitleEn, ad.TitleMy);
        return !ad.Live ? found : found with
        {
            Price = ad.Price.Period == "monthly" ? new PushPrice(ad.Price.Amount, ad.Price.Currency, ad.Price.Basis) : null,
            Station = withStation ? await StationAsync(ad.Id, cancellationToken).ConfigureAwait(false) : null,
            PictureEn = Picture(ad, "en"),
            PictureMy = Picture(ad, "my"),
            CoverPhoto = ad.CoverPhotoId is { } cover ? WebAddress($"photos/{cover}/medium.jpg") : null,
        };
    }

    /// <summary>The time in the address makes a phone load the picture again after a change.</summary>
    private string? Picture(ListingSummary ad, string language) =>
        WebAddress($"previews/{language}/{ad.Id}.jpg?v={ad.UpdatedAt.ToUnixTimeSeconds()}");

    /// <summary>Google takes https only, and Apple wants the file's kind in the address.</summary>
    private string? WebAddress(string path) =>
        web.WebBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? $"{web.WebBaseUrl.TrimEnd('/')}/{path}" : null;

    /// <summary>English, as station signs are; null when search does not show the ad (yet) or does not answer.</summary>
    private async Task<string?> StationAsync(Guid listingId, CancellationToken cancellationToken)
    {
        if (_searchDown)
        {
            return null;
        }

        try
        {
            using var response = await search.GetAsync(new Uri($"search/v1/listings/{listingId}", UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using var card = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            return card.RootElement.TryGetProperty("nearestStation", out var station) && station.ValueKind == JsonValueKind.Object
                && station.TryGetProperty("name", out var name) && name.TryGetProperty("en", out var en) && en.ValueKind == JsonValueKind.String
                ? en.GetString()
                : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Not asked again in this pass, so a stopped search service does not hold up the other pushes.
            _searchDown = true;
            LogNoStation(logger, ex);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A push goes out without the details of listing {ListingId}.")]
    private static partial void LogUnreadable(ILogger logger, Exception exception, Guid listingId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Search.Api did not answer; pushes go out without the nearest station.")]
    private static partial void LogNoStation(ILogger logger, Exception exception);
}
