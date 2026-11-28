using LegalDesk.Platform.Audit.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Audit;

/// <summary>Registers the Audit module with a host. Audit trail of who did what, per Tenant.</summary>
public static class AuditModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "audit";

    public static IServiceCollection AddAuditModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<AuditDbContext, OracleAuditDbContext>(Name);
        return services;
    }

    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/audit").RequireAuthorization();
        return endpoints;
    }
}
