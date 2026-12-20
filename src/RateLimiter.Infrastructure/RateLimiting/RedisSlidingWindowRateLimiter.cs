using RateLimiter.Core.RateLimiting;
using StackExchange.Redis;

namespace RateLimiter.Infrastructure.RateLimiting;

/// <summary>Distributed sliding-log limiter; the whole check runs as one atomic Lua script in Redis.</summary>
public sealed class RedisSlidingWindowRateLimiter(IConnectionMultiplexer redis) : IRateLimiter
{
    private static readonly string Script = LoadScript();

    public async Task<RateLimitResult> AcquireAsync(string apiKey, RateLimitPolicy policy, CancellationToken cancellationToken)
    {
        RedisKey[] keys = [$"ratelimit:{apiKey}"];
        RedisValue[] values = [policy.PermitLimit, policy.Window.Ticks / TimeSpan.TicksPerMicrosecond, Guid.NewGuid().ToString("N")];

        try
        {
            var reply = await redis.GetDatabase()
                .ScriptEvaluateAsync(Script, keys, values)
                .WaitAsync(cancellationToken);

            var parts = (long[])reply!;
            return new RateLimitResult(parts[0] == 1, policy.PermitLimit, (int)parts[1], TimeSpan.FromMilliseconds(parts[2]));
        }
        // RedisTimeoutException derives from TimeoutException, not RedisException.
        catch (Exception ex) when (ex is RedisException or RedisTimeoutException)
        {
            throw new RateLimiterUnavailableException("Redis rate limit check failed.", ex);
        }
    }

    private static string LoadScript()
    {
        using var stream = typeof(RedisSlidingWindowRateLimiter).Assembly.GetManifestResourceStream("SlidingWindow.lua")
            ?? throw new InvalidOperationException("Embedded resource SlidingWindow.lua not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
