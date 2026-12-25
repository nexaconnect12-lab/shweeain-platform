using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Infrastructure;

namespace ShweEain.BuildingBlocks.Tests;

/// <summary>What a caller and a log reader must never see when something goes wrong (K-20).</summary>
public sealed class ErrorResponseTests
{
    private const string Secret = "do-not-leak-7f3a";

    [Fact]
    public async Task An_unhandled_error_in_production_answers_problem_details_without_its_message_or_type()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.AddServiceDefaults("test");
        await using var app = builder.Build();
        app.UseServiceDefaults();
        app.MapGet("/fail", IResult () => throw new InvalidOperationException("Host=db.internal;Password=" + Secret));
        await app.StartAsync();

        using var response = await app.GetTestClient().GetAsync(new Uri("/fail", UriKind.Relative));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(Secret, body, StringComparison.Ordinal);
        Assert.DoesNotContain("db.internal", body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ErrorResponseTests", body, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(body);
        Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty("correlationId").GetString())); // to find it in the logs
    }

    [Fact]
    public async Task Failing_database_and_broker_connections_never_write_the_passwords_to_the_log()
    {
        using var log = new CapturedLog();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Logging.SetMinimumLevel(LogLevel.Trace).AddProvider(log);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Postgres:Host"] = "127.0.0.1", ["Postgres:Port"] = "1", ["Postgres:Database"] = "shweeain", ["Postgres:Username"] = "app", ["Postgres:Password"] = Secret,
            ["RabbitMq:Host"] = "127.0.0.1", ["RabbitMq:Port"] = "1", ["RabbitMq:VirtualHost"] = "/", ["RabbitMq:Username"] = "app", ["RabbitMq:Password"] = Secret,
        });
        builder.AddServiceDefaults("test");
        builder.AddPostgres();
        builder.AddRabbitMq();
        await using var app = builder.Build();
        app.UseServiceDefaults();
        await app.StartAsync();

        using var response = await app.GetTestClient().GetAsync(new Uri(ServiceDefaultsExtensions.ReadyPath, UriKind.Relative));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains(log.Lines, l => l.Contains("postgres", StringComparison.OrdinalIgnoreCase)); // the failures were logged
        Assert.DoesNotContain(log.Lines, l => l.Contains(Secret, StringComparison.Ordinal));
    }

    private sealed class CapturedLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Enqueue(formatter(state, exception) + " " + exception);

        public void Dispose()
        {
        }
    }
}
