using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Notifications.Contracts;

/// <summary>
/// Tells a User that something happened (ADR-0047 §10): in the app (the bell) and, if they chose it, by e-mail, as each User sets
/// per <see cref="NotificationKind"/> in Preferências › Notificações. A notification says only what the kind's text says with its
/// <see cref="Notice.Values"/> and links to a page of the app, never to a file or record data (ADR-0048 §7).
/// </summary>
public interface INotifications
{
    Task NotifyAsync(Notice notice, CancellationToken cancellationToken);

    /// <summary>
    /// Takes back the unread notifications of <paramref name="kind"/> for <paramref name="recipient"/> that link to
    /// <paramref name="link"/>, when what they announced no longer stands (a shared entry withdrawn or already answered). Read ones stay.
    /// </summary>
    Task WithdrawAsync(string recipient, string kind, string link, CancellationToken cancellationToken);
}

/// <summary>
/// One notification for <paramref name="Recipient"/> (sign-in name). <paramref name="Values"/> fill the kind's texts (the web's
/// in-app text and the e-mail's); <paramref name="Link"/> is a path of the app, e.g. <c>/exports?id=…</c>.
/// </summary>
public sealed record Notice(string Recipient, string Kind, IReadOnlyDictionary<string, string> Values, string Link);

/// <summary>
/// An event Users may be notified of, registered by the module that raises it (<see cref="NotificationServiceCollectionExtensions.AddNotificationKind"/>).
/// <paramref name="Key"/>: e.g. <c>export.finished</c>. <paramref name="EmailByDefault"/>: whether a User who chose nothing gets the
/// e-mail (in-app is on by default). <paramref name="Email"/>: the e-mail's subject and text in a language (<c>pt-BR</c>, <c>en</c>,
/// <c>es</c>) from the notice's values; never personal data beyond the values.
/// </summary>
public sealed record NotificationKind(string Key, bool EmailByDefault, Func<string, IReadOnlyDictionary<string, string>, EmailText> Email);

/// <summary>An e-mail's subject and plain-text body; the sender adds the link to the app and the footer.</summary>
public sealed record EmailText(string Subject, string Body);

public static class NotificationServiceCollectionExtensions
{
    public static IServiceCollection AddNotificationKind(this IServiceCollection services, NotificationKind kind) =>
        services.AddSingleton(kind);
}
