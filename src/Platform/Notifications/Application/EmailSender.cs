using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace LegalDesk.Platform.Notifications.Application;

/// <summary>Sends an e-mail. SMTP through MailKit (MIT): Mailpit locally, Amazon SES in the SaaS, the customer's server on premises.</summary>
internal interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

internal sealed record EmailMessage(string To, string? ToName, string Subject, string Body);

/// <summary>Configuration section <c>Email</c>: the SMTP server, the sender and the app's address for links.</summary>
public sealed class EmailOptions
{
    public const string Section = "Email";

    public static readonly IReadOnlySet<string> Locales = new HashSet<string>(["pt-BR", "en", "es"], StringComparer.Ordinal);

    /// <summary>Empty: no e-mail is sent (the job fails with <c>email-not-configured</c>; the bell still shows it).</summary>
    public string? SmtpHost { get; set; }

    public int SmtpPort { get; set; } = 587;

    /// <summary>
    /// TLS is required: implicit TLS on port 465, STARTTLS (refused if the server doesn't offer it) on any other port. <c>false</c>
    /// only for a local test server (Mailpit).
    /// </summary>
    public bool UseTls { get; set; } = true;

    public string? SmtpUser { get; set; }

    public string? SmtpPassword { get; set; }

    public string From { get; set; } = "LegalDesk <no-reply@legaldesk.invalid>";

    /// <summary>The web app's address, e.g. https://app.example.com, so the e-mail's link opens the page.</summary>
    public string? AppUrl { get; set; }

    public static string Footer(string locale) => locale switch
    {
        "en" => "You get this e-mail because of your notification preferences in LegalDesk (Preferences > Notifications).",
        "es" => "Recibes este correo por tus preferencias de notificaciones en LegalDesk (Preferencias > Notificaciones).",
        _ => "Você recebe este e-mail pelas suas preferências de notificação no LegalDesk (Preferências > Notificações).",
    };
}

internal sealed class SmtpEmailSender(EmailOptions options) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.SmtpHost))
        {
            throw new Jobs.Contracts.JobFailedException("email-not-configured");
        }

        var mail = new MimeMessage();
        mail.From.Add(MailboxAddress.Parse(options.From));
        mail.To.Add(new MailboxAddress(message.ToName ?? "", message.To));
        mail.Subject = message.Subject;
        mail.Body = new TextPart("plain") { Text = message.Body };
        using var smtp = new SmtpClient();
        await smtp.ConnectAsync(options.SmtpHost, options.SmtpPort, !options.UseTls ? SecureSocketOptions.None : options.SmtpPort == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, cancellationToken);
        if (!string.IsNullOrEmpty(options.SmtpUser))
        {
            await smtp.AuthenticateAsync(options.SmtpUser, options.SmtpPassword ?? "", cancellationToken);
        }

        await smtp.SendAsync(mail, cancellationToken);
        await smtp.DisconnectAsync(quit: true, cancellationToken);
    }
}
