using System.Text.Json;
using Microsoft.AspNetCore.Http;
using RateLimiter.Web.Errors;

namespace RateLimiter.Web.Tests.Errors;

public sealed class ErrorResponseTests
{
    [Fact]
    public void Unauthorized_sets_catalog_values_and_empty_errors()
    {
        var response = ErrorResponse.Unauthorized("some detail");

        Assert.Equal("Api key validation error", response.Title);
        Assert.Equal(StatusCodes.Status401Unauthorized, response.Status);
        Assert.Equal("some detail", response.Detail);
        Assert.NotNull(response.Errors);
        Assert.Empty(response.Errors);
    }

    [Fact]
    public async Task WriteAsync_sets_status_content_type_and_camel_case_body()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.RequestAborted = TestContext.Current.CancellationToken;

        await ErrorResponse.Unauthorized("some detail").WriteAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.StartsWith("application/json", context.Response.ContentType);

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: TestContext.Current.CancellationToken);
        var root = document.RootElement;

        Assert.Equal(["detail", "errors", "status", "title"], root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(context.Response.StatusCode, root.GetProperty("status").GetInt32());
        Assert.Equal("some detail", root.GetProperty("detail").GetString());
        Assert.Equal(0, root.GetProperty("errors").GetArrayLength());
    }
}
