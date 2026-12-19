using Testcontainers.Redis;

[assembly: AssemblyFixture(typeof(RateLimiter.Integration.Tests.Infrastructure.RedisFixture))]

namespace RateLimiter.Integration.Tests.Infrastructure;

/// <summary>One Redis container shared by all tests in the assembly.</summary>
public sealed class RedisFixture : IAsyncLifetime
{
    private readonly RedisContainer _container = new RedisBuilder("redis:7-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
