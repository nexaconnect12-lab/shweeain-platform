using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Infrastructure;

namespace ShweEain.BuildingBlocks.Tests;

public sealed class InfrastructureOptionsTests
{
    private static Dictionary<string, string?> ValidPostgres() => new()
    {
        ["Postgres:Host"] = "localhost",
        ["Postgres:Port"] = "55432",
        ["Postgres:Database"] = "shweeain",
        ["Postgres:Username"] = "app",
        ["Postgres:Password"] = "test-only",
    };

    [Fact]
    public async Task Service_does_not_start_when_the_postgres_password_is_missing()
    {
        var settings = ValidPostgres();
        settings.Remove("Postgres:Password");

        var ex = await Assert.ThrowsAsync<OptionsValidationException>(() => TestHostFactory.StartAsync(configureBuilder: builder =>
        {
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddPostgres();
        }));

        Assert.Contains("Password", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("70000")]
    public async Task Service_does_not_start_with_an_invalid_port(string port)
    {
        var settings = ValidPostgres();
        settings["Postgres:Port"] = port;

        await Assert.ThrowsAsync<OptionsValidationException>(() => TestHostFactory.StartAsync(configureBuilder: builder =>
        {
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddPostgres();
        }));
    }

    [Fact]
    public async Task Service_starts_with_complete_settings_without_connecting_to_postgres()
    {
        // Start-up must not depend on the database being up; only /health/ready reports it.
        await using var app = await TestHostFactory.StartAsync(configureBuilder: builder =>
        {
            builder.Configuration.AddInMemoryCollection(ValidPostgres());
            builder.AddPostgres();
        });

        Assert.NotNull(app);
    }

    [Fact]
    public void Postgres_connection_string_contains_the_configured_values()
    {
        var options = new PostgresOptions
        {
            Host = "db",
            Port = 5432,
            Database = "shweeain",
            Username = "app",
            Password = "test-only",
            ConnectTimeoutSeconds = 7,
        };

        var cs = options.BuildConnectionString("shweeain-tests");

        Assert.Contains("Host=db", cs, StringComparison.Ordinal);
        Assert.Contains("Port=5432", cs, StringComparison.Ordinal);
        Assert.Contains("Database=shweeain", cs, StringComparison.Ordinal);
        Assert.Contains("Timeout=7", cs, StringComparison.Ordinal);
        Assert.Contains("Application Name=shweeain-tests", cs, StringComparison.Ordinal);
    }
}
