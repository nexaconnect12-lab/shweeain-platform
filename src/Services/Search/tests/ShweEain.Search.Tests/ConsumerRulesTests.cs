using Npgsql;
using RabbitMQ.Client;
using ShweEain.Search.Infrastructure;

namespace ShweEain.Search.Tests;

/// <summary>How the indexer classifies failures and reads its (untrusted) retry header.</summary>
public sealed class ConsumerRulesTests
{
    private static BasicProperties WithRetry(object? value) => new() { Headers = new Dictionary<string, object?> { ["x-shweeain-retry"] = value } };

    [Theory]
    [InlineData(2, 2)]
    [InlineData(2L, 2)]
    [InlineData((short)1, 1)]
    [InlineData((byte)3, 3)]
    [InlineData(-4, 0)]
    [InlineData(long.MaxValue, 5)]
    [InlineData("4", 0)]
    [InlineData(null, 0)]
    public void Retry_header_counts_only_integers_clamped_to_the_budget(object? header, int expected) =>
        Assert.Equal(expected, ListingEventConsumer.RetryCount(WithRetry(header), budget: 5));

    [Fact]
    public void Missing_headers_count_as_no_retries()
    {
        Assert.Equal(0, ListingEventConsumer.RetryCount(new BasicProperties(), budget: 5));
        Assert.Equal(0, ListingEventConsumer.RetryCount(WithRetry(new byte[] { 0x39, 0x39 }), budget: 5));
    }

    [Fact]
    public void Data_errors_are_permanent_and_outages_are_infrastructure()
    {
        var check = new InvalidOperationException("wrapped", new PostgresException("violates check", "ERROR", "ERROR", "23514"));
        Assert.True(FailureKind.IsPermanent(check));
        Assert.True(FailureKind.IsPermanent(new OverflowException()));
        Assert.False(FailureKind.IsPermanent(new PostgresException("deadlock", "ERROR", "ERROR", "40P01")));
        Assert.Equal("postgres:23514", FailureKind.Describe(check));
        Assert.Equal("InvalidOperationException", FailureKind.Describe(new InvalidOperationException("secret text")));

        Assert.True(FailureKind.IsInfrastructure(new TimeoutException()));
        Assert.True(FailureKind.IsInfrastructure(new NpgsqlException("down", new System.Net.Sockets.SocketException())));
        Assert.False(FailureKind.IsInfrastructure(new InvalidOperationException()));
    }
}
