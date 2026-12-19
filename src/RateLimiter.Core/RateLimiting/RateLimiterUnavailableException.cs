namespace RateLimiter.Core.RateLimiting;

/// <summary>The rate limiter's backing store is unreachable, so no decision could be made.</summary>
public sealed class RateLimiterUnavailableException(string message, Exception innerException)
    : Exception(message, innerException);
