using System.Text.Json;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using RateLimiter.Core.ApiKeys;
using RateLimiter.Web.Middleware;

namespace RateLimiter.Web.Tests.Middleware;

public sealed class ApiKeyAuthenticationMiddlewareTests
{
    private static readonly ApiKeyInfo FreeKey = new("free-001", Plan.Free);

    private readonly IApiKeyStore _store = Substitute.For<IApiKeyStore>();
    private readonly RequestDelegate _next = Substitute.For<RequestDelegate>();

    public ApiKeyAuthenticationMiddlewareTests()
    {
        _store.Find(FreeKey.Key).Returns(FreeKey);
    }

    [Fact]
    public async Task InvokeAsync_Returns401WithoutCallingNextOrStore_WhenHeaderIsMissing()
    {
        var context = CreateContext(apiKey: null);

        await InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        await _next.DidNotReceiveWithAnyArgs().Invoke(null!);
        _store.DidNotReceiveWithAnyArgs().Find(null!);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("   ")]
    public async Task InvokeAsync_Returns401WithoutCallingNextOrStore_WhenHeaderIsBlank(string apiKey)
    {
        var context = CreateContext(apiKey);

        await InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        await _next.DidNotReceiveWithAnyArgs().Invoke(null!);
        _store.DidNotReceiveWithAnyArgs().Find(null!);
    }

    [Fact]
    public async Task InvokeAsync_Returns401WithoutCallingNextOrEchoingKey_WhenKeyIsUnknown()
    {
        const string submitted = "unknown-secret-key";
        var context = CreateContext(submitted);

        await InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        await _next.DidNotReceiveWithAnyArgs().Invoke(null!);
        Assert.DoesNotContain(submitted, await ReadBodyAsync(context));
    }

    [Fact]
    public async Task InvokeAsync_PassesKeyToStoreUnchanged_WhenKeyCaseDiffers()
    {
        var context = CreateContext("FREE-001");

        await InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        _store.Received(1).Find("FREE-001");
        await _next.DidNotReceiveWithAnyArgs().Invoke(null!);
    }

    [Fact]
    public async Task InvokeAsync_CallsNextOnceAndStoresKeyInfo_WhenKeyIsValid()
    {
        var context = CreateContext(FreeKey.Key);

        await InvokeAsync(context);

        await _next.Received(1).Invoke(context);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Same(FreeKey, context.Items[ApiKeyAuthenticationMiddleware.ItemKey]);
    }

    [Fact]
    public async Task InvokeAsync_WritesErrorContractBody_WhenUnauthorized()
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
        var middleware = new ApiKeyAuthenticationMiddleware(_next, _store);

        return middleware.InvokeAsync(context);
    }
}
