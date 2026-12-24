namespace ShweEain.Search.Infrastructure.Persistence;

// Schema "alert": the Saved Search & Alerts context hosted by the Search service (ADR-0016). Column names are the
// snake_case of the property names, as in the rest of SearchDbContext.

/// <summary>A listing a person saved (FR-TEN-01). <c>UnavailableSince</c> is set while the listing is not live.</summary>
public sealed class SavedListingRow
{
    public Guid UserId { get; set; }
    public Guid ListingId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public DateTimeOffset? UnavailableSince { get; set; }
}

/// <summary>A named saved search (FR-SRCH-17). <c>Filter</c> is the normalised SearchFilter v1 JSON.</summary>
public sealed class SavedSearchRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Filter { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public string? PriceBasis { get; set; }
    public decimal? PriceMax { get; set; }
    public double? PostalLatitude { get; set; }
    public double? PostalLongitude { get; set; }
    public string Frequency { get; set; } = string.Empty;
    public bool AlertsEnabled { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A listing that became visible and waits for the matcher.</summary>
public sealed class ListingCandidate
{
    public Guid ListingId { get; set; }
    public DateTimeOffset EnqueuedAt { get; set; }
}

/// <summary>A Room Wanted request that became active and waits for the matcher.</summary>
public sealed class WantedCandidate
{
    public Guid RequestId { get; set; }
    public DateTimeOffset EnqueuedAt { get; set; }
}

/// <summary>One alert per saved search and listing, ever (deduplication).</summary>
public sealed class AlertDelivery
{
    public Guid SavedSearchId { get; set; }
    public Guid ListingId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset DeliveredAt { get; set; }
}

/// <summary>One alert per request and advertiser, ever.</summary>
public sealed class WantedAlert
{
    public Guid RequestId { get; set; }
    public Guid AdvertiserId { get; set; }
    public Guid ListingId { get; set; }
    public DateTimeOffset DeliveredAt { get; set; }
}

/// <summary>A row of <c>alert.outbox</c>, published to <c>alert.events</c> by the outbox relay.</summary>
public sealed class AlertOutboxMessage
{
    public Guid Id { get; set; }
    public string EventType { get; set; } = string.Empty;
    public int EventVersion { get; set; }
    public Guid AggregateId { get; set; }
    public long AggregateVersion { get; set; }
    public string Priority { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public int Attempts { get; set; }
}

/// <summary>
/// A Room Wanted request replicated from <c>wanted.events</c> (schema <c>search</c>). A withdrawn request keeps its row,
/// inactive and without a filter, so a late event cannot bring it back.
/// </summary>
public sealed class WantedRequestRow
{
    public Guid RequestId { get; set; }
    public Guid OwnerId { get; set; }
    public string CountryCode { get; set; } = string.Empty;
    public string? Filter { get; set; }
    public string? PriceBasis { get; set; }
    public decimal? PriceMax { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public bool Active { get; set; }
    public long LastVersion { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
