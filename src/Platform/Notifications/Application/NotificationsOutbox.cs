using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Notifications.Application;

/// <summary>
/// The e-mail outbox: every minute, queues the e-mails of notifications saved without one (the queue failed after the notification
/// was saved). Older than a minute only, so it never races the notifier's own queueing.
/// </summary>
internal sealed class NotificationsOutbox(NotificationsDbContext db, NotificationService notifications, TimeProvider clock) : IPeriodicJob
{
    public string Name => "notifications-outbox";

    public TimeSpan Interval => TimeSpan.FromMinutes(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var before = clock.GetUtcNow().AddMinutes(-1);
        var pending = await db.Notifications.AsNoTracking()
            .Where(n => n.Email && n.EmailQueuedAt == null && n.EmailedAt == null && n.CreatedAt < before)
            .OrderBy(n => n.CreatedAt).Select(n => new { n.Id, n.Recipient }).Take(500).ToListAsync(cancellationToken);
        foreach (var n in pending)
        {
            await notifications.QueueEmailAsync(n.Id, n.Recipient, cancellationToken);
        }
    }
}
