namespace RateLimiter.Core.ApiKeys;

public interface IApiKeyStore
{
    /// <summary>Returns the key info, or <c>null</c> if the key is unknown.</summary>
    ApiKeyInfo? Find(string apiKey);
}
