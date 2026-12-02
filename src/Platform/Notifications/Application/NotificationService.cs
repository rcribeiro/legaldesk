using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using LegalDesk.Platform.Notifications.Domain;
using LegalDesk.Platform.Notifications.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Notifications.Application;

/// <summary>
/// Stores each notification as the recipient chose for its kind (in the bell, by e-mail, both or neither) and queues its e-mail as a
/// job of the worker (<see cref="EmailJob"/>), which retries when the mail server is down.
/// </summary>
internal sealed class NotificationService(NotificationsDbContext db, IEnumerable<NotificationKind> kinds, IJobQueue jobs, TimeProvider clock) : INotifications
{
    /// <summary>The bell shows at most this many, newest first.</summary>
    public const int BellSize = 50;

    public async Task NotifyAsync(Notice notice, CancellationToken cancellationToken)
    {
        var kind = kinds.FirstOrDefault(k => k.Key == notice.Kind)
            ?? throw new InvalidOperationException($"Notification kind '{notice.Kind}' is not registered.");
        var (inApp, email) = await ChoiceAsync(notice.Recipient, kind, cancellationToken);
        if (!inApp && !email)
        {
            return;
        }

        var notification = Notification.Create(notice.Recipient, kind.Key, notice.Values, notice.Link, inApp, email, clock.GetUtcNow());
        db.Notifications.Add(notification);
        await db.SaveChangesAsync(cancellationToken);
        if (email)
        {
            await QueueEmailAsync(notification.Id, notice.Recipient, cancellationToken);
        }
    }

    /// <summary>One indexed delete (recipient first); an e-mail already sent stays sent, one still queued finds nothing to send.</summary>
    public async Task WithdrawAsync(string recipient, string kind, string link, CancellationToken cancellationToken) =>
        await db.Notifications.Where(n => n.Recipient == recipient && n.Kind == kind && n.Link == link && n.ReadAt == null)
            .ExecuteDeleteAsync(cancellationToken);

    /// <summary>
    /// Queues a notification's e-mail, once: it first claims the notification (a conditional update of <c>EmailQueuedAt</c> from
    /// null), so two workers' outboxes can't both queue it; a queue that then fails gives the claim back for the outbox to retry.
    /// The e-mail job also checks <c>EmailedAt</c> before sending. Returns whether this call queued it.
    /// </summary>
    public async Task<bool> QueueEmailAsync(Guid notificationId, string recipient, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (await db.Notifications.Where(n => n.Id == notificationId && n.EmailQueuedAt == null && n.EmailedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.EmailQueuedAt, now), ct) == 0)
        {
            return false; // queued by someone else
        }

        try
        {
            await jobs.EnqueueAsync(EmailJob.Kind, notificationId, recipient, ct);
            return true;
        }
        catch (Exception)
        {
            // Left for the outbox (NotificationsOutbox): give the claim back.
            await db.Notifications.Where(n => n.Id == notificationId && n.EmailQueuedAt == now)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.EmailQueuedAt, (DateTimeOffset?)null), CancellationToken.None);
            if (ct.IsCancellationRequested)
            {
                throw;
            }

            return false;
        }
    }

    public async Task<(bool InApp, bool Email)> ChoiceAsync(string recipient, NotificationKind kind, CancellationToken ct)
    {
        var chosen = await db.Preferences.AsNoTracking().FirstOrDefaultAsync(p => p.Recipient == recipient && p.Kind == kind.Key, ct);
        return chosen is null ? (true, kind.EmailByDefault) : (chosen.InApp, chosen.Email);
    }

    public async Task<BellView> BellAsync(string recipient, CancellationToken ct)
    {
        var shown = db.Notifications.AsNoTracking().Where(n => n.Recipient == recipient && n.InApp);
        var items = await shown.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(BellSize)
            .Select(n => new NotificationView(n.Id, n.Kind, n.Values, n.Link, n.CreatedAt, n.ReadAt)).ToListAsync(ct);
        return new BellView(await UnreadAsync(recipient, ct), items);
    }

    public Task<int> UnreadAsync(string recipient, CancellationToken ct) =>
        db.Notifications.CountAsync(n => n.Recipient == recipient && n.InApp && n.ReadAt == null, ct);

    /// <summary>Marks one of the recipient's notifications read; false when it isn't theirs.</summary>
    public async Task<bool> MarkReadAsync(string recipient, Guid id, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var changed = await db.Notifications.Where(n => n.Id == id && n.Recipient == recipient && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
        return changed == 1 || await db.Notifications.AnyAsync(n => n.Id == id && n.Recipient == recipient, ct);
    }

    public async Task MarkAllReadAsync(string recipient, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.Notifications.Where(n => n.Recipient == recipient && n.ReadAt == null).ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
    }

    public async Task<IReadOnlyList<PreferenceView>> PreferencesAsync(string recipient, CancellationToken ct)
    {
        var chosen = await db.Preferences.AsNoTracking().Where(p => p.Recipient == recipient).ToDictionaryAsync(p => p.Kind, StringComparer.Ordinal, ct);
        return kinds.OrderBy(k => k.Key, StringComparer.Ordinal)
            .Select(k => chosen.TryGetValue(k.Key, out var p)
                ? new PreferenceView(k.Key, p.InApp, p.Email, k.EmailByDefault)
                : new PreferenceView(k.Key, true, k.EmailByDefault, k.EmailByDefault))
            .ToList();
    }

    /// <summary>Saves the recipient's choice for a kind; false when the kind doesn't exist.</summary>
    public async Task<bool> SetPreferenceAsync(string recipient, string kind, bool inApp, bool email, CancellationToken ct)
    {
        if (kinds.All(k => k.Key != kind))
        {
            return false;
        }

        var row = await db.Preferences.FirstOrDefaultAsync(p => p.Recipient == recipient && p.Kind == kind, ct);
        if (row is null)
        {
            row = NotificationPreference.Create(recipient, kind);
            db.Preferences.Add(row);
        }

        row.Set(inApp, email, clock.GetUtcNow());
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The same choice saved from another tab at the same moment: the last write wins.
            db.ChangeTracker.Clear();
            row = await db.Preferences.FirstAsync(p => p.Recipient == recipient && p.Kind == kind, ct);
            row.Set(inApp, email, clock.GetUtcNow());
            await db.SaveChangesAsync(ct);
        }

        return true;
    }
}

internal sealed record NotificationView(Guid Id, string Kind, IReadOnlyDictionary<string, string> Values, string Link, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

internal sealed record BellView(int Unread, IReadOnlyList<NotificationView> Items);

internal sealed record PreferenceView(string Kind, bool InApp, bool Email, bool EmailByDefault);
