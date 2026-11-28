namespace LegalDesk.Platform.Identity.Contracts;

/// <summary>Claim names in the tokens Keycloak issues (see infra/keycloak/realm-dev.json).</summary>
public static class LegalDeskClaims
{
    public const string Tenant = "tenant";
    public const string Roles = "roles";
    public const string UserName = "preferred_username";
}

/// <summary>Realm roles (see infra/keycloak/realm-dev.json).</summary>
public static class LegalDeskRoles
{
    /// <summary>Administers one Tenant: configuration, Users, profiles (Tenant Admin in the glossary).</summary>
    public const string TenantAdmin = "tenant-admin";

    public const string User = "user";
}
