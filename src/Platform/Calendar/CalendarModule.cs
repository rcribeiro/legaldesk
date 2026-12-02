using LegalDesk.Platform.Calendar.Api;
using LegalDesk.Platform.Calendar.Application;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Calendar.Infrastructure;
using LegalDesk.Platform.Calendar.Preload;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Calendar;

/// <summary>
/// Registers the Calendar module: Firm Holidays and the business days other modules count with (<see cref="IBusinessDays"/>,
/// ADR-0042, ADR-0054). Registered after Legal: holidays of one Office reference Legal's office table (ADR-0031). The Court
/// Holiday Calendar (court recess and suspensions) will join it.
/// </summary>
public static class CalendarModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "calendar";

    public static IServiceCollection AddCalendarModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<CalendarDbContext, OracleCalendarDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddMemoryCache();
        services.AddScoped<FirmHolidayService>();
        services.AddScoped<IBusinessDays>(sp => sp.GetRequiredService<FirmHolidayService>());
        services.AddScoped<IOfficeCalendarGuard>(sp => sp.GetRequiredService<FirmHolidayService>());
        services.AddScoped<IPreloadStep, FirmHolidaysPreload>();
        services.AddScoped<LegalDesk.Platform.DataIssues.Contracts.IDataIssueRecords, CalendarDataIssueRecords>();
        services.AddScoped<HolidayImportService>();
        services.AddScoped<Demo.CalendarDemoData>(); // the demo Tenant's seed only (make seed)
        services.AddScoped<ITenantSettingsProvider, CalendarSettings>();
        services.AddPeriodicJob<HolidayReminder>();
        services.AddNotificationKind(HolidayReminder.Definition);
        return services;
    }

    public static IEndpointRouteBuilder MapCalendarEndpoints(this IEndpointRouteBuilder endpoints)
    {
        CalendarEndpoints.Map(endpoints);
        return endpoints;
    }
}
