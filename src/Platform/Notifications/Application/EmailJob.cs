using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using LegalDesk.Platform.Notifications.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Notifications.Application;

/// <summary>
/// Sends one notification's e-mail, in the recipient's language (their <c>locale</c> preference; pt-BR when they chose none), to the
/// address in their last sign-in. A mail server that is down is a technical failure: the runner retries it.
/// </summary>
internal sealed class EmailJob(
    NotificationsDbContext db, IEnumerable<NotificationKind> kinds, IUserDirectory users, IUserPreferences preferences, IEmailSender sender,
    EmailOptions options, TimeProvider clock) : IJobHandler
{
    public const string Kind = "notification-email";

    string IJobHandler.Kind => Kind;

    public JobLimits Limits { get; } = new(PerTenant: 4, Timeout: TimeSpan.FromMinutes(2), MaxAttempts: 5, Light: true);

    public async Task RunAsync(JobRun run, CancellationToken cancellationToken)
    {
        var notification = await db.Notifications.FirstOrDefaultAsync(n => n.Id == run.SubjectId, cancellationToken);
        if (notification is null || notification.EmailedAt is not null)
        {
            return; // deleted, or sent by an earlier run that died before it ended
        }

        var kind = kinds.FirstOrDefault(k => k.Key == notification.Kind) ?? throw new JobFailedException("unknown-kind");
        var contact = await users.ContactAsync(notification.Recipient, cancellationToken);
        if (contact?.Email is not { Length: > 0 } address)
        {
            throw new JobFailedException("no-email-address");
        }

        var chosen = await preferences.GetAsync(notification.Recipient, IUserPreferences.Locale, cancellationToken);
        var locale = chosen is not null && EmailOptions.Locales.Contains(chosen) ? chosen : "pt-BR";
        var text = kind.Email(locale, notification.Values);
        var link = options.AppUrl is { Length: > 0 } app ? $"{app.TrimEnd('/')}{notification.Link}" : notification.Link;
        await sender.SendAsync(new EmailMessage(address, contact.Name, text.Subject, $"{text.Body}\n\n{link}\n\n{EmailOptions.Footer(locale)}"), cancellationToken);
        notification.MarkEmailed(clock.GetUtcNow());
        await db.SaveChangesAsync(CancellationToken.None);
    }

    public Task EndedAsync(JobEnd end, CancellationToken cancellationToken) => Task.CompletedTask; // the bell still has it
}
