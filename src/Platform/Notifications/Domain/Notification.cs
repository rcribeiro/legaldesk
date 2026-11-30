namespace LegalDesk.Platform.Notifications.Domain;

/// <summary>
/// A notification sent to a User (<c>notification</c>): its kind, the values its text is built from and the app page it links to.
/// Shown in the bell when <see cref="InApp"/>; kept 90 days (ADR-0047 §10), then deleted by the clean-up job.
/// </summary>
public sealed class Notification
{
    public const int RecipientMaxLength = 200;
    public const int KindMaxLength = 60;
    public const int LinkMaxLength = 500;

    /// <summary>How long notifications are kept.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(90);

    private Notification()
    {
        Recipient = Kind = Link = "";
        Values = new Dictionary<string, string>();
    }

    public Guid Id { get; private set; }

    public string Recipient { get; private set; }

    public string Kind { get; private set; }

    public Dictionary<string, string> Values { get; private set; }

    public string Link { get; private set; }

    /// <summary>Shown in the bell (the User may have chosen e-mail only).</summary>
    public bool InApp { get; private set; }

    /// <summary>An e-mail was queued for it.</summary>
    public bool Email { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ReadAt { get; private set; }

    /// <summary>
    /// When its e-mail job was queued. The notification is saved first; a queue that failed is retried by the outbox
    /// (<c>NotificationsOutbox</c>), so no e-mail is lost between the two (delivery is at least once).
    /// </summary>
    public DateTimeOffset? EmailQueuedAt { get; private set; }

    public DateTimeOffset? EmailedAt { get; private set; }

    public static Notification Create(string recipient, string kind, IReadOnlyDictionary<string, string> values, string link, bool inApp, bool email, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        Recipient = recipient,
        Kind = kind,
        Values = new Dictionary<string, string>(values, StringComparer.Ordinal),
        Link = IsAppPath(link) ? link : throw new ArgumentException($"A notification links to a page of the app ('/…'), not '{link}'.", nameof(link)),
        InApp = inApp,
        Email = email,
        CreatedAt = now,
    };

    public void MarkEmailed(DateTimeOffset now) => EmailedAt = now;

    /// <summary>A path of the app, e.g. <c>/exports?id=…</c>: one leading slash, never another site or a scheme.</summary>
    public static bool IsAppPath(string link) =>
        link.Length is > 0 and <= LinkMaxLength && link[0] == '/' && (link.Length == 1 || (link[1] != '/' && link[1] != '\\'))
        && !link.Contains('\\') && !link.Any(char.IsControl);
}

/// <summary>What one User chose for one kind (<c>notification_preference</c>); no row means the kind's defaults.</summary>
public sealed class NotificationPreference
{
    private NotificationPreference()
    {
        Recipient = Kind = "";
    }

    public string Recipient { get; private set; }

    public string Kind { get; private set; }

    public bool InApp { get; private set; }

    public bool Email { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static NotificationPreference Create(string recipient, string kind) => new() { Recipient = recipient, Kind = kind };

    public void Set(bool inApp, bool email, DateTimeOffset now)
    {
        InApp = inApp;
        Email = email;
        UpdatedAt = now;
    }
}
