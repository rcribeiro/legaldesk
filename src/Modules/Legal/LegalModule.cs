using LegalDesk.Modules.Legal.Api;
using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.Legal.Infrastructure.CompanyRegistry;
using LegalDesk.Modules.Legal.Preload;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Modules.Legal;

/// <summary>Registers the Legal module with a host. Clients and Matters (golden module), later Dossiers, Lawsuits, Deadlines, Publications.</summary>
public static class LegalModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "legal";

    public static IServiceCollection AddLegalModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<LegalDbContext, OracleLegalDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<LegalClock>();
        services.AddSingleton<IConfigurableEntity, ClientEntity>();
        services.AddSingleton<IConfigurableEntity, MatterEntity>();
        services.AddScoped<ClientService>();
        services.AddScoped<MatterService>();
        services.AddScoped<MatterRouteNotifier>();
        services.AddScoped<PersonMergeService>();
        services.AddScoped<PersonService>();
        services.AddScoped<Demo.LegalDemoData>(); // the demo Tenant's seed only (make seed)
        services.AddScoped<ReferenceListService>();
        services.AddScoped<RecordReferences>();
        services.AddScoped<ReferenceListDirectory>();
        services.AddScoped<IReferenceLists>(sp => sp.GetRequiredService<ReferenceListDirectory>());
        services.AddScoped<IOfficeLocations>(sp => sp.GetRequiredService<ReferenceListDirectory>());
        services.AddScoped<IPersonDirectory, PersonDirectory>();
        services.AddScoped<IMatterDirectory, MatterDirectory>();
        services.AddScoped<IMatterSearch, MatterSearchService>();
        services.AddScoped<MatterNumbering>();
        services.AddScoped<IMatterCodeRewrite, MatterCodeRewrite>();
        services.AddScoped<LegalDesk.Platform.Jobs.Contracts.IPeriodicJob, MatterCodeRewriteJob>();
        services.AddScoped<ITenantSettingsProvider, LegalSettings>();
        services.AddScoped<IPreloadStep, NumberingSettingsPreload>();
        services.AddScoped<IClientDirectory, ClientDirectory>();
        services.AddScoped<IPreloadStep, ReferenceListsPreload>();
        services.AddScoped<IPreloadStep, ClientsAndMattersPreload>();
        services.AddScoped<IPreloadStep, ProfessionalReferencesPreload>();
        services.AddScoped<IDataIssueRecords, LegalDataIssueRecords>();

        // CNPJ lookup (ADR-0027): CompanyRegistry:Enabled / CompanyRegistry:BaseUrl.
        services.AddMemoryCache();
        services.AddSingleton(sp =>
        {
            var options = new CompanyRegistryOptions();
            sp.GetRequiredService<IConfiguration>().GetSection("CompanyRegistry").Bind(options);
            return options;
        });
        services.AddHttpClient<ICompanyRegistry, BrasilApiCompanyRegistry>((sp, http) =>
        {
            http.BaseAddress = new Uri(sp.GetRequiredService<CompanyRegistryOptions>().BaseUrl);
            http.Timeout = TimeSpan.FromSeconds(5);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("LegalDesk/2027"); // a generic client name, no customer data
        });
        services.AddListExportSource<ClientExportSource>();
        services.AddListExportSource<MatterExportSource>();
        services.AddListExportSource<ReferenceListExportSource>();
        return services;
    }

    public static IEndpointRouteBuilder MapLegalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ClientEndpoints.Map(endpoints);
        MatterEndpoints.Map(endpoints);
        PersonEndpoints.Map(endpoints);
        ReferenceListEndpoints.Map(endpoints);
        return endpoints;
    }
}
