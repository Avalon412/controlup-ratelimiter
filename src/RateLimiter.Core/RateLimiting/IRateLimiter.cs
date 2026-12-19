namespace RateLimiter.Core.RateLimiting;

public interface IRateLimiter
{
    /// <summary>Records one attempt for <paramref name="apiKey"/> and reports whether it fits the policy.</summary>
    /// <exception cref="RateLimiterUnavailableException">The backing store could not be reached.</exception>
    Task<RateLimitResult> AcquireAsync(string apiKey, RateLimitPolicy policy, CancellationToken cancellationToken);
}
