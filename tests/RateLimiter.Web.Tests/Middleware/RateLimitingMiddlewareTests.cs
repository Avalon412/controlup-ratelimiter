using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using RateLimiter.Core.ApiKeys;
using RateLimiter.Core.RateLimiting;
using RateLimiter.Web.Middleware;

namespace RateLimiter.Web.Tests.Middleware;

public sealed class RateLimitingMiddlewareTests
{
    private static readonly ApiKeyInfo ProKey = new("pro-001", Plan.Pro);

    private readonly FakeRateLimiter _limiter = new();
    private int _nextCalls;

    [Fact]
    public async Task Allowed_request_calls_next_and_sets_limit_headers()
    {
        _limiter.Result = new RateLimitResult(true, 100, 42, TimeSpan.Zero);
        var context = CreateContext(ProKey);

        await InvokeAsync(context);

        Assert.Equal(1, _nextCalls);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal("100", context.Response.Headers[RateLimitingMiddleware.LimitHeaderName]);
        Assert.Equal("42", context.Response.Headers[RateLimitingMiddleware.RemainingHeaderName]);
        Assert.False(context.Response.Headers.ContainsKey(RateLimitingMiddleware.RetryAfterHeaderName));
        Assert.False(context.Response.Headers.ContainsKey(RateLimitingMiddleware.RetryAfterMsHeaderName));
    }

    [Fact]
    public async Task Limiter_receives_key_plan_policy_and_request_aborted_token()
    {
        _limiter.Result = new RateLimitResult(true, 100, 99, TimeSpan.Zero);
        var context = CreateContext(ProKey);

        await InvokeAsync(context);

        Assert.Equal(ProKey.Key, _limiter.ApiKey);
        Assert.Equal(RateLimitPolicy.ForPlan(Plan.Pro), _limiter.Policy);
        Assert.Equal(context.RequestAborted, _limiter.Token);
    }

    [Fact]
    public async Task Rejected_request_returns_429_without_calling_next()
    {
        _limiter.Result = new RateLimitResult(false, 100, 0, TimeSpan.FromMilliseconds(617));
        var context = CreateContext(ProKey);

        await InvokeAsync(context);

        Assert.Equal(0, _nextCalls);
        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
        Assert.Equal("100", context.Response.Headers[RateLimitingMiddleware.LimitHeaderName]);
        Assert.Equal("0", context.Response.Headers[RateLimitingMiddleware.RemainingHeaderName]);

        using var document = JsonDocument.Parse(await ReadBodyAsync(context));
        var root = document.RootElement;
        Assert.Equal(["detail", "errors", "status", "title"], root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Rate limit exceeded", root.GetProperty("title").GetString());
        Assert.Equal(StatusCodes.Status429TooManyRequests, root.GetProperty("status").GetInt32());
        Assert.Equal(0, root.GetProperty("errors").GetArrayLength());
    }

    [Theory]
    [InlineData(0, "1", "1")]
    [InlineData(0.4, "1", "1")]
    [InlineData(617, "1", "617")]
    [InlineData(1000, "1", "1000")]
    [InlineData(1001, "2", "1001")]
    public async Task Retry_after_headers_round_up(double retryAfterMs, string expectedSeconds, string expectedMs)
    {
        _limiter.Result = new RateLimitResult(false, 10, 0, TimeSpan.FromMilliseconds(retryAfterMs));
        var context = CreateContext(ProKey);

        await InvokeAsync(context);

        Assert.Equal(expectedSeconds, context.Response.Headers[RateLimitingMiddleware.RetryAfterHeaderName]);
        Assert.Equal(expectedMs, context.Response.Headers[RateLimitingMiddleware.RetryAfterMsHeaderName]);
    }

    [Fact]
    public async Task Unavailable_limiter_returns_503_without_headers_or_next()
    {
        _limiter.Exception = new RateLimiterUnavailableException("down", new InvalidOperationException());
        var context = CreateContext(ProKey);

        await InvokeAsync(context);

        Assert.Equal(0, _nextCalls);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        Assert.False(context.Response.Headers.ContainsKey(RateLimitingMiddleware.LimitHeaderName));
        Assert.False(context.Response.Headers.ContainsKey(RateLimitingMiddleware.RemainingHeaderName));
        Assert.False(context.Response.Headers.ContainsKey(RateLimitingMiddleware.RetryAfterHeaderName));

        using var document = JsonDocument.Parse(await ReadBodyAsync(context));
        var root = document.RootElement;
        Assert.Equal(["detail", "errors", "status", "title"], root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Rate limiter unavailable", root.GetProperty("title").GetString());
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, root.GetProperty("status").GetInt32());
        Assert.Equal(0, root.GetProperty("errors").GetArrayLength());
    }

    private static DefaultHttpContext CreateContext(ApiKeyInfo info)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.RequestAborted = TestContext.Current.CancellationToken;
        context.Items[ApiKeyAuthenticationMiddleware.ItemKey] = info;
        return context;
    }

    private static async Task<string> ReadBodyAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        return await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
    }

    private Task InvokeAsync(HttpContext context)
    {
        var middleware = new RateLimitingMiddleware(
            _ =>
            {
                _nextCalls++;
                return Task.CompletedTask;
            },
            NullLogger<RateLimitingMiddleware>.Instance);

        return middleware.InvokeAsync(context, _limiter);
    }

    private sealed class FakeRateLimiter : IRateLimiter
    {
        public RateLimitResult? Result { get; set; }

        public Exception? Exception { get; set; }

        public string? ApiKey { get; private set; }

        public RateLimitPolicy? Policy { get; private set; }

        public CancellationToken Token { get; private set; }

        public Task<RateLimitResult> AcquireAsync(string apiKey, RateLimitPolicy policy, CancellationToken cancellationToken)
        {
            ApiKey = apiKey;
            Policy = policy;
            Token = cancellationToken;

            return Exception is not null
                ? Task.FromException<RateLimitResult>(Exception)
                : Task.FromResult(Result!);
        }
    }
}
