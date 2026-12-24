using System.Text.Json;

namespace ShweEain.Search.Application;

// Consumer-side contract of the Wanted events (exchange wanted.events, ADR-0016). Search keeps the active Room Wanted
// requests with their criteria as a SearchFilter, so matching runs through the search predicate builder. The owner ID
// is kept for blocks and alerts only and is never returned by an endpoint.

public sealed record WantedEventEnvelope(
    Guid EventId,
    string EventType,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid AggregateId,
    long AggregateVersion,
    string? CorrelationId,
    string Priority,
    JsonElement Data);

public sealed record WantedPublishedContract(Guid RequestId, Guid OwnerId, string CountryCode, DateTimeOffset PublishedAt, DateTimeOffset ExpiresAt, SearchFilter Filter);

public sealed record WantedWithdrawnContract(Guid RequestId);

/// <summary>A request as the matcher needs it.</summary>
public sealed record WantedReplica(Guid RequestId, Guid OwnerId, string CountryCode, DateTimeOffset PublishedAt, DateTimeOffset ExpiresAt, SearchFilter Filter, string? PriceBasis, decimal? PriceMax);

/// <summary>Writes <c>search.wanted_request</c>; each write applies only if its version is newer than the stored one.</summary>
public interface IWantedReplicaWriter
{
    /// <summary>Stores an active request. A request that was not active before is queued for advertiser alerts.</summary>
    Task<IndexOutcome> UpsertAsync(WantedReplica request, long version, CancellationToken cancellationToken);

    Task<IndexOutcome> WithdrawAsync(Guid requestId, long version, CancellationToken cancellationToken);
}

public sealed class InvalidWantedEventException : Exception
{
    public InvalidWantedEventException()
    {
    }

    public InvalidWantedEventException(string message)
        : base(message)
    {
    }

    public InvalidWantedEventException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class WantedEventProcessor(IWantedReplicaWriter writer, SearchOptions options)
{
    public const string Published = "wanted.request_published";
    public const string Withdrawn = "wanted.request_withdrawn";

    public static readonly IReadOnlySet<string> Events = new HashSet<string>(StringComparer.Ordinal) { Published, Withdrawn };

    private static readonly JsonSerializerOptions Json = new(SearchJson.Options)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <exception cref="InvalidWantedEventException">The message is malformed or its filter breaks the search contract.</exception>
    public async Task<IndexOutcome> HandleAsync(ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        WantedEventEnvelope envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<WantedEventEnvelope>(body.Span, Json) ?? throw new InvalidWantedEventException("Empty message.");
        }
        catch (JsonException ex)
        {
            throw new InvalidWantedEventException("Not a wanted event envelope.", ex);
        }

        if (!Events.Contains(envelope.EventType) || envelope.EventVersion != 1)
        {
            return IndexOutcome.Ignored;
        }

        Check(envelope.AggregateId != Guid.Empty && envelope.AggregateVersion > 0, "aggregate");
        if (envelope.EventType == Withdrawn)
        {
            var withdrawn = Data<WantedWithdrawnContract>(envelope);
            Check(withdrawn.RequestId == envelope.AggregateId, "requestId");
            return await writer.WithdrawAsync(withdrawn.RequestId, envelope.AggregateVersion, cancellationToken).ConfigureAwait(false);
        }

        var data = Data<WantedPublishedContract>(envelope);
        Check(data.RequestId == envelope.AggregateId, "requestId");
        Check(data.OwnerId != Guid.Empty, "ownerId");
        Check(data.ExpiresAt > data.PublishedAt, "expiresAt");
        var filter = data.Filter with { Country = data.Filter.Country ?? data.CountryCode, Sort = null, Keywords = null, ExcludeViewed = null };
        Check(filter.Country == data.CountryCode, "countryCode");
        var errors = SearchFilterValidator.Validate(filter, options);
        if (errors.Count > 0)
        {
            throw new InvalidWantedEventException("The request's filter is invalid: " + string.Join(", ", errors.Keys));
        }

        var normalized = SearchFilterValidator.Normalize(filter, options) with { Sort = null };
        return await writer.UpsertAsync(
            new WantedReplica(data.RequestId, data.OwnerId, data.CountryCode, data.PublishedAt, data.ExpiresAt, normalized, normalized.Price?.Basis, normalized.Price?.Max),
            envelope.AggregateVersion,
            cancellationToken).ConfigureAwait(false);
    }

    private static T Data<T>(WantedEventEnvelope envelope)
    {
        try
        {
            return envelope.Data.Deserialize<T>(Json) ?? throw new InvalidWantedEventException("Missing data.");
        }
        catch (JsonException ex)
        {
            throw new InvalidWantedEventException("Malformed data of " + envelope.EventType + ".", ex);
        }
    }

    private static void Check(bool condition, string field)
    {
        if (!condition)
        {
            throw new InvalidWantedEventException("Invalid " + field + ".");
        }
    }
}

/// <summary>Requests that fit a listing (ADR-0016): the request filters run against the listing, newest request first.</summary>
public interface IWantedMatchQuery
{
    /// <summary>
    /// IDs of active requests that fit <paramref name="listingId"/>, at most <c>Alerts:WantedMatchLimit</c>; null when the
    /// listing is not live or is not <paramref name="advertiserId"/>'s. Leaves out the advertiser's own requests and
    /// requests of people either side blocked.
    /// </summary>
    Task<IReadOnlyList<Guid>?> MatchListingAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken);
}
