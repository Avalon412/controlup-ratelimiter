using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RateLimiter.Core.ApiKeys;

namespace RateLimiter.Integration.Tests.Web;

public sealed class ApiKeysSeedTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const int KeysPerPlan = 50;

    [Fact]
    public void Seed_contains_fifty_free_and_fifty_pro_keys()
    {
        var store = factory.Services.GetRequiredService<IApiKeyStore>();

        for (var i = 1; i <= KeysPerPlan; i++)
        {
            Assert.Equal(Plan.Free, store.Find($"free-{i:D3}")?.Plan);
            Assert.Equal(Plan.Pro, store.Find($"pro-{i:D3}")?.Plan);
        }
    }

    [Theory]
    [InlineData("free-051")]
    [InlineData("pro-051")]
    public void Seed_has_no_keys_beyond_the_fiftieth(string apiKey)
    {
        var store = factory.Services.GetRequiredService<IApiKeyStore>();

        Assert.Null(store.Find(apiKey));
    }
}
