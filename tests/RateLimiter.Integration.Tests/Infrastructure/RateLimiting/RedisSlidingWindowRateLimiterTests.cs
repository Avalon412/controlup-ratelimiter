using System.Diagnostics;
using RateLimiter.Core.RateLimiting;
using RateLimiter.Infrastructure.RateLimiting;
using StackExchange.Redis;

namespace RateLimiter.Integration.Tests.Infrastructure.RateLimiting;

public sealed class RedisSlidingWindowRateLimiterTests(RedisFixture redis) : IAsyncLifetime
{
    private static readonly TimeSpan LongWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

    private readonly List<ConnectionMultiplexer> _connections = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (var connection in _connections)
        {
            await connection.DisposeAsync();
        }
    }

    [Fact]
    public async Task AcquireAsync_AllowsExactlyLimitThenRejects_WhenBurstOnFreshKey()
    {
        var limiter = await CreateLimiterAsync();
        var policy = new RateLimitPolicy(5, LongWindow);
        var key = NewKey();

        for (var i = 0; i < 5; i++)
        {
            var allowed = await AcquireAsync(limiter, key, policy);
            Assert.True(allowed.IsAllowed);
            Assert.Equal(5, allowed.Limit);
            Assert.Equal(4 - i, allowed.Remaining);
            Assert.Equal(TimeSpan.Zero, allowed.RetryAfter);
        }

        var rejected = await AcquireAsync(limiter, key, policy);

        Assert.False(rejected.IsAllowed);
        Assert.Equal(0, rejected.Remaining);
        Assert.True(rejected.RetryAfter > TimeSpan.Zero && rejected.RetryAfter <= LongWindow, $"RetryAfter was {rejected.RetryAfter}");
    }

    [Fact]
    public async Task AcquireAsync_KeepsIndependentBudgets_WhenKeysDiffer()
    {
        var limiter = await CreateLimiterAsync();
        var policy = new RateLimitPolicy(3, LongWindow);
        var keyA = NewKey();
        var keyB = NewKey();

        await AcquireManyAsync(limiter, keyA, policy, 3);

        Assert.False((await AcquireAsync(limiter, keyA, policy)).IsAllowed);
        var other = await AcquireAsync(limiter, keyB, policy);
        Assert.True(other.IsAllowed);
        Assert.Equal(2, other.Remaining);
    }

    [Fact]
    public async Task AcquireAsync_NeverExceedsLimit_WhenParallelRequestsHitThreeInstances()
    {
        const int limit = 50;
        var limiters = new[] { await CreateLimiterAsync(), await CreateLimiterAsync(), await CreateLimiterAsync() };
        var policy = new RateLimitPolicy(limit, LongWindow);
        var key = NewKey();

        var results = await Task.WhenAll(Enumerable.Range(0, limit * 3)
            .Select(i => AcquireAsync(limiters[i % limiters.Length], key, policy)));

        Assert.Equal(limit, results.Count(r => r.IsAllowed));
        Assert.Equal(limit, await LogSizeAsync(key));
    }

    [Fact]
    public async Task AcquireAsync_FreesOnlyExpiredSlots_WhenWindowSlides()
    {
        var limiter = await CreateLimiterAsync();
        var policy = new RateLimitPolicy(10, OneSecond);
        var key = NewKey();

        await AcquireManyAsync(limiter, key, policy, 5);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await AcquireManyAsync(limiter, key, policy, 5);
        await Task.Delay(650, TestContext.Current.CancellationToken);

        // The first batch is 1.15 s old and gone; the second is 0.65 s old and still counts.
        var results = await AcquireManyAsync(limiter, key, policy, 10);

        Assert.Equal(5, results.Count(r => r.IsAllowed));
    }

    [Fact]
    public async Task AcquireAsync_CountsEarlierBudget_WhenClockSecondBoundaryPasses()
    {
        var limiter = await CreateLimiterAsync();
        var policy = new RateLimitPolicy(5, OneSecond);
        var key = NewKey();

        await WaitUntilSecondFractionAsync(0.6);
        var secondBefore = (await RedisTimeAsync()).ToUnixTimeSeconds();
        await AcquireManyAsync(limiter, key, policy, 5);

        await Task.Delay(500, TestContext.Current.CancellationToken);

        Assert.True((await RedisTimeAsync()).ToUnixTimeSeconds() > secondBefore, "A clock second boundary must have passed.");
        Assert.False((await AcquireAsync(limiter, key, policy)).IsAllowed);
    }

    [Fact]
    public async Task AcquireAsync_DoesNotConsumeBudget_WhenAttemptsAreRejected()
    {
        var limiter = await CreateLimiterAsync();
        var policy = new RateLimitPolicy(5, OneSecond);
        var key = NewKey();
        var stopwatch = Stopwatch.StartNew();

        await AcquireManyAsync(limiter, key, policy, 5);
        for (var i = 0; i < 20; i++)
        {
            Assert.False((await AcquireAsync(limiter, key, policy)).IsAllowed);
            await Task.Delay(15, TestContext.Current.CancellationToken);
        }

        Assert.Equal(5, await LogSizeAsync(key));

        var remaining = OneSecond + TimeSpan.FromMilliseconds(100) - stopwatch.Elapsed;
        await Task.Delay(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, TestContext.Current.CancellationToken);

        var results = await AcquireManyAsync(limiter, key, policy, 5);
        Assert.All(results, r => Assert.True(r.IsAllowed));
    }

    [Fact]
    public async Task AcquireAsync_AllowsNextRequest_WhenReportedRetryAfterHasElapsed()
    {
        var limiter = await CreateLimiterAsync();
        var policy = new RateLimitPolicy(5, OneSecond);
        var key = NewKey();

        await AcquireManyAsync(limiter, key, policy, 5);
        var rejected = await AcquireAsync(limiter, key, policy);
        Assert.False(rejected.IsAllowed);

        await Task.Delay(rejected.RetryAfter - TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);
        Assert.False((await AcquireAsync(limiter, key, policy)).IsAllowed);

        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.True((await AcquireAsync(limiter, key, policy)).IsAllowed);
    }

    [Fact]
    public async Task AcquireAsync_ExpiresLogKeyWithWindow()
    {
        var limiter = await CreateLimiterAsync();
        var policy = new RateLimitPolicy(5, LongWindow);
        var key = NewKey();

        await AcquireAsync(limiter, key, policy);

        var ttl = await redis.Connection.GetDatabase().KeyTimeToLiveAsync($"ratelimit:{key}");
        Assert.NotNull(ttl);
        Assert.True(ttl > TimeSpan.Zero && ttl <= LongWindow, $"TTL was {ttl}");
    }

    [Fact]
    public async Task AcquireAsync_ThrowsRateLimiterUnavailableException_WhenRedisIsUnreachable()
    {
        var options = ConfigurationOptions.Parse("localhost:1");
        options.AbortOnConnectFail = false;
        options.ConnectTimeout = 500;
        options.AsyncTimeout = 500;
        options.SyncTimeout = 500;
        var connection = await ConnectionMultiplexer.ConnectAsync(options);
        _connections.Add(connection);
        var limiter = new RedisSlidingWindowRateLimiter(connection);

        var exception = await Assert.ThrowsAsync<RateLimiterUnavailableException>(
            () => AcquireAsync(limiter, NewKey(), new RateLimitPolicy(5, LongWindow)));

        Assert.IsAssignableFrom<RedisException>(exception.InnerException);
    }

    private static string NewKey() => $"test-{Guid.NewGuid():N}";

    private static Task<RateLimitResult> AcquireAsync(IRateLimiter limiter, string key, RateLimitPolicy policy) =>
        limiter.AcquireAsync(key, policy, TestContext.Current.CancellationToken);

    private static async Task<List<RateLimitResult>> AcquireManyAsync(IRateLimiter limiter, string key, RateLimitPolicy policy, int count)
    {
        var results = new List<RateLimitResult>(count);
        for (var i = 0; i < count; i++)
        {
            results.Add(await AcquireAsync(limiter, key, policy));
        }

        return results;
    }

    private async Task<RedisSlidingWindowRateLimiter> CreateLimiterAsync()
    {
        var connection = await ConnectionMultiplexer.ConnectAsync(redis.ConnectionString);
        _connections.Add(connection);
        return new RedisSlidingWindowRateLimiter(connection);
    }

    private async Task<long> LogSizeAsync(string key) =>
        await redis.Connection.GetDatabase().SortedSetLengthAsync($"ratelimit:{key}");

    private async Task<DateTimeOffset> RedisTimeAsync()
    {
        var server = redis.Connection.GetServers()[0];
        return new DateTimeOffset(await server.TimeAsync(), TimeSpan.Zero);
    }

    private async Task WaitUntilSecondFractionAsync(double target)
    {
        var now = await RedisTimeAsync();
        var fraction = (now.Ticks % TimeSpan.TicksPerSecond) / (double)TimeSpan.TicksPerSecond;
        var wait = (target - fraction + 1) % 1;
        await Task.Delay(TimeSpan.FromSeconds(wait), TestContext.Current.CancellationToken);
    }
}
