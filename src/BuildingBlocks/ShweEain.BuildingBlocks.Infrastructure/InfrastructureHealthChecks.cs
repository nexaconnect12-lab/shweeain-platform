using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;
using RabbitMQ.Client;
using StackExchange.Redis;

namespace ShweEain.BuildingBlocks.Infrastructure;

// Readiness checks open a short-lived connection per probe. That is acceptable for Phase 03, where no service
// holds a long-lived client yet; when Phase 06+ adds pooled clients (EF Core, the outbox relay, the Redis cache),
// these checks should reuse them instead (KNOWN_ISSUES K-15).
//
// Exceptions are deliberately not caught: the health check service turns any exception into the registration's
// failure status and logs it, and HealthResponseWriter never returns exception text to callers.

internal sealed class PostgresHealthCheck(IOptions<PostgresOptions> options, IHostEnvironment environment) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(options.Value.BuildConnectionString(environment.ApplicationName));
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand("SELECT 1", connection);
        await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return HealthCheckResult.Healthy();
    }
}

internal sealed class RabbitMqHealthCheck(IOptions<RabbitMqOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        var factory = new ConnectionFactory
        {
            HostName = o.Host,
            Port = o.Port,
            VirtualHost = o.VirtualHost,
            UserName = o.Username,
            Password = o.Password,
            RequestedConnectionTimeout = TimeSpan.FromSeconds(o.ConnectTimeoutSeconds),
            AutomaticRecoveryEnabled = false,
        };

        await using var connection = await factory.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return connection.IsOpen
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus, "RabbitMQ connection is not open.");
    }
}

internal sealed class RedisHealthCheck(IOptions<RedisOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        var configuration = new ConfigurationOptions
        {
            EndPoints = { { o.Host, o.Port } },
            Password = o.Password,
            AbortOnConnectFail = true,
            ConnectTimeout = o.ConnectTimeoutSeconds * 1000,
            ConnectRetry = 0,
        };

        // StackExchange.Redis has no cancellation token on connect or ping; ConnectTimeout bounds the wait.
        await using var redis = await ConnectionMultiplexer.ConnectAsync(configuration).ConfigureAwait(false);
        await redis.GetDatabase().PingAsync().ConfigureAwait(false);
        return HealthCheckResult.Healthy();
    }
}
