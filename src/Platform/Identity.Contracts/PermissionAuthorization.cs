using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Identity.Contracts;

/// <summary>Met when the User's Active Profile grants any of <see cref="AnyOf"/> (ADR-0036).</summary>
public sealed class PermissionRequirement(IReadOnlyList<string> anyOf) : IAuthorizationRequirement
{
    public IReadOnlyList<string> AnyOf { get; } = anyOf;
}

public static class PermissionEndpointExtensions
{
    /// <summary>
    /// Only signed-in Users whose Active Profile grants one of <paramref name="anyOf"/> reach these endpoints; others get 403.
    /// Use it instead of roles: roles are Keycloak's, Permissions are the Tenant's.
    /// </summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, params string[] anyOf)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy => policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement(anyOf)));

    /// <summary>The signed-in User's access in the request's Tenant (resolved once per request).</summary>
    public static Task<AccessSnapshot> AccessAsync(this HttpContext http) =>
        http.RequestServices.GetRequiredService<IAccess>().OfAsync(http.User, http.RequestAborted);

    /// <summary>True when the User's Active Profile grants <paramref name="permission"/>.</summary>
    public static async Task<bool> HasPermissionAsync(this HttpContext http, string permission) =>
        (await http.AccessAsync()).Has(permission);
}
