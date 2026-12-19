using System.Text.Json.Serialization;

namespace RateLimiter.Web.Errors;

/// <summary>Body of every error response.</summary>
/// <param name="Title">Short, stable name of the error category.</param>
/// <param name="Status">HTTP status code, equal to the response status.</param>
/// <param name="Detail">One sentence describing this occurrence.</param>
/// <param name="Errors">Flat list of messages; empty when there is nothing to itemize.</param>
public sealed record ErrorResponse(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("status")] int Status,
    [property: JsonPropertyName("detail")] string Detail,
    [property: JsonPropertyName("errors")] IReadOnlyList<string> Errors)
{
    public static ErrorResponse Unauthorized(string detail) =>
        new("Api key validation error", StatusCodes.Status401Unauthorized, detail, []);

    public static ErrorResponse TooManyRequests(string detail) =>
        new("Rate limit exceeded", StatusCodes.Status429TooManyRequests, detail, []);

    public static ErrorResponse ServiceUnavailable(string detail) =>
        new("Rate limiter unavailable", StatusCodes.Status503ServiceUnavailable, detail, []);

    public Task WriteAsync(HttpContext context)
    {
        context.Response.StatusCode = Status;
        return context.Response.WriteAsJsonAsync(this, context.RequestAborted);
    }
}
