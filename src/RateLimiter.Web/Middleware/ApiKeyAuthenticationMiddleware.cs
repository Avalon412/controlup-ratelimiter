using RateLimiter.Core.ApiKeys;
using RateLimiter.Web.Errors;

namespace RateLimiter.Web.Middleware;

/// <summary>Resolves <c>X-Api-Key</c> to an <see cref="ApiKeyInfo"/> or short-circuits with 401.</summary>
public sealed class ApiKeyAuthenticationMiddleware(RequestDelegate next, IApiKeyStore store)
{
    public const string HeaderName = "X-Api-Key";

    /// <summary><see cref="HttpContext.Items"/> key under which the resolved <see cref="ApiKeyInfo"/> is stored.</summary>
    public static readonly object ItemKey = typeof(ApiKeyInfo);

    private static readonly ErrorResponse Unauthorized = ErrorResponse.Unauthorized("Api key is empty or invalid");

    public Task InvokeAsync(HttpContext context)
    {
        var apiKey = context.Request.Headers[HeaderName].ToString();
        var info = string.IsNullOrWhiteSpace(apiKey) ? null : store.Find(apiKey);

        if (info is null)
        {
            return Unauthorized.WriteAsync(context);
        }

        context.Items[ItemKey] = info;
        return next(context);
    }
}
