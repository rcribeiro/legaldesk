using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Indicators.Api;
using LegalDesk.Platform.Indicators.Application;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Infrastructure;
using LegalDesk.Platform.Indicators.Preload;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Caching;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Indicators;

/// <summary>
/// Registers the Indicators module (docs/specs/billing-methods-m3b.md §3.5): the Tenant's currencies, Exchange Rates and Correction
/// Indexes, and their import from the Banco Central (PTAX, SGS). Registered after Calendar (the rate look-back counts Business
/// Days) and before Billing, which reads them through <see cref="IExchangeRates"/> and <see cref="ICorrectionIndexes"/>.
/// </summary>
public static class IndicatorsModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "indicators";

    public static IServiceCollection AddIndicatorsModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<IndicatorsDbContext, OracleIndicatorsDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        // Read when first needed, so a host's (or a test's) settings apply; Enabled = false for installations without internet.
        services.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection(BcbOptions.Section).Get<BcbOptions>() ?? new BcbOptions());
        services.AddBoundedCache<BcbClient>("indicators.bcb", 1024 * 1024);
        services.AddHttpClient(BcbClient.HttpClientName, http =>
        {
            http.Timeout = TimeSpan.FromSeconds(30);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("LegalDesk/2027"); // a generic client name, no customer data
        });
        services.AddSingleton<BcbClient>();
        services.AddScoped<ExchangeRateService>();
        services.AddScoped<IExchangeRates>(sp => sp.GetRequiredService<ExchangeRateService>());
        services.AddScoped<CorrectionIndexService>();
        services.AddScoped<ICorrectionIndexes>(sp => sp.GetRequiredService<CorrectionIndexService>());
        services.AddScoped<CurrencyService>();
        services.AddScoped<ICurrencies>(sp => sp.GetRequiredService<CurrencyService>());
        services.AddScoped<ITenantSettingsProvider, IndicatorsSettings>();
        services.AddScoped<IndicatorsImport>();
        services.AddPeriodicJob<IndicatorsImportJob>();
        services.AddScoped<IPreloadStep, IndicatorsPreload>();
        services.AddScoped<LegalDesk.Platform.DataIssues.Contracts.IDataIssueRecords, IndicatorsDataIssueRecords>();
        return services;
    }

    public static IEndpointRouteBuilder MapIndicatorsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        IndicatorsEndpoints.Map(endpoints);
        return endpoints;
    }
}
