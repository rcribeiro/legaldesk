using LegalDesk.Modules.AccountingExport;
using LegalDesk.Modules.Billing;
using LegalDesk.Modules.Legal;
using LegalDesk.Modules.ReceivablesPayables;
using LegalDesk.Modules.TimeExpense;
using LegalDesk.Platform.Audit;
using LegalDesk.Platform.Automation;
using LegalDesk.Platform.Calendar;
using LegalDesk.Platform.Configuration;
using LegalDesk.Platform.Dashboard;
using LegalDesk.Platform.DataIssues;
using LegalDesk.Platform.Exports;
using LegalDesk.Platform.Identity;
using LegalDesk.Platform.Indicators;
using LegalDesk.Platform.Jobs;
using LegalDesk.Platform.Localities;
using LegalDesk.Platform.Messaging;
using LegalDesk.Platform.Migration;
using LegalDesk.Platform.Notifications;
using LegalDesk.Platform.Storage;
using LegalDesk.Platform.Tenancy;

namespace LegalDesk.Host.Api;

/// <summary>
/// The one place that lists every module. Shared by the API, the worker and the migration tool.
/// <para>
/// <b>Order matters:</b> modules are listed, and their migrations applied to each Tenant schema, in dependency order. A module
/// whose migration references another module's table (a foreign key across modules, ADR-0031) must come after it; e.g.
/// Localities before Legal (addresses reference Municipalities). <c>ModuleOrderTests</c> fails otherwise.
/// </para>
/// </summary>
public static class ModuleRegistration
{
    public static IServiceCollection AddLegalDeskModules(this IServiceCollection services, IConfiguration configuration) =>
        services
            .AddTenancy(configuration)
            .AddIdentityModule()
            .AddConfigurationModule()
            .AddAutomationModule()
            .AddAuditModule()
            .AddStorageModule(configuration)
            .AddJobsModule(configuration)
            .AddMessagingModule() // the outbox (ADR-0041 §3): before the modules that publish to it
            .AddNotificationsModule(configuration)
            .AddExportsModule(configuration)
            .AddMigrationModule()
            .AddDataIssuesModule()
            .AddLocalitiesModule()
            .AddLegalModule()
            .AddCalendarModule() // after Legal: a one-Office holiday references the office (ADR-0054 §12)
            .AddIndicatorsModule() // after Calendar (the rate look-back counts Business Days), before Billing (it converts and corrects)
            .AddTimeExpenseModule()
            .AddBillingModule()
            .AddReceivablesPayablesModule()
            .AddAccountingExportModule()
            .AddDashboardModule(); // last: it lists the Datasets and Widgets of the modules above (ADR-0040)

    public static IEndpointRouteBuilder MapLegalDeskModules(this IEndpointRouteBuilder endpoints) =>
        endpoints
            .MapIdentityEndpoints()
            .MapConfigurationEndpoints()
            .MapAutomationEndpoints()
            .MapAuditEndpoints()
            .MapNotificationEndpoints()
            .MapExportEndpoints()
            .MapMigrationReportEndpoints()
            .MapDataIssueEndpoints()
            .MapLocalityEndpoints()
            .MapLegalEndpoints()
            .MapCalendarEndpoints()
            .MapIndicatorsEndpoints()
            .MapTimeExpenseEndpoints()
            .MapBillingEndpoints()
            .MapReceivablesPayablesEndpoints()
            .MapAccountingExportEndpoints()
            .MapDashboardEndpoints();
}
