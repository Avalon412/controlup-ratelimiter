using RateLimiter.Core.ApiKeys;
using RateLimiter.Core.RateLimiting;

namespace RateLimiter.Core.Tests.RateLimiting;

public sealed class RateLimitPolicyTests
{
    [Theory]
    [InlineData(Plan.Free, 10)]
    [InlineData(Plan.Pro, 100)]
    public void ForPlan_ReturnsPlanLimitPerOneSecond(Plan plan, int expectedLimit)
    {
        var policy = RateLimitPolicy.ForPlan(plan);

        Assert.Equal(expectedLimit, policy.PermitLimit);
        Assert.Equal(TimeSpan.FromSeconds(1), policy.Window);
    }
}
