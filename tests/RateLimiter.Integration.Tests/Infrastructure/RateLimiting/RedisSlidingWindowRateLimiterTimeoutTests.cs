using RateLimiter.Core.RateLimiting;
using RateLimiter.Infrastructure.RateLimiting;
using StackExchange.Redis;

namespace RateLimiter.Integration.Tests.Infrastructure.RateLimiting;

// Pausing the shared Redis would make parallel tests time out, so this collection runs alone.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RedisPauseCollection
{
    public const string Name = "Redis pause";
}

[Collection(RedisPauseCollection.Name)]
public sealed class RedisSlidingWindowRateLimiterTimeoutTests(RedisFixture redis)
{
    [Fact]
    public async Task AcquireAsync_ThrowsRateLimiterUnavailableException_WhenRedisTimesOut()
    {
        var limiterOptions = ConfigurationOptions.Parse(redis.ConnectionString);
        limiterOptions.AsyncTimeout = 200;
        limiterOptions.SyncTimeout = 200;
        var adminOptions = ConfigurationOptions.Parse(redis.ConnectionString);
        adminOptions.AllowAdmin = true;

        await using var limiterConnection = await ConnectionMultiplexer.ConnectAsync(limiterOptions);
        await using var adminConnection = await ConnectionMultiplexer.ConnectAsync(adminOptions);
        var limiter = new RedisSlidingWindowRateLimiter(limiterConnection);
        var admin = adminConnection.GetDatabase();

        // WRITE mode blocks EVAL but still lets CLIENT UNPAUSE through; the pause also ends by itself.
        await admin.ExecuteAsync("CLIENT", "PAUSE", "3000", "WRITE");
        try
        {
            var exception = await Assert.ThrowsAsync<RateLimiterUnavailableException>(() =>
                limiter.AcquireAsync($"test-{Guid.NewGuid():N}", new RateLimitPolicy(5, TimeSpan.FromSeconds(10)), TestContext.Current.CancellationToken));

            Assert.IsType<RedisTimeoutException>(exception.InnerException);
        }
        finally
        {
            await admin.ExecuteAsync("CLIENT", "UNPAUSE");
        }
    }
}
