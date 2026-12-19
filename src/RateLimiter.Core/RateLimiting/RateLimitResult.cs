namespace RateLimiter.Core.RateLimiting;

/// <summary>Outcome of one rate-limit check.</summary>
/// <param name="IsAllowed">Whether the request may proceed.</param>
/// <param name="Limit">Budget for the window.</param>
/// <param name="Remaining">Requests still available in the window; 0 when rejected.</param>
/// <param name="RetryAfter">Time until a retry can succeed; zero when allowed.</param>
public sealed record RateLimitResult(bool IsAllowed, int Limit, int Remaining, TimeSpan RetryAfter);
