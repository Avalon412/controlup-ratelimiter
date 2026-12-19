using System.Text.Json;
using Microsoft.AspNetCore.Http;
using RateLimiter.Core.ApiKeys;
using RateLimiter.Web.Middleware;

namespace RateLimiter.Web.Tests.Middleware;

public sealed class ApiKeyAuthenticationMiddlewareTests
{
    private static readonly ApiKeyInfo FreeKey = new("free-001", Plan.Free);

    private readonly FakeApiKeyStore _store = new(FreeKey);
    private int _nextCalls;

    [Fact]
    public async Task Missing_header_returns_401_without_calling_next_or_store()
    {
        var context = CreateContext(apiKey: null);

        await InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.Equal(0, _nextCalls);
        Assert.Equal(0, _store.FindCalls);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("   ")]
    public async Task Blank_header_returns_401_without_calling_store(string apiKey)
    {
        var context = CreateContext(apiKey);

        await InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.Equal(0, _nextCalls);
        Assert.Equal(0, _store.FindCalls);
    }

    [Fact]
    public async Task Unknown_key_returns_401_without_calling_next_and_does_not_echo_the_key()
    {
        const string submitted = "unknown-secret-key";
        var context = CreateContext(submitted);

        await InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.Equal(0, _nextCalls);
        Assert.DoesNotContain(submitted, await ReadBodyAsync(context));
    }

    [Fact]
    public async Task Key_lookup_is_case_sensitive()
    {
        var context = CreateContext("FREE-001");

        await InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.Equal(0, _nextCalls);
    }

    [Fact]
    public async Task Valid_key_calls_next_once_and_stores_key_info()
    {
        var context = CreateContext(FreeKey.Key);

        await InvokeAsync(context);

        Assert.Equal(1, _nextCalls);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Same(FreeKey, context.Items[ApiKeyAuthenticationMiddleware.ItemKey]);
    }

    [Fact]
    public async Task Unauthorized_response_matches_error_contract()
    {
        var context = CreateContext(apiKey: null);

        await InvokeAsync(context);

        using var document = JsonDocument.Parse(await ReadBodyAsync(context));
        var root = document.RootElement;

        Assert.Equal(["detail", "errors", "status", "title"], root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Api key validation error", root.GetProperty("title").GetString());
        Assert.Equal(StatusCodes.Status401Unauthorized, root.GetProperty("status").GetInt32());
        Assert.Equal("Api key is empty or invalid", root.GetProperty("detail").GetString());
        Assert.Equal(JsonValueKind.Array, root.GetProperty("errors").ValueKind);
        Assert.Equal(0, root.GetProperty("errors").GetArrayLength());
    }

    private static DefaultHttpContext CreateContext(string? apiKey)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.RequestAborted = TestContext.Current.CancellationToken;

        if (apiKey is not null)
        {
            context.Request.Headers[ApiKeyAuthenticationMiddleware.HeaderName] = apiKey;
        }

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
        var middleware = new ApiKeyAuthenticationMiddleware(
            _ =>
            {
                _nextCalls++;
                return Task.CompletedTask;
            },
            _store);

        return middleware.InvokeAsync(context);
    }

    private sealed class FakeApiKeyStore(params ApiKeyInfo[] keys) : IApiKeyStore
    {
        private readonly Dictionary<string, ApiKeyInfo> _keys = keys.ToDictionary(k => k.Key, StringComparer.Ordinal);

        public int FindCalls { get; private set; }

        public ApiKeyInfo? Find(string apiKey)
        {
            FindCalls++;
            return _keys.GetValueOrDefault(apiKey);
        }
    }
}
