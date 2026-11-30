using LegalDesk.Platform.Notifications.Contracts;

namespace LegalDesk.Platform.Exports.Application;

/// <summary>
/// The notification kind <c>export.finished</c> (ADR-0048 §7, Spec §4.6): in-app on, e-mail off by default. It names only the list
/// and the row count and links to the Export in My Exports, never to the file.
/// </summary>
internal static class ExportNotifications
{
    public const string Kind = "export.finished";

    public static readonly NotificationKind Definition = new(Kind, EmailByDefault: false, Email);

    /// <summary>
    /// The notice for an Export that ended: <paramref name="outcome"/> <c>ready</c>, <c>failed</c> or <c>canceled</c> (by someone
    /// else). Its values carry the list's name in each language, so the bell and the e-mail need no lookup.
    /// </summary>
    public static Notice Of(string recipient, Guid exportId, string listKey, IReadOnlyDictionary<string, string> names, string outcome, int rows)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["list"] = listKey,
            ["outcome"] = outcome,
            ["rows"] = rows.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        foreach (var (locale, name) in names)
        {
            values[$"name.{locale}"] = name;
        }

        return new(recipient, Kind, values, $"/exports?id={exportId}");
    }

    private static EmailText Email(string locale, IReadOnlyDictionary<string, string> values)
    {
        var list = values.GetValueOrDefault($"name.{locale}") ?? values.GetValueOrDefault("name.pt-BR") ?? values.GetValueOrDefault("list") ?? "";
        var rows = int.TryParse(values.GetValueOrDefault("rows"), out var n) ? n : 0;
        var count = rows.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo(locale == "en" ? "en-US" : locale == "es" ? "es-AR" : "pt-BR"));
        return (values.GetValueOrDefault("outcome"), locale) switch
        {
            ("ready", "en") => new($"Your {list} export is ready", $"Your {list} export is ready: {count} rows. Open My exports in LegalDesk to download it."),
            ("ready", "es") => new($"Tu exportación de {list} está lista", $"Tu exportación de {list} está lista: {count} filas. Abre Mis exportaciones en LegalDesk para descargarla."),
            ("ready", _) => new($"Sua exportação de {list} está pronta", $"Sua exportação de {list} está pronta: {count} linhas. Abra Minhas exportações no LegalDesk para baixá-la."),
            ("canceled", "en") => new($"Your {list} export was canceled", $"Your {list} export was canceled by an administrator."),
            ("canceled", "es") => new($"Tu exportación de {list} fue cancelada", $"Tu exportación de {list} fue cancelada por un administrador."),
            ("canceled", _) => new($"Sua exportação de {list} foi cancelada", $"Sua exportação de {list} foi cancelada por um administrador."),
            (_, "en") => new($"Your {list} export couldn't be created", $"Your {list} export couldn't be created. Try again from the list."),
            (_, "es") => new($"No se pudo generar tu exportación de {list}", $"No se pudo generar tu exportación de {list}. Inténtalo de nuevo desde la lista."),
            _ => new($"Não foi possível gerar sua exportação de {list}", $"Não foi possível gerar sua exportação de {list}. Tente de novo pela lista."),
        };
    }
}
