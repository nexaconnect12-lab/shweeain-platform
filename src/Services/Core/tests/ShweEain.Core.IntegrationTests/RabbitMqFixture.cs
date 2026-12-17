using System.Security.Cryptography;
using Testcontainers.RabbitMq;

namespace ShweEain.Core.IntegrationTests;

/// <summary>One RabbitMQ container per test run (same image tag as infrastructure/docker/docker-compose.yml).</summary>
public sealed class RabbitMqFixture : IAsyncLifetime
{
    public const string Image = "rabbitmq:4.3.4-management";

    private RabbitMqContainer? _container;

    public string Username { get; } = "test";

    public string Password { get; } = "test-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public string Host => _container!.Hostname;

    public int Port => _container!.GetMappedPublicPort(RabbitMqBuilder.RabbitMqPort);

    public IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["RabbitMq:Host"] = Host,
        ["RabbitMq:Port"] = Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["RabbitMq:VirtualHost"] = "/",
        ["RabbitMq:Username"] = Username,
        ["RabbitMq:Password"] = Password,
    };

    public async Task InitializeAsync()
    {
        _container = new RabbitMqBuilder(Image).WithUsername(Username).WithPassword(Password).Build();
        await _container.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}
