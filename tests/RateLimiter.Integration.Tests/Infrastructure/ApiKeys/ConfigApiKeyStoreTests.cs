using RateLimiter.Core.ApiKeys;
using RateLimiter.Infrastructure.ApiKeys;

namespace RateLimiter.Integration.Tests.Infrastructure.ApiKeys;

public sealed class ConfigApiKeyStoreTests
{
    private static readonly ApiKeyInfo Free = new("free-001", Plan.Free);
    private static readonly ApiKeyInfo Pro = new("pro-001", Plan.Pro);

    [Fact]
    public void Find_returns_info_for_known_key()
    {
        var store = new ConfigApiKeyStore([Free, Pro]);

        Assert.Equal(Free, store.Find("free-001"));
        Assert.Equal(Pro, store.Find("pro-001"));
    }

    [Fact]
    public void Find_returns_null_for_unknown_key()
    {
        var store = new ConfigApiKeyStore([Free]);

        Assert.Null(store.Find("pro-001"));
    }

    [Fact]
    public void Find_is_case_sensitive()
    {
        var store = new ConfigApiKeyStore([Free]);

        Assert.Null(store.Find("FREE-001"));
    }

    [Fact]
    public void Constructor_throws_for_empty_list()
    {
        Assert.Throws<ArgumentException>(() => new ConfigApiKeyStore([]));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Constructor_throws_for_blank_key(string key)
    {
        Assert.Throws<ArgumentException>(() => new ConfigApiKeyStore([Free, new ApiKeyInfo(key, Plan.Free)]));
    }

    [Fact]
    public void Constructor_throws_for_duplicate_key()
    {
        Assert.Throws<ArgumentException>(() => new ConfigApiKeyStore([Free, new ApiKeyInfo("free-001", Plan.Pro)]));
    }

    [Fact]
    public void Constructor_throws_for_undefined_plan()
    {
        Assert.Throws<ArgumentException>(() => new ConfigApiKeyStore([new ApiKeyInfo("bad-001", (Plan)99)]));
    }
}
