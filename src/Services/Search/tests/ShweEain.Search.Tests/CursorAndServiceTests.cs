using System.Security.Cryptography;
using ShweEain.Search.Application;

namespace ShweEain.Search.Tests;

public sealed class CursorAndServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 2, 0, 0, TimeSpan.Zero);
    private static readonly SearchOptions Options = new() { DefaultCountryCode = "SG", CursorMaxAgeMinutes = 60 };
    private readonly SearchCursorProtector _protector = new(RandomNumberGenerator.GetBytes(32));

    private static SearchCursor Cursor(string hash = "h", DateTimeOffset? asOf = null) =>
        new(SearchCursorProtector.CurrentVersion, SearchValues.BestMatch, ["0.5123"], Guid.CreateVersion7(), hash, asOf ?? Now);

    [Fact]
    public void Cursors_round_trip()
    {
        var cursor = Cursor();
        Assert.True(_protector.TryUnprotect(_protector.Protect(cursor), out var back));
        Assert.Equal(cursor.LastId, back!.LastId);
        Assert.Equal(cursor.Keys, back.Keys);
        Assert.Equal(cursor.AsOf, back.AsOf);
    }

    [Fact]
    public void Tampered_or_foreign_cursors_are_rejected()
    {
        var token = _protector.Protect(Cursor());
        var dot = token.IndexOf('.', StringComparison.Ordinal);
        var otherPayload = _protector.Protect(Cursor(hash: "other"))[..token.IndexOf('.', StringComparison.Ordinal)];
        var foreign = new SearchCursorProtector(RandomNumberGenerator.GetBytes(32)).Protect(Cursor());

        Assert.False(_protector.TryUnprotect(otherPayload + token[dot..], out _));
        Assert.False(_protector.TryUnprotect(token[..^2] + (token[^2] == 'A' ? "BB" : "AA"), out _));
        Assert.False(_protector.TryUnprotect(foreign, out _));
        Assert.False(_protector.TryUnprotect("not-a-cursor", out _));
        Assert.False(_protector.TryUnprotect(new string('a', 5000), out _));
        Assert.Throws<ArgumentException>(() => new SearchCursorProtector(new byte[16]));
    }

    [Fact]
    public async Task Next_cursor_carries_the_reference_time_and_only_exists_when_more_rows_exist()
    {
        var model = new FakeReadModel { HasMore = true };
        var clock = new ManualClock(Now);
        var service = new SearchService(model, Options, _protector, clock);

        var first = await service.SearchAsync(new SearchFilter(), null, 2, CancellationToken.None);
        Assert.Equal(SearchOutcome.Ok, first.Outcome);
        Assert.NotNull(first.Page!.NextCursor);
        Assert.Equal(2, model.LastQuery!.Limit);

        clock.Now = Now.AddMinutes(10);
        model.HasMore = false;
        var second = await service.SearchAsync(new SearchFilter(), first.Page.NextCursor, 2, CancellationToken.None);
        Assert.Equal(SearchOutcome.Ok, second.Outcome);
        Assert.Equal(Now, model.LastQuery.AsOf);
        Assert.Equal(model.LastId, model.LastQuery.After!.LastId);
        Assert.Null(second.Page!.NextCursor);
    }

    [Fact]
    public async Task A_cursor_is_valid_only_for_its_filter_and_for_a_limited_time()
    {
        var model = new FakeReadModel { HasMore = true };
        var clock = new ManualClock(Now);
        var service = new SearchService(model, Options, _protector, clock);
        var cursor = (await service.SearchAsync(new SearchFilter { RoomTypes = ["master"] }, null, null, CancellationToken.None)).Page!.NextCursor;

        var otherFilter = await service.SearchAsync(new SearchFilter { RoomTypes = ["common"] }, cursor, null, CancellationToken.None);
        var otherSort = await service.SearchAsync(new SearchFilter { RoomTypes = ["master"], Sort = SearchValues.Latest }, cursor, null, CancellationToken.None);
        clock.Now = Now.AddMinutes(61);
        var expired = await service.SearchAsync(new SearchFilter { RoomTypes = ["master"] }, cursor, null, CancellationToken.None);

        Assert.Equal(SearchOutcome.InvalidCursor, otherFilter.Outcome);
        Assert.Equal(SearchOutcome.InvalidCursor, otherSort.Outcome);
        Assert.Equal(SearchOutcome.StaleCursor, expired.Outcome);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public async Task Page_size_is_bounded_by_configuration(int size)
    {
        var service = new SearchService(new FakeReadModel(), Options, _protector, new ManualClock(Now));
        var result = await service.SearchAsync(new SearchFilter(), null, size, CancellationToken.None);
        Assert.Equal(SearchOutcome.InvalidFilter, result.Outcome);
        Assert.Contains("pageSize", result.Errors!.Keys);
    }

    [Fact]
    public async Task Count_validates_the_same_filter()
    {
        var service = new SearchService(new FakeReadModel(), Options, _protector, new ManualClock(Now));
        Assert.Equal(SearchOutcome.InvalidFilter, (await service.CountAsync(new SearchFilter { Price = new PriceFilter { Min = 1 } }, CancellationToken.None)).Outcome);
        Assert.Equal(7, (await service.CountAsync(new SearchFilter(), CancellationToken.None)).Count);
    }

    [Fact]
    public async Task Unknown_stations_or_postal_codes_are_rejected_and_resolved_points_reach_the_read_model()
    {
        var model = new FakeReadModel();
        var service = new SearchService(model, Options, _protector, new ManualClock(Now));

        var unknown = await service.SearchAsync(new SearchFilter { Location = new LocationFilter { Stations = [404] } }, null, null, CancellationToken.None);
        Assert.Equal(SearchOutcome.InvalidFilter, unknown.Outcome);
        Assert.Contains("location.stations", unknown.Errors!.Keys);
        Assert.Contains("location.stations", (await service.CountAsync(new SearchFilter { Location = new LocationFilter { Stations = [404] } }, CancellationToken.None)).Errors!.Keys);

        var postal = await service.SearchAsync(new SearchFilter { Location = new LocationFilter { PostalCode = "990 001" } }, null, null, CancellationToken.None);
        Assert.Equal(SearchOutcome.Ok, postal.Outcome);
        Assert.Equal(1.3, model.LastQuery!.Location.PostalLatitude);
        Assert.Equal(new DateOnly(2026, 12, 17), model.LastQuery.Location.Today);

        // 17:00 UTC is already 01:00 the next day in Singapore: station opening dates use the configured local date.
        var evening = new SearchService(model, Options, _protector, new ManualClock(new DateTimeOffset(2026, 12, 17, 17, 0, 0, TimeSpan.Zero)));
        await evening.SearchAsync(new SearchFilter(), null, null, CancellationToken.None);
        Assert.Equal(new DateOnly(2026, 12, 18), model.LastQuery.Location.Today);
    }

    [Fact]
    public async Task Station_suggestions_validate_their_input()
    {
        var service = new TransitService(new EmptyDirectory(), Options, new ManualClock(Now));
        Assert.Null(await service.SuggestStationsAsync("SG", " ", null, CancellationToken.None));
        Assert.Null(await service.SuggestStationsAsync("SG", new string('a', 41), null, CancellationToken.None));
        Assert.Null(await service.SuggestStationsAsync("SG", "a\u0000", null, CancellationToken.None));
        Assert.Null(await service.SuggestStationsAsync("sg", "Olive", null, CancellationToken.None));
        Assert.Null(await service.SuggestStationsAsync("SG", "Olive", 21, CancellationToken.None));
        Assert.NotNull(await service.SuggestStationsAsync(null, "Olive", 5, CancellationToken.None));
    }

    private sealed class EmptyDirectory : ITransitDirectory
    {
        public Task<IReadOnlyList<StationSuggestion>> SuggestStationsAsync(string countryCode, string query, DateOnly today, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StationSuggestion>>([]);

        public Task<IReadOnlyList<TransitLineSummary>> ListLinesAsync(string countryCode, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TransitLineSummary>>([]);

        public Task<IReadOnlyList<AreaSummary>> ListAreasAsync(string countryCode, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AreaSummary>>([]);

        public Task<IReadOnlyList<StationSuggestion>> ListStationsAsync(string countryCode, DateOnly today, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StationSuggestion>>([]);
    }

    internal sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeReadModel : ISearchReadModel
    {
        public bool HasMore { get; set; }

        public Guid LastId { get; } = Guid.CreateVersion7();

        public ReadModelQuery? LastQuery { get; private set; }

        public Task<ReadModelPage> QueryAsync(ReadModelQuery query, CancellationToken cancellationToken)
        {
            LastQuery = query;
            return Task.FromResult(new ReadModelPage([], HasMore ? ["0.5"] : null, HasMore ? LastId : null, HasMore));
        }

        public Task<long> CountAsync(SearchFilter filter, DateTimeOffset asOf, ResolvedLocation location, CancellationToken cancellationToken) => Task.FromResult(7L);

        /// <summary>Station 404 is the only unknown ID; postal code 990001 resolves.</summary>
        public Task<LocationResolution> ResolveLocationAsync(string countryCode, LocationFilter location, DateOnly today, CancellationToken cancellationToken)
        {
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (location.Stations?.Contains(404) == true)
            {
                errors["location.stations"] = ["Contains a station that does not exist or is not open."];
            }

            return Task.FromResult(location.PostalCode == "990001"
                ? new LocationResolution(errors, 1.3, 103.76)
                : new LocationResolution(errors, null, null));
        }
    }
}
