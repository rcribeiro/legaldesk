using LegalDesk.Modules.Billing.Api;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Caching;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Modules.Billing;

/// <summary>
/// Registers the Billing module with a host: Fee Types and Billing Arrangements (ADR-0045), Rate Tables and Matter Rate Terms (ADR-0039); later Pre-bills, Invoices and Service
/// Tax Invoices. Registered after Legal and Time &amp; Expense, whose tables it references (ADR-0031).
/// </summary>
public static class BillingModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "billing";

    public static IServiceCollection AddBillingModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<BillingDbContext, OracleBillingDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<BillingClock>();
        services.AddScoped<FeeTypeService>();
        services.AddScoped<BillingCurrencies>();
        services.AddScoped<RateTableService>();
        services.AddScoped<MatterRateTermsService>();
        services.AddScoped<RateRuleService>();
        services.AddScoped<RateContextLoader>();
        services.AddScoped<ValuationService>();
        services.AddScoped<ValuationWriter>();
        services.AddScoped<ValuationQueries>();
        services.AddScoped<ValuationChecks>();
        services.AddScoped<IValuationReadiness, ValuationReadiness>();
        services.AddOutboxHandler<ValuationOutboxHandler>();
        services.AddScoped<Application.Prebills.PrebillSectionNamesRefresh>();
        services.AddOutboxHandler<Application.Prebills.MatterChangedHandler>(); // the sections' names (ux-v2 §11, step 8b2c)
        services.AddOutboxHandler<Application.Prebills.PersonRenamedHandler>();
        services.AddOutboxHandler<Application.Prebills.ProfessionalRenamedHandler>();
        // invoices.md §3.4.1 (plan step 4c): Time & Expense pages a Pre-bill's time lines and reports each generation done.
        services.AddScoped<IPrebillLineSources, Application.Invoices.PrebillLineSources>();
        services.AddOutboxHandler<Application.Invoices.PrebillItemStatusDoneHandler>();
        services.AddPeriodicJob<ValuationCheckJob>();
        services.AddScoped<LegalDesk.Platform.Migration.Contracts.IPreloadStep, Preload.RatesPreload>();
        services.AddScoped<LegalDesk.Platform.Migration.Contracts.IPreloadStep, Preload.ValuationParityPreload>();
        services.AddScoped<LegalDesk.Platform.DataIssues.Contracts.IDataIssueRecords, BillingDataIssueRecords>();
        services.AddScoped<Api.ValuationParityQueries>();
        services.AddListExportSource<Api.ValuationParityExportSource>();
        services.AddScoped<LegalDesk.Platform.Migration.Contracts.IPreloadStep, Preload.PrebillParityPreload>();
        services.AddScoped<Api.PrebillParityQueries>();
        services.AddListExportSource<Api.PrebillParityExportSource>();
        services.AddListExportSource<Api.RateRuleExportSource>();
        services.AddListExportSource<Api.RateTableExportSource>();
        // Billing's Tenant Settings (valuation rounding; hold Pre-bills until time is reviewed, ADR-0053 §8) and the hold check.
        services.AddScoped<LegalDesk.Platform.Configuration.Contracts.ITenantSettingsProvider, BillingSettings>();
        services.AddScoped<PrebillHold>();
        services.AddScoped<BillingArrangementService>();
        services.AddScoped<ChildCoverage>();
        services.AddScoped<Demo.BillingDemoData>(); // the demo Tenant's seed only (make seed)
        services.AddScoped<MatterBillingSetup>();
        services.AddScoped<IMatterBillingSetup>(sp => sp.GetRequiredService<MatterBillingSetup>());
        services.AddScoped<CoverageCheck>();
        services.AddScoped<CapLedgerCheck>();
        services.AddScoped<BillingIssueService>();
        services.AddDataset<Dashboard.BillingIssuesDataset>();
        services.AddWidget<Dashboard.BillingIssuesWidget>();
        services.AddScoped<IWorkRecordedHandler, WorkRecordedHandler>();
        services.AddScoped<IPersonsMergedHandler, PersonsMergedHandler>();
        services.AddScoped<IPersonRoleReferences, PersonRoleReferences>();
        services.AddScoped<IBillingCoverage, BillingCoverageDirectory>();
        services.AddListExportSource<Api.BillingArrangementExportSource>();
        services.AddListExportSource<Api.FeeTypeExportSource>();
        services.AddScoped<EbillingProfileService>();
        services.AddScoped<IEbillingProfiles, EbillingProfiles>(); // replaces Time & Expense's fallback (ADR-0037 §2)
        services.AddScoped<IPlatformPrebillItems, Application.Prebills.PlatformPrebillItems>(); // replaces Time & Expense's fallback (its Pre-load asks)
        services.AddListExportSource<Api.BillingIssueExportSource>();
        services.AddScoped<FixedFeeService>();
        services.AddScoped<CapLedgerService>();
        services.AddScoped<ClientLeadDaysService>();
        services.AddScoped<InvoiceSeriesService>(); // invoices.md §3.3
        services.AddScoped<ClientPaymentTermsService>(); // invoices.md §3.5
        services.AddScoped<Application.Invoices.DraftInvoiceService>(); // invoices.md §3.4.2 (plan step 3a)
        services.AddJobHandler<Application.Invoices.DraftInvoiceIssuer>();
        services.TryAddSingleton<Application.Invoices.IIssueCheckpoints, Application.Invoices.NoIssueCheckpoints>();
        services.TryAddSingleton<Application.Invoices.IDatabaseClock, Application.Invoices.DatabaseClock>();
        services.AddScoped<Application.Invoices.DraftInvoiceExports>();
        services.AddListExportSource<Api.DraftInvoiceExportSource>();
        services.AddScoped<Application.Invoices.InvoiceService>(); // invoices.md §3.4.5 (plan step 4b-2)
        services.AddScoped<Application.Invoices.InvoiceCancelService>(); // invoices.md §3.7.5 (plan step 7)
        services.TryAddSingleton(new Application.Invoices.InvoiceLimits());
        services.AddListExportSource<Api.InvoiceExportSource>();
        services.AddScoped<LegalDesk.Platform.Migration.Contracts.IPreloadStep, Preload.PaymentTermsPreload>(); // invoices.md §6.2
        services.AddScoped<LegalDesk.Platform.Configuration.Contracts.ITenantSettingsProvider, InvoiceSettings>();
        services.AddScoped<LegalDesk.Platform.Migration.Contracts.IPreloadStep, Preload.InvoiceSeriesPreload>(); // invoices.md §6.3
        services.AddScoped<LegalDesk.Platform.Migration.Contracts.IPreloadStep, Preload.FixedFeeSettingsPreload>();
        services.AddScoped<LegalDesk.Platform.Configuration.Contracts.ITenantSettingsProvider, FixedFeeSettings>();
        services.AddScoped<LegalDesk.Platform.Configuration.Contracts.ITenantSettingsProvider, CapSettings>();
        services.AddScoped<Application.Prebills.PrebillReviewerSettings>();
        services.AddScoped<LegalDesk.Platform.Configuration.Contracts.ITenantSettingsProvider>(sp => sp.GetRequiredService<Application.Prebills.PrebillReviewerSettings>()); // ADR-0060

        // Pre-bills and their batches (ADR-0047, ADR-0055; docs/specs/prebill-emission.md §3.10). Emission itself is plan step 7.
        services.AddScoped<Application.Prebills.PrebillService>();
        services.TryAddSingleton(new Application.Prebills.PrebillLineFilterOptions());
        services.AddScoped<Application.Prebills.PrebillInstructions>();
        services.AddScoped<Application.Prebills.PrebillExports>();
        services.AddListExportSource<Api.PrebillExportSource>();
        services.AddListExportSource<Api.PrebillLineExportSource>();
        services.AddListExportSource<Api.PrebillProfessionalExportSource>();
        services.AddScoped<Application.Prebills.PrebillBatchService>();
        services.AddScoped<Application.Prebills.PrebillBatchProgress>();
        services.TryAddScoped<Application.Prebills.IPrebillGenerator, Application.Prebills.EmissionGenerator>();
        services.TryAddSingleton<Application.Prebills.EmissionOptions>();
        services.AddScoped<Application.Prebills.PrebillValuesChanged>();
        services.AddScoped<Application.Prebills.IValuationReader, Application.Prebills.ValuationReader>();
        services.AddJobHandler<Application.Prebills.PrebillBatchExpansion>();
        services.AddJobHandler<Application.Prebills.PrebillUnitRunner>();
        // The stored layers and their recompute (prebill-review §3.8): local by difference, the re-spread in the background, the nightly check.
        services.AddScoped<Application.Prebills.PrebillRecompute>();
        services.AddScoped<Application.Prebills.PrebillLayerWriter>();
        services.AddScoped<Application.Prebills.PrebillRespreadKick>();
        services.AddScoped<Application.Prebills.PrebillReviewRequests>();
        services.AddScoped<Application.Prebills.PrebillEditChoices>(); // the grid's comboboxes, cached per Pre-bill (prebill-review-ux-v2 §4.1)
        services.AddBoundedCache<Application.Prebills.PrebillLineSummaries>("billing.prebill-lines-summary", Application.Prebills.PrebillService.SummarySizeLimitBytes);
        services.AddBoundedCache<Application.Prebills.PrebillEditChoices>("billing.prebill-edit-choices", Application.Prebills.PrebillEditChoices.SizeLimitBytes);
        services.AddScoped<Application.Prebills.PrebillReviewEdits>(); // review edits written to the Time Entry (prebill-review §3.1, plan step 8)
        services.AddScoped<Application.Prebills.PrebillEditTotal>(); // Edit Total and its undo (prebill-review §3.5, §3.8.7, plan step 10)
        services.TryAddSingleton(new Application.Prebills.EditTotalLimits()); // 500 lines synchronous; only tests change it
        services.AddScoped<Application.Prebills.PrebillReviewerFlows>();
        services.AddScoped<Application.Prebills.UnitMatterSummaries>();
        services.AddScoped<Application.Prebills.PrebillReviewerRights>();
        services.AddScoped<Application.Prebills.PrebillSectionReview>();
        services.TryAddSingleton(new Application.Prebills.PrebillReviewOptions());
        services.AddJobHandler<Application.Prebills.PrebillRespread>();
        services.AddScoped<LegalDesk.Platform.Jobs.Contracts.IPeriodicJob, Application.Prebills.PrebillLayerCheck>();
        services.AddSingleton<Application.Integrity.IntegrityCheckOptions>();
        services.AddScoped<Application.Integrity.BillingIntegrityCheck>(); // billing-integrity-check.md
        services.AddScoped<LegalDesk.Platform.Jobs.Contracts.IPeriodicJob>(sp => sp.GetRequiredService<Application.Integrity.BillingIntegrityCheck>());
        services.AddScoped<Application.Integrity.IntegrityFindings>();
        services.AddScoped<LegalDesk.Platform.Migration.Contracts.IPreloadStep, Preload.BillingArrangementsPreload>(); // billing-arrangements §8
        services.AddScoped<LegalDesk.Platform.DataIssues.Contracts.IDataIssueRecords, InstalmentDataIssueRecords>();
        return services;
    }

    /// <summary>Runs the billing integrity check now for the Tenant of this scope (<c>make integrity-check</c>; the Worker runs it nightly).</summary>
    public static async Task<(int Checked, int Found, int Resolved, int Dropped, int Skipped)> RunIntegrityCheckAsync(IServiceProvider tenantServices, CancellationToken ct)
    {
        var run = await tenantServices.GetRequiredService<Application.Integrity.BillingIntegrityCheck>().RunNowAsync(ct);
        return (run.Checked, run.Found, run.Resolved, run.Dropped, run.Skipped);
    }

    /// <summary>Runs the Coverage Check for the Tenant of this scope (the Worker's nightly job).</summary>
    public static Task<CoverageCheckResult> RunCoverageCheckAsync(IServiceProvider tenantServices, CancellationToken ct) =>
        tenantServices.GetRequiredService<CoverageCheck>().CheckAsync(null, CoverageCheck.SystemUser, ct);

    /// <summary>Checks the running cap amounts against the Cap Ledger for the Tenant of this scope (the Worker's nightly job).</summary>
    public static Task<CapLedgerCheckResult> RunCapLedgerCheckAsync(IServiceProvider tenantServices, CancellationToken ct) =>
        tenantServices.GetRequiredService<CapLedgerCheck>().CheckAsync(ct);

    /// <summary>Runs the Coverage Checks Users asked for in the Tenant of this scope; how many requests it ran (the Worker's poll).</summary>
    public static Task<int> RunRequestedCoverageChecksAsync(IServiceProvider tenantServices, CancellationToken ct) =>
        tenantServices.GetRequiredService<CoverageCheck>().RunRequestedAsync(ct);

    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        FeeTypeEndpoints.Map(endpoints);
        BillingArrangementEndpoints.Map(endpoints);
        EbillingProfileEndpoints.Map(endpoints);
        RateEndpoints.Map(endpoints);
        RateRuleEndpoints.Map(endpoints);
        ValuationParityEndpoints.Map(endpoints);
        PrebillParityEndpoints.Map(endpoints);
        FixedFeeEndpoints.Map(endpoints);
        PrebillEndpoints.Map(endpoints);
        PrebillInstructionEndpoints.Map(endpoints);
        InvoiceSeriesEndpoints.Map(endpoints);
        PaymentTermsEndpoints.Map(endpoints);
        DraftInvoiceEndpoints.Map(endpoints);
        InvoiceEndpoints.Map(endpoints);
        IntegrityEndpoints.Map(endpoints);
        InvoiceCancelEndpoints.Map(endpoints);
        return endpoints;
    }
}
