namespace RateLimiter.Core.RateLimiting;

public interface IRateLimiter
{
    /// <summary>Records the request for <paramref name="apiKey"/> only if it fits the policy; rejected requests are not recorded and consume no budget.</summary>
    /// <exception cref="RateLimiterUnavailableException">The backing store could not be reached.</exception>
    Task<RateLimitResult> AcquireAsync(string apiKey, RateLimitPolicy policy, CancellationToken cancellationToken);
}
