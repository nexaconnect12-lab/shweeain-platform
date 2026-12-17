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

        public Task<long> CountAsync(SearchFilter filter, DateTimeOffset asOf, CancellationToken cancellationToken) => Task.FromResult(7L);
    }
}
