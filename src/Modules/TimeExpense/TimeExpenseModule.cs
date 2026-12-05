using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Api;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Dashboard;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Modules.TimeExpense.Preload;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Modules.TimeExpense;

/// <summary>Registers the TimeExpense module with a host: Professionals and Categories (ADR-0033), Activity Types and Time Entries (ADR-0034); later expenses and advances.</summary>
public static class TimeExpenseModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "time_expense";

    public static IServiceCollection AddTimeExpenseModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<TimeExpenseDbContext, OracleTimeExpenseDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<TimeExpenseClock>();
        services.AddSingleton<IConfigurableEntity, ProfessionalEntity>();
        services.AddScoped<ProfessionalService>();
        services.AddScoped<CategoryService>();
        services.AddScoped<LegalDesk.Modules.TimeExpense.Contracts.IProfessionalDirectory, ProfessionalDirectory>();
        services.AddScoped<ActivityTypeService>();
        services.AddScoped<TimeEntryService>();
        services.AddScoped<ScheduledVacationService>();
        services.AddScoped<SharedEntryService>();
        services.AddScoped<IEntryChangeHandler, SharedEntrySync>();
        services.AddScoped<TimeEntryCopies>();
        services.AddScoped<TimerService>();
        services.AddScoped<MonthCalendar>();
        services.AddScoped<NarrativeShortcutService>();
        services.AddScoped<CutoffExceptionService>();
        services.AddScoped<TimeApprovalService>();
        services.AddScoped<TimeReviewService>(); // Billing Review and the billing actions (ADR-0053)
        services.AddScoped<MatterReviewQueries>(); // Revisão por caso's two levels
        services.AddScoped<RejectionReasonService>();
        services.AddNotificationKind(TimeApprovalNotifications.Definition);
        services.AddNotificationKind(SharedEntryNotifications.Definition);
        services.AddNotificationKind(SharedEntryNotifications.SyncRefused);
        services.AddNotificationKind(MissingTimeNotifications.Reminder);
        services.AddNotificationKind(MissingTimeNotifications.Digest);
        services.AddScoped<WorkGroupService>();
        services.AddScoped<Demo.TimeExpenseDemoData>(); // the demo Tenant's seed only (make seed)
        services.AddScoped<WorkGroupDirectory>();
        services.AddScoped<IWorkGroupDirectory>(sp => sp.GetRequiredService<WorkGroupDirectory>());
        // E-billing codes (ADR-0037): Code Sets here, the Profiles in Billing (registered later, replacing the fallback).
        services.AddMemoryCache();
        services.AddScoped<EbillingCodeSetService>();
        services.AddScoped<EbillingCodeCheck>();
        services.AddScoped<IEbillingCodeSets, EbillingCodeSetDirectory>();
        services.TryAddScoped<LegalDesk.Modules.Billing.Contracts.IEbillingProfiles, NoEbillingProfiles>();
        services.TryAddScoped<LegalDesk.Modules.Billing.Contracts.IPlatformPrebillItems, Preload.NoPlatformPrebillItems>(); // Billing replaces it
        services.AddScoped<IUnbilledWork, UnbilledWork>();
        services.AddScoped<ICategoryDirectory, CategoryDirectory>();
        services.AddScoped<IProfessionalPeriods, ProfessionalPeriods>();
        services.AddScoped<IReviewEditChoices, ReviewEditChoicesReader>(); // the grid's comboboxes (prebill-review-ux-v2 §4.1)
        services.AddOutboxHandler<PersonNamesChangedHandler>(); // a renamed Person moves the choices' stamp
        services.AddScoped<ITimeEntryFacts, TimeEntryFacts>();
        services.AddScoped<ITimeEntryVisibility, TimeEntryVisibility>();
        services.AddScoped<IPrebillItems, PrebillItems>(); // Billing's Pre-bill units (docs/specs/prebill-emission.md §3.7)
        // The item-status consumer (docs/specs/invoices.md §3.4.1): a Pre-bill's entries Billed, back on it or released after an act's commit.
        services.TryAddSingleton(new PrebillItemSyncOptions());
        services.AddOutboxHandler<PrebillItemStatusHandler>();
        services.AddScoped<IPrebillItemProgress, PrebillItemProgress>();
        services.AddScoped<ITimeBillingReview, TimeBillingReview>(); // what a held Pre-bill waits for (ADR-0053 §8)
        services.AddScoped<MatterLookupService>();
        services.AddScoped<ITenantSettingsProvider, TimeExpenseSettings>();
        services.AddScoped<LegalDesk.Platform.Calendar.Contracts.IFirmHolidayGuard, CutoffHolidayGuard>();
        services.AddScoped<MergedPersonRepair>();
        services.AddScoped<IPersonsMergedHandler, PersonsMergedHandler>();
        services.AddScoped<MatterReviewRoutes>(); // the Matter review route read model (ADR-0053 §3)
        services.AddScoped<IMatterReviewRouteHandler, MatterReviewRouteHandler>();
        services.AddScoped<LegalDesk.Platform.Jobs.Contracts.IPeriodicJob, MatterReviewRouteReconciliation>();
        services.AddScoped<LegalDesk.Platform.Jobs.Contracts.IPeriodicJob, MissingTimeReminders>();
        services.AddScoped<IPreloadStep, MatterReviewRoutePreload>();
        services.AddScoped<IDataIssueRecords, TimeExpenseDataIssueRecords>();
        services.AddScoped<IPreloadStep, ProfessionalsPreload>();
        services.AddScoped<IPreloadStep, TimeEntriesPreload>();
        services.AddScoped<IPreloadStep, FavoriteMattersPreload>();
        services.AddScoped<IPreloadStep, TimersPreload>();
        services.AddScoped<IPreloadStep, ScheduledVacationsPreload>();
        services.AddScoped<IPreloadStep, SharedEntriesPreload>();
        services.AddScoped<IPreloadStep, NarrativeShortcutsPreload>();
        services.AddScoped<IPreloadStep, TimeExpenseSettingsPreload>();
        services.AddScoped<IPreloadStep, CutoffSettingsPreload>();
        services.AddScoped<IPreloadStep, WorkGroupsPreload>();

        // Home Dashboard (ADR-0040, docs/specs/home-dashboard.md §4): working days from the business-day calendar (holidays
        // excluded) and the Missing Time window from the Cut-off (ADR-0042).
        services.TryAddScoped<IWorkingDays, CalendarWorkingDays>();
        services.TryAddScoped<IOpenPeriods, CutoffOpenPeriods>();
        services.AddScoped<OwnProfessional>();
        services.AddDataset<TimeEntriesDataset>();
        services.AddDataset<ProfessionalDaysDataset>();
        services.AddWidget<MyHoursTargetWidget>();
        services.AddWidget<MissingTimeWidget>();
        services.AddWidget<MyHoursByMatterWidget>();
        services.AddWidget<UnbilledWidget>();
        services.AddListExportSource<TimeEntryExportSource>();
        services.AddListExportSource<ProfessionalExportSource>();
        services.AddListExportSource<WorkGroupExportSource>();
        services.AddListExportSource<NarrativeShortcutExportSource>();
        return services;
    }

    public static IEndpointRouteBuilder MapTimeExpenseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ProfessionalEndpoints.Map(endpoints);
        TimeEntryEndpoints.Map(endpoints);
        CutoffExceptionEndpoints.Map(endpoints);
        TimeApprovalEndpoints.Map(endpoints);
        WorkGroupEndpoints.Map(endpoints);
        EbillingEndpoints.Map(endpoints);
        TimerEndpoints.Map(endpoints);
        ScheduledVacationEndpoints.Map(endpoints);
        SharedEntryEndpoints.Map(endpoints);
        NarrativeShortcutEndpoints.Map(endpoints);
        return endpoints;
    }
}
