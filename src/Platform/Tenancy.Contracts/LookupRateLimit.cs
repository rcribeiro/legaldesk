namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>
/// The rate limit of type-ahead lookups (the Matter picker, docs/specs/matter-search.md): per signed-in User, 10 requests
/// a second with a burst of 30; beyond it the API answers 429 and the picker just waits for the next keystroke. Endpoints
/// opt in with <c>RequireRateLimiting(LookupRateLimit.Policy)</c>; the API host registers the policy.
/// </summary>
public static class LookupRateLimit
{
    public const string Policy = "lookup";
    public const int PerSecond = 10;
    public const int Burst = 30;
}
