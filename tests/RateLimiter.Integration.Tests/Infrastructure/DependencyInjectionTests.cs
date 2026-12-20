using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RateLimiter.Core.RateLimiting;
using RateLimiter.Infrastructure;
using RateLimiter.Infrastructure.RateLimiting;

namespace RateLimiter.Integration.Tests.Infrastructure;

public sealed class DependencyInjectionTests(RedisFixture redis)
{
    [Fact]
    public async Task AddRateLimiterInfrastructure_RegistersSingletonRedisLimiter_WhenConnectionStringIsConfigured()
    {
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["ApiKeys:0:Key"] = "free-001",
            ["ApiKeys:0:Plan"] = "Free",
            ["ConnectionStrings:Redis"] = redis.ConnectionString,
        });
        var services = new ServiceCollection();

        services.AddRateLimiterInfrastructure(configuration);

        await using var provider = services.BuildServiceProvider();
        var limiter = provider.GetRequiredService<IRateLimiter>();
        Assert.IsType<RedisSlidingWindowRateLimiter>(limiter);
        Assert.Same(limiter, provider.GetRequiredService<IRateLimiter>());

        var result = await limiter.AcquireAsync($"test-{Guid.NewGuid():N}", new RateLimitPolicy(1, TimeSpan.FromSeconds(10)), TestContext.Current.CancellationToken);
        Assert.True(result.IsAllowed);
    }

    private static IConfiguration BuildConfiguration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
