namespace RateLimiter.Core.ApiKeys;

/// <summary>An API key together with the plan it belongs to.</summary>
public sealed record ApiKeyInfo(string Key, Plan Plan);
