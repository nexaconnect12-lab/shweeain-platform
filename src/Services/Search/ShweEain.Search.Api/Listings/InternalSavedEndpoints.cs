using Microsoft.AspNetCore.Mvc;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Search.Application;

namespace ShweEain.Search.Api.Listings;

/// <summary>
/// A person's saved rooms and searches for Core.Api's download by link (K-204, ADR-0032). The gateway forwards only
/// <c>/search/…</c>, so the internet does not reach this address, and it answers nothing without a valid
/// <see cref="SavedItemsTicket"/>.
/// </summary>
internal static class InternalSavedEndpoints
{
    /// <summary>More pages than the most saved rooms allowed can need; stops a cursor that never ends.</summary>
    private const int MaxPages = 5000;

    public static IEndpointRouteBuilder MapInternalSavedEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(SavedItemsTicket.Path, ReadAsync).WithMetadata(new RequestSizeLimitAttribute(1024)).ExcludeFromDescription();
        return app;
    }

    private static async Task<IResult> ReadAsync(SavedItemsTicket ticket, HttpContext http, SavedService saved, SearchOptions options, TimeProvider clock, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (SavedItemsTicket.Key(options.CursorSigningKey) is not { } key || !ticket.IsValid(key, clock.GetUtcNow()))
        {
            return TypedResults.NotFound();
        }

        var rooms = new List<SavedRoomRecord>();
        string? cursor = null;
        for (var pages = 0; pages < MaxPages; pages++)
        {
            var page = await saved.SavedListingsAsync(ticket.UserId, cursor, cancellationToken).ConfigureAwait(false);
            rooms.AddRange(page.Items.Select(i => new SavedRoomRecord(i.ListingId, i.SavedAt, i.Item is not null)));
            cursor = page.NextCursor;
            if (cursor is null)
            {
                var searches = await saved.SavedSearchesAsync(ticket.UserId, cancellationToken).ConfigureAwait(false);
                return TypedResults.Ok(new SavedItemsResponse(rooms, [.. searches.Select(SavedSearchResponse.From)]));
            }
        }

        throw new InvalidOperationException("The list of saved rooms did not end."); // an error, never a shortened list
    }
}

/// <summary>Without the ad itself, which is someone else's: the person's own data is that and when they saved it.</summary>
internal sealed record SavedRoomRecord(Guid ListingId, DateTimeOffset SavedAt, bool Available);

internal sealed record SavedItemsResponse(IReadOnlyList<SavedRoomRecord> SavedRooms, IReadOnlyList<SavedSearchResponse> SavedSearches);
