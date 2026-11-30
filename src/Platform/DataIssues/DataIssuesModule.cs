using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.DataIssues.Api;
using LegalDesk.Platform.DataIssues.Application;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.DataIssues.Dashboard;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.DataIssues;

/// <summary>Registers the Data Issues module (ADR-0028).</summary>
public static class DataIssuesModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "data_issues";

    public static IServiceCollection AddDataIssuesModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<DataIssuesDbContext, OracleDataIssuesDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<DataIssueService>();
        services.AddScoped<IDataIssues>(sp => sp.GetRequiredService<DataIssueService>());
        services.AddDataset<DataIssuesDataset>();
        services.AddWidget<DataIssuesWidget>();
        services.AddListExportSource<DataIssueExportSource>();
        return services;
    }

    public static IEndpointRouteBuilder MapDataIssueEndpoints(this IEndpointRouteBuilder endpoints)
    {
        DataIssueEndpoints.Map(endpoints);
        return endpoints;
    }
}
