using System.Diagnostics.CodeAnalysis;
using Microsoft.OpenApi;
using RateLimiter.Infrastructure;
using RateLimiter.Web.Errors;
using RateLimiter.Web.Middleware;

const string ApiKeySchemeName = "ApiKey";

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddJsonFile("apikeys.json", optional: false, reloadOnChange: false);
builder.Services.AddRateLimiterInfrastructure(builder.Configuration);

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "Rate Limiter API";
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            [ApiKeySchemeName] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Header,
                Name = ApiKeyAuthenticationMiddleware.HeaderName,
                Description = "API key issued for a Free or Pro plan, e.g. `free-001` or `pro-001`.",
            },
        };
        document.Security =
        [
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(ApiKeySchemeName, document)] = [],
            },
        ];
        return Task.CompletedTask;
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Rate Limiter API v1"));
}

// Swagger UI and the OpenAPI document stay public.
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/api"),
    api =>
    {
        api.UseMiddleware<ApiKeyAuthenticationMiddleware>();
        api.UseMiddleware<RateLimitingMiddleware>();
    });

app.MapGet("/api/ping", () => TypedResults.Ok())
    .WithName("Ping")
    .WithTags("Ping")
    .WithSummary("Health check for an authenticated client")
    .WithDescription("Returns 200 OK with an empty body when the `X-Api-Key` header holds a known API key and its rate limit is not exceeded. "
        + "Free keys get 10 requests per rolling second, Pro keys 100. Every response carries `X-RateLimit-Limit` and `X-RateLimit-Remaining`; 429 also carries `Retry-After` in whole seconds (rounded up) and `Retry-After-Ms` with the exact wait in milliseconds.")
    .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
    .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests)
    .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

app.Run();

// Makes the entry point visible to WebApplicationFactory<Program> in tests.
[ExcludeFromCodeCoverage]
public partial class Program;
