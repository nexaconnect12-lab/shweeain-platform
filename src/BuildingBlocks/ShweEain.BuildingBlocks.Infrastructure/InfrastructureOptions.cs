using System.ComponentModel.DataAnnotations;
using Npgsql;

namespace ShweEain.BuildingBlocks.Infrastructure;

// Connection settings are configuration only (CLAUDE.md §2). Locally they come from appsettings.Development.json
// (host, port, user) plus user-secrets or environment variables for passwords; in containers, from environment
// variables such as Postgres__Password. Nothing here has a default host or password.

public sealed class PostgresOptions
{
    public const string SectionName = "Postgres";

    [Required] public string Host { get; set; } = string.Empty;
    [Range(1, 65535)] public int Port { get; set; }
    [Required] public string Database { get; set; } = string.Empty;
    [Required] public string Username { get; set; } = string.Empty;
    [Required] public string Password { get; set; } = string.Empty;
    [Range(1, 60)] public int ConnectTimeoutSeconds { get; set; } = 5;

    public string BuildConnectionString(string applicationName) => new NpgsqlConnectionStringBuilder
    {
        Host = Host,
        Port = Port,
        Database = Database,
        Username = Username,
        Password = Password,
        Timeout = ConnectTimeoutSeconds,
        ApplicationName = applicationName,
    }.ConnectionString;
}

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    [Required] public string Host { get; set; } = string.Empty;
    [Range(1, 65535)] public int Port { get; set; }
    [Required] public string VirtualHost { get; set; } = "/";
    [Required] public string Username { get; set; } = string.Empty;
    [Required] public string Password { get; set; } = string.Empty;
    [Range(1, 60)] public int ConnectTimeoutSeconds { get; set; } = 5;
}

public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    [Required] public string Host { get; set; } = string.Empty;
    [Range(1, 65535)] public int Port { get; set; }
    [Required] public string Password { get; set; } = string.Empty;
    [Range(1, 60)] public int ConnectTimeoutSeconds { get; set; } = 3;
}
