using System.ComponentModel.DataAnnotations;
using Npgsql;
using RabbitMQ.Client;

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

    /// <summary>
    /// Optional role set at session start (<c>SET ROLE</c>). The migrator logs in as <c>shweeain_migrator</c> and acts
    /// as <c>shweeain_owner</c>, so the objects it creates belong to the owner role (DATABASE_DESIGN.md §1).
    /// </summary>
    [RegularExpression("^[a-z_][a-z0-9_]{0,62}$")] public string? SessionRole { get; set; }

    public string BuildConnectionString(string applicationName)
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = Host,
            Port = Port,
            Database = Database,
            Username = Username,
            Password = Password,
            Timeout = ConnectTimeoutSeconds,
            ApplicationName = applicationName,
        };
        if (!string.IsNullOrEmpty(SessionRole))
        {
            builder.Options = $"-c role={SessionRole}";
        }

        return builder.ConnectionString;
    }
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

    public ConnectionFactory CreateConnectionFactory(string clientName, bool recover) => new()
    {
        HostName = Host,
        Port = Port,
        VirtualHost = VirtualHost,
        UserName = Username,
        Password = Password,
        ClientProvidedName = clientName,
        RequestedConnectionTimeout = TimeSpan.FromSeconds(ConnectTimeoutSeconds),
        AutomaticRecoveryEnabled = recover,
        TopologyRecoveryEnabled = recover,
    };
}

public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    [Required] public string Host { get; set; } = string.Empty;
    [Range(1, 65535)] public int Port { get; set; }
    [Required] public string Password { get; set; } = string.Empty;
    [Range(1, 60)] public int ConnectTimeoutSeconds { get; set; } = 3;
}
