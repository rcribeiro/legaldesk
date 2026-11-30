using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Domain;
using LegalDesk.Platform.Notifications.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Notifications.Application;

/// <summary>Deletes notifications older than 90 days (ADR-0047 §10), once a day per Tenant.</summary>
internal sealed class NotificationsCleanup(NotificationsDbContext db, TimeProvider clock) : IPeriodicJob
{
    public string Name => "notifications-cleanup";

    public TimeSpan Interval => TimeSpan.FromDays(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var before = clock.GetUtcNow() - Notification.KeptFor;
        await db.Notifications.Where(n => n.CreatedAt < before).ExecuteDeleteAsync(cancellationToken);
    }
}
