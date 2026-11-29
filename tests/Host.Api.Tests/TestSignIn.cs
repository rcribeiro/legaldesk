using System.Security.Claims;
using System.Text.Encodings.Web;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Replaces Keycloak in API tests: the User, Tenant and roles come from request headers, with the same claim names
/// the real tokens carry. No header means anonymous.
/// </summary>
internal sealed class TestSignIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";
    public const string UserHeader = "X-Test-User";
    public const string TenantHeader = "X-Test-Tenant";
    public const string RolesHeader = "X-Test-Roles";
    public const string NoUserName = "(no user name)";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserHeader, out var user))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        // NoUserName signs in a token without preferred_username (e.g. a service account).
        var claims = new List<Claim>();
        if (user.ToString() != NoUserName)
        {
            claims.Add(new(LegalDeskClaims.UserName, user.ToString()));
        }

        if (Request.Headers.TryGetValue(TenantHeader, out var tenant))
        {
            claims.Add(new(LegalDeskClaims.Tenant, tenant.ToString()));
        }

        foreach (var role in Request.Headers[RolesHeader].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            claims.Add(new(LegalDeskClaims.Roles, role));
        }

        var identity = new ClaimsIdentity(claims, SchemeName, LegalDeskClaims.UserName, LegalDeskClaims.Roles);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}

internal static class HttpClientSignIn
{
    /// <summary>Signs this client in as a synthetic User of a Tenant.</summary>
    public static HttpClient As(this HttpClient client, string user, string tenant, params string[] roles)
    {
        client.DefaultRequestHeaders.Remove(TestSignIn.UserHeader);
        client.DefaultRequestHeaders.Remove(TestSignIn.TenantHeader);
        client.DefaultRequestHeaders.Remove(TestSignIn.RolesHeader);
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, user);
        client.DefaultRequestHeaders.Add(TestSignIn.TenantHeader, tenant);
        client.DefaultRequestHeaders.Add(TestSignIn.RolesHeader, string.Join(',', roles));
        return client;
    }
}
