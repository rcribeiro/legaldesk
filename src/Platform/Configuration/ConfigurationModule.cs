using LegalDesk.Platform.Configuration.Api;
using LegalDesk.Platform.Configuration.Application;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Contracts.Expressions;
using LegalDesk.Platform.Configuration.Infrastructure;
using LegalDesk.Platform.Configuration.Infrastructure.Expressions;
using LegalDesk.Platform.Configuration.WorkflowTemplates;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Configuration;

/// <summary>Registers the Configuration module with a host. Runtime configuration engine: Dossier Types, Custom Fields, Custom Records, Layouts (ADR-0019).</summary>
public static class ConfigurationModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "configuration";

    public static IServiceCollection AddConfigurationModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<ConfigurationDbContext, OracleConfigurationDbContext>(Name);
        services.AddMemoryCache();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IExpressionEngine, CelExpressionEngine>();
        services.AddScoped<ConfigurationValidator>();
        services.AddScoped<ConfigurationService>();
        services.AddScoped<UserPreferenceService>();
        services.AddScoped<IUserPreferences>(sp => sp.GetRequiredService<UserPreferenceService>());
        services.AddSingleton<ILayoutRules, LayoutRules>();
        services.AddScoped<IRecordValidator, RecordValidator>();
        services.AddScoped<IConfigurationReader>(sp => sp.GetRequiredService<ConfigurationService>());
        services.AddScoped<ITenantSettings>(sp => sp.GetRequiredService<ConfigurationService>());

        // Workflow Templates (ADR-0059): the released files, parsed once per process; preview and apply per request.
        services.AddWorkflowTemplates();
        return services;
    }

    public static IEndpointRouteBuilder MapConfigurationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ConfigurationEndpoints.Map(endpoints);
        UserPreferenceEndpoints.Map(endpoints);
        WorkflowTemplateEndpoints.Map(endpoints);
        return endpoints;
    }
}
