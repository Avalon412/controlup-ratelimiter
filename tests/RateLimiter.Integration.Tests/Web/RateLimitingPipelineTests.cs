using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using RateLimiter.Integration.Tests.Infrastructure;

namespace RateLimiter.Integration.Tests.Web;

// Seed keys used here are not shared with other test classes: they all hit the same Redis.
public sealed class RateLimitingPipelineTests(WebApplicationFactory<Program> baseFactory, RedisFixture redis)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Url = "/api/ping";

    private readonly WebApplicationFactory<Program> _factory = baseFactory.WithWebHostBuilder(
        builder => builder.UseSetting("ConnectionStrings:Redis", redis.ConnectionString));

    [Theory]
    [InlineData("free-003", 10)]
    [InlineData("pro-002", 100)]
    public async Task Allowed_response_carries_plan_limit_and_remaining(string apiKey, int expectedLimit)
    {
        using var response = await SendAsync(_factory, apiKey);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expectedLimit.ToString(), Header(response, "X-RateLimit-Limit"));
        Assert.Equal((expectedLimit - 1).ToString(), Header(response, "X-RateLimit-Remaining"));
        Assert.Null(Header(response, "Retry-After"));
        Assert.Null(Header(response, "Retry-After-Ms"));
    }

    [Fact]
    public async Task Request_over_the_free_limit_returns_429_with_retry_headers_and_error_contract()
    {
        for (var i = 0; i < 10; i++)
        {
            using var allowed = await SendAsync(_factory, "free-004");
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
            Assert.Equal((9 - i).ToString(), Header(allowed, "X-RateLimit-Remaining"));
        }

        using var rejected = await SendAsync(_factory, "free-004");

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.Equal("10", Header(rejected, "X-RateLimit-Limit"));
        Assert.Equal("0", Header(rejected, "X-RateLimit-Remaining"));
        Assert.Equal("1", Header(rejected, "Retry-After"));
        var retryAfterMs = int.Parse(Header(rejected, "Retry-After-Ms")!);
        Assert.InRange(retryAfterMs, 1, 1000);

        using var document = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = document.RootElement;
        Assert.Equal(["detail", "errors", "status", "title"], root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Rate limit exceeded", root.GetProperty("title").GetString());
        Assert.Equal(429, root.GetProperty("status").GetInt32());
        Assert.Equal("Request rate limit exceeded for this api key", root.GetProperty("detail").GetString());
        Assert.Equal(0, root.GetProperty("errors").GetArrayLength());
    }

    [Fact]
    public async Task Waiting_retry_after_ms_lets_the_next_request_through()
    {
        for (var i = 0; i < 10; i++)
        {
            using var allowed = await SendAsync(_factory, "free-005");
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var rejected = await SendAsync(_factory, "free-005");
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);

        await Task.Delay(int.Parse(Header(rejected, "Retry-After-Ms")!), TestContext.Current.CancellationToken);

        using var retried = await SendAsync(_factory, "free-005");
        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
    }

    [Fact]
    public async Task Unauthorized_response_has_no_rate_limit_headers()
    {
        using var response = await SendAsync(_factory, apiKey: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(Header(response, "X-RateLimit-Limit"));
        Assert.Null(Header(response, "X-RateLimit-Remaining"));
    }

    [Fact]
    public async Task Unreachable_redis_returns_503_with_error_contract_and_no_rate_limit_headers()
    {
        using var factory = baseFactory.WithWebHostBuilder(
            builder => builder.UseSetting("ConnectionStrings:Redis", "localhost:1"));

        using var response = await SendAsync(factory, "free-006");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Null(Header(response, "X-RateLimit-Limit"));
        Assert.Null(Header(response, "X-RateLimit-Remaining"));

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = document.RootElement;
        Assert.Equal(["detail", "errors", "status", "title"], root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Rate limiter unavailable", root.GetProperty("title").GetString());
        Assert.Equal(503, root.GetProperty("status").GetInt32());
        Assert.Equal(0, root.GetProperty("errors").GetArrayLength());
    }

    private static async Task<HttpResponseMessage> SendAsync(WebApplicationFactory<Program> factory, string? apiKey)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, Url);
        if (apiKey is not null)
        {
            request.Headers.Add("X-Api-Key", apiKey);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? values.Single() : null;
}
