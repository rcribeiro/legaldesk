using System.Globalization;
using LegalDesk.Platform.Notifications.Contracts;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// The notification kind <c>time-entries.rejected</c> (docs/specs/timesheet-policies.md, "Time Approval"): a reviewer rejected some
/// of the worker's time entries. In the app and by e-mail by default (the worker has a Grace Window to fix them). It says only how
/// many and the last day to fix them, and links to the Timesheet filtered by Recusado.
/// </summary>
internal static class TimeApprovalNotifications
{
    public static readonly NotificationKind Definition = new(TimeApprovalService.RejectedKind, EmailByDefault: true, Email);

    private static EmailText Email(string locale, IReadOnlyDictionary<string, string> values)
    {
        var count = int.TryParse(values.GetValueOrDefault("count"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
        var culture = CultureInfo.GetCultureInfo(locale == "en" ? "en-US" : locale == "es" ? "es-AR" : "pt-BR");
        var fixBy = DateOnly.TryParseExact(values.GetValueOrDefault("fixBy"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day.ToString("d", culture)
            : "";
        return locale switch
        {
            "en" => count == 1
                ? new("A time entry of yours was rejected", $"A reviewer rejected one of your time entries. Fix it in LegalDesk's Timesheet by {fixBy}; saving it sends it back for review.")
                : new($"{count} time entries of yours were rejected", $"A reviewer rejected {count} of your time entries. Fix them in LegalDesk's Timesheet by {fixBy}; saving each one sends it back for review."),
            "es" => count == 1
                ? new("Rechazaron un registro de horas tuyo", $"Un revisor rechazó uno de tus registros de horas. Corrígelo en la hoja de tiempo de LegalDesk hasta el {fixBy}; al guardarlo vuelve a revisión.")
                : new($"Rechazaron {count} registros de horas tuyos", $"Un revisor rechazó {count} de tus registros de horas. Corrígelos en la hoja de tiempo de LegalDesk hasta el {fixBy}; al guardar cada uno vuelve a revisión."),
            _ => count == 1
                ? new("Um lançamento de horas seu foi recusado", $"Um revisor recusou um dos seus lançamentos de horas. Corrija-o no Timesheet do LegalDesk até {fixBy}; ao salvar, ele volta para revisão.")
                : new($"{count} lançamentos de horas seus foram recusados", $"Um revisor recusou {count} dos seus lançamentos de horas. Corrija-os no Timesheet do LegalDesk até {fixBy}; ao salvar cada um, ele volta para revisão."),
        };
    }
}
