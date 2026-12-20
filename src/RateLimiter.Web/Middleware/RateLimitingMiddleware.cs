using System.Globalization;
using RateLimiter.Core.ApiKeys;
using RateLimiter.Core.RateLimiting;
using RateLimiter.Web.Errors;

namespace RateLimiter.Web.Middleware;

/// <summary>Enforces the plan limit of the authenticated key; must run after <see cref="ApiKeyAuthenticationMiddleware"/>.</summary>
public sealed class RateLimitingMiddleware(RequestDelegate next, ILogger<RateLimitingMiddleware> logger)
{
    public const string LimitHeaderName = "X-RateLimit-Limit";
    public const string RemainingHeaderName = "X-RateLimit-Remaining";
    public const string RetryAfterHeaderName = "Retry-After";
    public const string RetryAfterMsHeaderName = "Retry-After-Ms";

    private static readonly ErrorResponse TooManyRequests = ErrorResponse.TooManyRequests("Request rate limit exceeded for this api key");
    private static readonly ErrorResponse Unavailable = ErrorResponse.ServiceUnavailable("Rate limiting service is temporarily unavailable");

    // IRateLimiter is resolved per request so Redis is not touched until the first call.
    public async Task InvokeAsync(HttpContext context, IRateLimiter limiter)
    {
        var info = (ApiKeyInfo)context.Items[ApiKeyAuthenticationMiddleware.ItemKey]!;
        var policy = RateLimitPolicy.ForPlan(info.Plan);

        RateLimitResult result;
        try
        {
            result = await limiter.AcquireAsync(info.Key, policy, context.RequestAborted);
        }
        catch (RateLimiterUnavailableException ex)
        {
            logger.LogError(ex, "Rate limiter is unavailable; rejecting request.");

            // Fail closed: the limit is known from the plan, and no budget is left to promise.
            context.Response.Headers[LimitHeaderName] = policy.PermitLimit.ToString(CultureInfo.InvariantCulture);
            context.Response.Headers[RemainingHeaderName] = "0";
            await Unavailable.WriteAsync(context);
            return;
        }

        context.Response.Headers[LimitHeaderName] = result.Limit.ToString(CultureInfo.InvariantCulture);
        context.Response.Headers[RemainingHeaderName] = result.Remaining.ToString(CultureInfo.InvariantCulture);

        if (result.IsAllowed)
        {
            await next(context);
            return;
        }

        // Retry-After allows whole seconds only; Retry-After-Ms carries the exact wait. Both round up to stay honest.
        var retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(result.RetryAfter.TotalSeconds));
        var retryAfterMs = Math.Max(1, (long)Math.Ceiling(result.RetryAfter.TotalMilliseconds));
        context.Response.Headers[RetryAfterHeaderName] = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        context.Response.Headers[RetryAfterMsHeaderName] = retryAfterMs.ToString(CultureInfo.InvariantCulture);
        await TooManyRequests.WriteAsync(context);
    }
}
