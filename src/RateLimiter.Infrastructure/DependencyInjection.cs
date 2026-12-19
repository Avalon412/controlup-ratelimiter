using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RateLimiter.Core.ApiKeys;
using RateLimiter.Infrastructure.ApiKeys;

namespace RateLimiter.Infrastructure;

public static class DependencyInjection
{
    private const string ApiKeysSection = "ApiKeys";

    public static IServiceCollection AddRateLimiterInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var keys = configuration.GetSection(ApiKeysSection).Get<ApiKeyInfo[]>() ?? [];

        // Built eagerly so invalid seed data stops the app at startup.
        services.AddSingleton<IApiKeyStore>(new ConfigApiKeyStore(keys));

        return services;
    }
}
