using RateLimiter.Core.ApiKeys;

namespace RateLimiter.Core.RateLimiting;

/// <summary>At most <see cref="PermitLimit"/> requests in any rolling <see cref="Window"/>.</summary>
public sealed record RateLimitPolicy
{
    public RateLimitPolicy(int permitLimit, TimeSpan window)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(permitLimit);
        ArgumentOutOfRangeException.ThrowIfLessThan(window, TimeSpan.FromMilliseconds(1));

        PermitLimit = permitLimit;
        Window = window;
    }

    public int PermitLimit { get; }

    public TimeSpan Window { get; }

    public static RateLimitPolicy ForPlan(Plan plan) => plan switch
    {
        Plan.Free => new RateLimitPolicy(10, TimeSpan.FromSeconds(1)),
        Plan.Pro => new RateLimitPolicy(100, TimeSpan.FromSeconds(1)),
        _ => throw new ArgumentOutOfRangeException(nameof(plan), plan, "Unknown plan."),
    };
}
