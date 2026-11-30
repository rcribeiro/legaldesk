using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Api;
using LegalDesk.Platform.Notifications.Application;
using LegalDesk.Platform.Notifications.Contracts;
using LegalDesk.Platform.Notifications.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Notifications;

/// <summary>
/// Registers the Notifications module (ADR-0047 §10): <see cref="INotifications"/> for other modules, the bell and Preferências ›
/// Notificações for Users, and the e-mail job the worker runs (SMTP through MailKit; configuration section <c>Email</c>).
/// </summary>
public static class NotificationsModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "notifications";

    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddTenantDbContext<NotificationsDbContext, OracleNotificationsDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(configuration.GetSection(EmailOptions.Section).Get<EmailOptions>() ?? new EmailOptions());
        services.TryAddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddScoped<NotificationService>();
        services.AddScoped<INotifications>(sp => sp.GetRequiredService<NotificationService>());
        services.AddJobHandler<EmailJob>();
        services.AddPeriodicJob<NotificationsCleanup>();
        services.AddPeriodicJob<NotificationsOutbox>();
        return services;
    }

    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        NotificationEndpoints.Map(endpoints);
        return endpoints;
    }
}
