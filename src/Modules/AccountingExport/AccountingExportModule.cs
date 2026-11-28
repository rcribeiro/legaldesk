using LegalDesk.Modules.AccountingExport.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.AccountingExport;

/// <summary>Registers the AccountingExport module with a host. Export of accounting entries to the Tenant's accounting system.</summary>
public static class AccountingExportModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "accounting_export";

    public static IServiceCollection AddAccountingExportModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<AccountingExportDbContext, OracleAccountingExportDbContext>(Name);
        return services;
    }

    public static IEndpointRouteBuilder MapAccountingExportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/accounting-export").RequireAuthorization();
        return endpoints;
    }
}
