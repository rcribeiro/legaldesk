using System.Globalization;
using LegalDesk.Platform.Notifications.Contracts;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// The notification kinds of the Missing Time Reminders (docs/specs/timesheet-productivity.md §3.3): the User's own missing days,
/// and a Leader's digest of their Members' (initials, days and h:mm only). Both in the app and by e-mail by default.
/// </summary>
internal static class MissingTimeNotifications
{
    public static readonly NotificationKind Reminder = new(MissingTimeReminders.ReminderKind, EmailByDefault: true, ReminderEmail);

    public static readonly NotificationKind Digest = new(MissingTimeReminders.DigestKind, EmailByDefault: true, DigestEmail);

    private static EmailText ReminderEmail(string locale, IReadOnlyDictionary<string, string> values)
    {
        var days = Count(values, "days");
        var missing = values.GetValueOrDefault("missing") ?? "";
        var first = Day(locale, values.GetValueOrDefault("firstDay"));
        return locale switch
        {
            "en" => new($"Your timesheet is missing {missing}", $"{days} business day(s) since {first} have less time than expected: {missing} in all. Record it in LegalDesk's Timesheet before the period closes."),
            "es" => new($"A tu hoja de tiempo le faltan {missing}", $"{days} día(s) hábil(es) desde el {first} tienen menos horas de las esperadas: {missing} en total. Regístralas en la hoja de tiempo de LegalDesk antes del cierre."),
            _ => new($"Faltam {missing} no seu timesheet", $"{days} dia(s) útil(eis) desde {first} têm menos horas que o esperado: {missing} no total. Lance-as no Timesheet do LegalDesk antes do corte."),
        };
    }

    private static EmailText DigestEmail(string locale, IReadOnlyDictionary<string, string> values)
    {
        var members = Count(values, "members");
        var missing = values.GetValueOrDefault("missing") ?? "";
        var lines = values.GetValueOrDefault("lines") ?? "";
        return locale switch
        {
            "en" => new($"{members} of your team are missing time", $"Missing time of your team (timekeeper: days · time):\n{lines}\n\nIn all: {missing}."),
            "es" => new($"A {members} de tu equipo les faltan horas", $"Horas faltantes de tu equipo (profesional: días · tiempo):\n{lines}\n\nEn total: {missing}."),
            _ => new($"{members} da sua equipe com horas faltando", $"Horas faltando na sua equipe (profissional: dias · tempo):\n{lines}\n\nNo total: {missing}."),
        };
    }

    private static int Count(IReadOnlyDictionary<string, string> values, string key) =>
        int.TryParse(values.GetValueOrDefault(key), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static string Day(string locale, string? iso) =>
        DateOnly.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day.ToString("d", CultureInfo.GetCultureInfo(locale == "en" ? "en-US" : locale == "es" ? "es-AR" : "pt-BR"))
            : "";
}
