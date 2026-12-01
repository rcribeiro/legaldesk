using System.Globalization;
using LegalDesk.Platform.Notifications.Contracts;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// The notification kind <c>time-entries.shared</c> (docs/specs/timesheet-productivity.md §3.10; LegalDesk 12 "shared-ts",
/// TsVinculadosNotificacao.cs:72-106): a colleague offered the User a time entry. In the app; by e-mail only if the User asks.
/// It says who offered and the day, never the Matter or the narrative.
/// </summary>
internal static class SharedEntryNotifications
{
    public static readonly NotificationKind Definition = new(SharedEntryService.SharedKind, EmailByDefault: false, Email);

    /// <summary>
    /// <c>time-entries.shared-sync-refused</c>: a change of the User's entry could not reach a colleague's accepted copy (a closed
    /// period, a blocked Matter, the daily limit), which kept its values. Says which colleague and the day.
    /// </summary>
    public static readonly NotificationKind SyncRefused = new(SharedEntryService.SyncRefusedKind, EmailByDefault: false, SyncRefusedEmail);

    private static EmailText SyncRefusedEmail(string locale, IReadOnlyDictionary<string, string> values)
    {
        var who = values.GetValueOrDefault("colleague") ?? "";
        var day = DayText(locale, values.GetValueOrDefault("day"));
        return locale switch
        {
            "en" => new($"Your change didn't reach {who}'s entry", $"You changed a time entry of {day} shared with {who}, but their entry couldn't take the change and kept its values. Check it with them in LegalDesk."),
            "es" => new($"Tu cambio no llegó al registro de {who}", $"Cambiaste un registro de horas del {day} compartido con {who}, pero su registro no pudo recibir el cambio y quedó como estaba. Revísalo con él en LegalDesk."),
            _ => new($"Sua alteração não chegou ao lançamento de {who}", $"Você alterou um lançamento de horas de {day} vinculado a {who}, mas o lançamento dele não pôde receber a mudança e ficou como estava. Confira com ele no LegalDesk."),
        };
    }

    private static string DayText(string locale, string? iso) =>
        DateOnly.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("d", CultureInfo.GetCultureInfo(locale == "en" ? "en-US" : locale == "es" ? "es-AR" : "pt-BR"))
            : "";

    private static EmailText Email(string locale, IReadOnlyDictionary<string, string> values)
    {
        var who = values.GetValueOrDefault("offeredBy") ?? "";
        var day = DateOnly.TryParseExact(values.GetValueOrDefault("day"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("d", CultureInfo.GetCultureInfo(locale == "en" ? "en-US" : locale == "es" ? "es-AR" : "pt-BR"))
            : "";
        return locale switch
        {
            "en" => new($"{who} shared a time entry with you", $"{who} shared a time entry of {day} with you. Accept, change or reject it in LegalDesk's shared entries."),
            "es" => new($"{who} compartió un registro de horas contigo", $"{who} compartió contigo un registro de horas del {day}. Acéptalo, cámbialo o recházalo en los registros compartidos de LegalDesk."),
            _ => new($"{who} vinculou um lançamento de horas a você", $"{who} vinculou a você um lançamento de horas de {day}. Aceite, altere ou recuse em Lançamentos vinculados no LegalDesk."),
        };
    }
}
