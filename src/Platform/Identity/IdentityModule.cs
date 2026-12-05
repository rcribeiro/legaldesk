using LegalDesk.Platform.Identity.Api;
using LegalDesk.Platform.Identity.Application;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Caching;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Identity;

public static class IdentityModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "identity";

    /// <summary>Validates Keycloak's tokens (ADR-0010). The API host calls it; the worker and migration hosts sign nobody in.</summary>
    public static IServiceCollection AddIdentityPlatform(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(KeycloakOptions.Section).Get<KeycloakOptions>()
            ?? throw new InvalidOperationException($"Configuration section '{KeycloakOptions.Section}' is missing.");

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                jwt.Authority = options.Authority;
                if (!string.IsNullOrWhiteSpace(options.MetadataAddress))
                {
                    jwt.MetadataAddress = options.MetadataAddress;
                }

                jwt.Audience = options.Audience;
                jwt.RequireHttpsMetadata = options.RequireHttpsMetadata;
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters.ValidIssuer = options.Authority;
                jwt.TokenValidationParameters.NameClaimType = LegalDeskClaims.UserName;
                jwt.TokenValidationParameters.RoleClaimType = LegalDeskClaims.Roles;
            });
        services.AddAuthorization();
        return services;
    }

    /// <summary>Profiles, Permissions and Users' Profiles in every Tenant schema (ADR-0036).</summary>
    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<IdentityDbContext, OracleIdentityDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IdentityClock>();
        services.AddBoundedCache<AccessCache>("identity.access", AccessCache.SizeLimitBytes);
        services.AddScoped<AccessResolver>();
        services.AddScoped<IAccess>(sp => sp.GetRequiredService<AccessResolver>());
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddScoped<ProfileService>();
        services.AddScoped<UserProfileService>();
        services.AddScoped<IProfileGrants, ProfileGrants>();
        services.AddScoped<IProfileAssignments>(sp => sp.GetRequiredService<UserProfileService>());
        services.AddScoped<ISignIns>(sp => sp.GetRequiredService<UserProfileService>());
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<Demo.IdentityDemoData>(); // the demo Tenant's seed only (make seed)
        return services;
    }

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        AccessEndpoints.Map(endpoints);
        return endpoints;
    }
}
