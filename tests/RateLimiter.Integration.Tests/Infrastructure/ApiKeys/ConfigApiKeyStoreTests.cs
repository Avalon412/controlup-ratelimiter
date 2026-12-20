using RateLimiter.Core.ApiKeys;
using RateLimiter.Infrastructure.ApiKeys;

namespace RateLimiter.Integration.Tests.Infrastructure.ApiKeys;

public sealed class ConfigApiKeyStoreTests
{
    private static readonly ApiKeyInfo Free = new("free-001", Plan.Free);

    [Fact]
    public void Find_ReturnsNull_WhenKeyCaseDiffers()
    {
        var store = new ConfigApiKeyStore([Free]);

        Assert.Null(store.Find("FREE-001"));
    }

    [Fact]
    public void Constructor_Throws_WhenListIsEmpty()
    {
        Assert.Throws<ArgumentException>(() => new ConfigApiKeyStore([]));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Constructor_Throws_WhenKeyIsBlank(string key)
    {
        Assert.Throws<ArgumentException>(() => new ConfigApiKeyStore([Free, new ApiKeyInfo(key, Plan.Free)]));
    }

    [Fact]
    public void Constructor_Throws_WhenKeyIsDuplicated()
    {
        Assert.Throws<ArgumentException>(() => new ConfigApiKeyStore([Free, new ApiKeyInfo("free-001", Plan.Pro)]));
    }

    [Fact]
    public void Constructor_Throws_WhenPlanIsUndefined()
    {
        Assert.Throws<ArgumentException>(() => new ConfigApiKeyStore([new ApiKeyInfo("bad-001", (Plan)99)]));
    }
}
