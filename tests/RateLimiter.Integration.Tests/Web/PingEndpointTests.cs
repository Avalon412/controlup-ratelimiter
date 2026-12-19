using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using RateLimiter.Integration.Tests.Infrastructure;

namespace RateLimiter.Integration.Tests.Web;

public sealed class PingEndpointTests(WebApplicationFactory<Program> baseFactory, RedisFixture redis) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Url = "/api/ping";

    private readonly WebApplicationFactory<Program> factory = baseFactory.WithWebHostBuilder(
        builder => builder.UseSetting("ConnectionStrings:Redis", redis.ConnectionString));

    [Fact]
    public async Task GetPing_Returns401WithErrorContract_WhenKeyIsMissing()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.StartsWith("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = document.RootElement;
        Assert.Equal(["detail", "errors", "status", "title"], root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Api key validation error", root.GetProperty("title").GetString());
        Assert.Equal(401, root.GetProperty("status").GetInt32());
        Assert.Equal("Api key is empty or invalid", root.GetProperty("detail").GetString());
        Assert.Equal(0, root.GetProperty("errors").GetArrayLength());
    }

    [Fact]
    public async Task GetPing_Returns401_WhenKeyIsUnknown()
    {
        using var response = await SendAsync("no-such-key");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("free-001")]
    [InlineData("pro-001")]
    public async Task GetPing_Returns200_WhenKeyIsValid(string apiKey)
    {
        using var response = await SendAsync(apiKey);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetPing_Returns200_WhenHeaderNameIsLowercase()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, Url);
        request.Headers.Add("x-api-key", "free-002");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(string apiKey)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, Url);
        request.Headers.Add("X-Api-Key", apiKey);

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
