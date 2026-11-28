using LegalDesk.Modules.AccountingExport;
using LegalDesk.Modules.Billing;
using LegalDesk.Modules.Legal;
using LegalDesk.Modules.ReceivablesPayables;
using LegalDesk.Modules.TimeExpense;
using LegalDesk.Platform.Audit;
using LegalDesk.Platform.Automation;
using LegalDesk.Platform.Configuration;
using LegalDesk.Platform.Tenancy;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Host.Api;

/// <summary>The one place that lists every module. Shared by the API and (through a copy) the worker.</summary>
public static class ModuleRegistration
{
    public static IServiceCollection AddLegalDeskModules(this IServiceCollection services, IConfiguration configuration) =>
        services
            .AddTenancy(configuration)
            .AddConfigurationModule()
            .AddAutomationModule()
            .AddAuditModule()
            .AddLegalModule()
            .AddTimeExpenseModule()
            .AddBillingModule()
            .AddReceivablesPayablesModule()
            .AddAccountingExportModule();

    public static IEndpointRouteBuilder MapLegalDeskModules(this IEndpointRouteBuilder endpoints) =>
        endpoints
            .MapConfigurationEndpoints()
            .MapAutomationEndpoints()
            .MapAuditEndpoints()
            .MapLegalEndpoints()
            .MapTimeExpenseEndpoints()
            .MapBillingEndpoints()
            .MapReceivablesPayablesEndpoints()
            .MapAccountingExportEndpoints();
}
