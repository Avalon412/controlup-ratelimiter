using RateLimiter.Core.ApiKeys;
using RateLimiter.Core.RateLimiting;

namespace RateLimiter.Core.Tests.RateLimiting;

public sealed class RateLimitPolicyTests
{
    [Theory]
    [InlineData(Plan.Free, 10)]
    [InlineData(Plan.Pro, 100)]
    public void ForPlan_returns_the_plan_limit_per_one_second(Plan plan, int expectedLimit)
    {
        var policy = RateLimitPolicy.ForPlan(plan);

        Assert.Equal(expectedLimit, policy.PermitLimit);
        Assert.Equal(TimeSpan.FromSeconds(1), policy.Window);
    }

    [Fact]
    public void ForPlan_throws_for_an_undefined_plan()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RateLimitPolicy.ForPlan((Plan)99));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_rejects_non_positive_limit(int limit)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RateLimitPolicy(limit, TimeSpan.FromSeconds(1)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1000)]
    [InlineData(0.5)]
    public void Constructor_rejects_window_shorter_than_one_millisecond(double milliseconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RateLimitPolicy(1, TimeSpan.FromMilliseconds(milliseconds)));
    }
}
