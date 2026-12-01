using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Messaging.Application;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Messaging.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Messaging;

/// <summary>
/// Registers the Messaging module: the transactional outbox's table (<c>outbox_message</c>) and its dispatcher, which the worker runs
/// per Tenant as a periodic job (ADR-0041 §3, §4). Registered before the modules that publish to it.
/// </summary>
public static class MessagingModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "messaging";

    public static IServiceCollection AddMessagingModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<MessagingDbContext, OracleMessagingDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<OutboxDispatcher>();
        services.AddScoped<IPeriodicJob>(sp => sp.GetRequiredService<OutboxDispatcher>());
        services.AddScoped<IOutboxStatus, OutboxStatus>();
        services.AddScoped<IOutboxDrain, OutboxDrain>();
        services.AddScoped<IOutboxClaims, OutboxClaims>();
        return services;
    }
}
