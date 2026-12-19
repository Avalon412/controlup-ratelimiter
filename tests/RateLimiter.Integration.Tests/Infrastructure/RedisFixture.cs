using StackExchange.Redis;
using Testcontainers.Redis;

[assembly: AssemblyFixture(typeof(RateLimiter.Integration.Tests.Infrastructure.RedisFixture))]

namespace RateLimiter.Integration.Tests.Infrastructure;

/// <summary>One Redis container shared by all tests in the assembly.</summary>
public sealed class RedisFixture : IAsyncLifetime
{
    private readonly RedisContainer _container = new RedisBuilder("redis:7-alpine").Build();

    /// <summary>Connection for test assertions against Redis state.</summary>
    public IConnectionMultiplexer Connection { get; private set; } = null!;

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        Connection = await ConnectionMultiplexer.ConnectAsync(ConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        if (Connection is not null)
        {
            await Connection.DisposeAsync();
        }

        await _container.DisposeAsync();
    }
}
