using System.Collections.Frozen;
using RateLimiter.Core.ApiKeys;

namespace RateLimiter.Infrastructure.ApiKeys;

/// <summary>Immutable in-memory key store; fails fast on invalid seed data.</summary>
public sealed class ConfigApiKeyStore : IApiKeyStore
{
    private readonly FrozenDictionary<string, ApiKeyInfo> _keys;

    public ConfigApiKeyStore(IEnumerable<ApiKeyInfo> keys)
    {
        var dictionary = new Dictionary<string, ApiKeyInfo>(StringComparer.Ordinal);

        foreach (var info in keys)
        {
            if (string.IsNullOrWhiteSpace(info.Key))
            {
                throw new ArgumentException("API key must not be empty.", nameof(keys));
            }

            if (!Enum.IsDefined(info.Plan))
            {
                throw new ArgumentException($"API key '{info.Key}' has an unknown plan.", nameof(keys));
            }

            if (!dictionary.TryAdd(info.Key, info))
            {
                throw new ArgumentException($"Duplicate API key '{info.Key}'.", nameof(keys));
            }
        }

        if (dictionary.Count == 0)
        {
            throw new ArgumentException("At least one API key must be configured.", nameof(keys));
        }

        _keys = dictionary.ToFrozenDictionary(StringComparer.Ordinal);
    }

    public ApiKeyInfo? Find(string apiKey) => _keys.GetValueOrDefault(apiKey);
}
