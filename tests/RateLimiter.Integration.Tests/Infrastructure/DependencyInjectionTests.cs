using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RateLimiter.Core.ApiKeys;
using RateLimiter.Infrastructure;

namespace RateLimiter.Integration.Tests.Infrastructure;

public sealed class DependencyInjectionTests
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

    private static IConfiguration BuildConfiguration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
