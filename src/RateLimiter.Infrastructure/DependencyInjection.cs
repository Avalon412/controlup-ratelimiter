using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RateLimiter.Core.ApiKeys;
using RateLimiter.Core.RateLimiting;
using RateLimiter.Infrastructure.ApiKeys;
using RateLimiter.Infrastructure.RateLimiting;
using StackExchange.Redis;

namespace RateLimiter.Infrastructure;

public static class DependencyInjection
{
    private const string ApiKeysSection = "ApiKeys";
    private const string RedisConnectionName = "Redis";

    public static IServiceCollection AddRateLimiterInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var keys = configuration.GetSection(ApiKeysSection).Get<ApiKeyInfo[]>() ?? [];

        // Built eagerly so invalid seed data stops the app at startup.
        services.AddSingleton<IApiKeyStore>(new ConfigApiKeyStore(keys));

        // Connects on first use so the app and tests that never touch Redis start without it.
        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var connectionString = configuration.GetConnectionString(RedisConnectionName)
                ?? throw new InvalidOperationException($"Connection string '{RedisConnectionName}' is not configured.");

            var options = ConfigurationOptions.Parse(connectionString);
            options.AbortOnConnectFail = false;
            options.ConnectTimeout = 2000;
            options.AsyncTimeout = 1000;
            return ConnectionMultiplexer.Connect(options);
        });
        services.AddSingleton<IRateLimiter, RedisSlidingWindowRateLimiter>();

        return services;
    }
}
