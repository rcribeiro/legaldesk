namespace LegalDesk.Platform.Identity.Contracts;

/// <summary>Claim names in the tokens Keycloak issues (see infra/keycloak/realm-dev.json).</summary>
public static class LegalDeskClaims
{
    public const string Tenant = "tenant";
    public const string Roles = "roles";
    public const string UserName = "preferred_username";
    public const string Name = "name";
    public const string Email = "email";
}

/// <summary>
/// Realm roles (see infra/keycloak/realm-dev.json). They only bootstrap a Tenant (ADR-0036): what a User may do comes from
/// their Active Profile's Permissions (<see cref="Permissions"/>), never from these roles. Check Permissions, not roles.
/// </summary>
public static class LegalDeskRoles
{
    /// <summary>
    /// A User with this realm role always holds the Tenant's Administrator Profile, so a Tenant can never lock itself out of
    /// Tenant Admin.
    /// </summary>
    public const string TenantAdmin = "tenant-admin";

    public const string User = "user";
}
