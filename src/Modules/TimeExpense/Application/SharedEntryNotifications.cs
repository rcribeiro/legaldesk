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
