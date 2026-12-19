using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RateLimiter.Core.ApiKeys;
using RateLimiter.Core.RateLimiting;
using RateLimiter.Infrastructure;
using RateLimiter.Infrastructure.RateLimiting;

namespace RateLimiter.Integration.Tests.Infrastructure;

public sealed class DependencyInjectionTests(RedisFixture redis)
{
    [Fact]
    public void Registers_singleton_store_with_plans_bound_from_strings()
    {
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["ApiKeys:0:Key"] = "free-001",
            ["ApiKeys:0:Plan"] = "Free",
            ["ApiKeys:1:Key"] = "pro-001",
            ["ApiKeys:1:Plan"] = "Pro",
        });
        var services = new ServiceCollection();

        services.AddRateLimiterInfrastructure(configuration);

        using var provider = services.BuildServiceProvider();
        var store = provider.GetRequiredService<IApiKeyStore>();
        Assert.Same(store, provider.GetRequiredService<IApiKeyStore>());
        Assert.Equal(Plan.Free, store.Find("free-001")?.Plan);
        Assert.Equal(Plan.Pro, store.Find("pro-001")?.Plan);
    }

    [Fact]
    public void Throws_during_registration_when_no_keys_are_configured()
    {
        var configuration = BuildConfiguration([]);

        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddRateLimiterInfrastructure(configuration));
    }

    [Fact]
    public async Task Registers_singleton_redis_rate_limiter_using_the_configured_connection_string()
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

    [Fact]
    public void Redis_connection_is_lazy_and_resolving_the_limiter_without_a_connection_string_fails()
    {
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["ApiKeys:0:Key"] = "free-001",
            ["ApiKeys:0:Plan"] = "Free",
        });
        var services = new ServiceCollection();

        services.AddRateLimiterInfrastructure(configuration);

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IApiKeyStore>());
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IRateLimiter>());
    }

    private static IConfiguration BuildConfiguration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
