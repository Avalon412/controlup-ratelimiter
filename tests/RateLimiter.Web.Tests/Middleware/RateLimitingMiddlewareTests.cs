using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using RateLimiter.Core.ApiKeys;
using RateLimiter.Core.RateLimiting;
using RateLimiter.Web.Middleware;

namespace RateLimiter.Web.Tests.Middleware;

public sealed class RateLimitingMiddlewareTests
{
    private static readonly ApiKeyInfo ProKey = new("pro-001", Plan.Pro);

    private readonly IRateLimiter _limiter = Substitute.For<IRateLimiter>();
    private readonly RequestDelegate _next = Substitute.For<RequestDelegate>();

    [Fact]
    public async Task InvokeAsync_CallsNextAndSetsLimitHeaders_WhenRequestIsAllowed()
    {
        SetupLimiter(new RateLimitResult(true, 100, 42, TimeSpan.Zero));
        var context = CreateContext(ProKey);

        await InvokeAsync(context);

        await _next.Received(1).Invoke(context);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal("100", context.Response.Headers[RateLimitingMiddleware.LimitHeaderName]);
        Assert.Equal("42", context.Response.Headers[RateLimitingMiddleware.RemainingHeaderName]);
        Assert.False(context.Response.Headers.ContainsKey(RateLimitingMiddleware.RetryAfterHeaderName));
        Assert.False(context.Response.Headers.ContainsKey(RateLimitingMiddleware.RetryAfterMsHeaderName));
    }

    [Fact]
    public async Task InvokeAsync_PassesKeyPlanPolicyAndRequestAbortedToLimiter()
    {
        SetupLimiter(new RateLimitResult(true, 100, 99, TimeSpan.Zero));
        var context = CreateContext(ProKey);

        await InvokeAsync(context);

        await _limiter.Received(1).AcquireAsync(ProKey.Key, RateLimitPolicy.ForPlan(Plan.Pro), context.RequestAborted);
    }

    [Fact]
    public async Task InvokeAsync_Returns429WithErrorContractWithoutCallingNext_WhenRequestIsRejected()
    {
        SetupLimiter(new RateLimitResult(false, 100, 0, TimeSpan.FromMilliseconds(617)));
        var context = CreateContext(ProKey);

        await InvokeAsync(context);

        await _next.DidNotReceiveWithAnyArgs().Invoke(null!);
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
    public async Task InvokeAsync_RoundsUpRetryAfterHeaders_WhenRequestIsRejected(double retryAfterMs, string expectedSeconds, string expectedMs)
    {
        SetupLimiter(new RateLimitResult(false, 10, 0, TimeSpan.FromMilliseconds(retryAfterMs)));
        var context = CreateContext(ProKey);

        await InvokeAsync(context);

        Assert.Equal(expectedSeconds, context.Response.Headers[RateLimitingMiddleware.RetryAfterHeaderName]);
        Assert.Equal(expectedMs, context.Response.Headers[RateLimitingMiddleware.RetryAfterMsHeaderName]);
    }

    [Fact]
    public async Task InvokeAsync_Returns503WithoutHeadersOrCallingNext_WhenLimiterIsUnavailable()
    {
        _limiter.AcquireAsync(default!, default!, TestContext.Current.CancellationToken).ThrowsAsyncForAnyArgs(new RateLimiterUnavailableException("down", new InvalidOperationException()));
        var context = CreateContext(ProKey);

        await InvokeAsync(context);

        await _next.DidNotReceiveWithAnyArgs().Invoke(null!);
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

    private void SetupLimiter(RateLimitResult result) =>
        _limiter.AcquireAsync(default!, default!, default).ReturnsForAnyArgs(result);

    private Task InvokeAsync(HttpContext context)
    {
        var middleware = new RateLimitingMiddleware(_next, NullLogger<RateLimitingMiddleware>.Instance);

        return middleware.InvokeAsync(context, _limiter);
    }
}
