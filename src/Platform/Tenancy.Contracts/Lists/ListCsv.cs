using System.Globalization;
using System.Text;

namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>
/// A list exported as CSV: semicolons and a UTF-8 BOM, so Excel in pt-BR opens it directly; dates as yyyy-MM-dd and numbers with a
/// dot, so the file reads the same in every language. A cell that starts like a spreadsheet formula is prefixed with an apostrophe
/// (CSV injection).
/// </summary>
public static class ListCsv
{
    /// <summary>An export holds at most this many rows; the list's filters narrow a larger one.</summary>
    public const int MaxRows = 50_000;

    public const string ContentType = "text/csv; charset=utf-8";

    public static byte[] Write<TRow>(IEnumerable<TRow> rows, IReadOnlyList<(string Header, Func<TRow, object?> Value)> columns)
    {
        var csv = new StringBuilder();
        csv.AppendJoin(';', columns.Select(c => c.Header)).Append("\r\n");
        foreach (var row in rows)
        {
            csv.AppendJoin(';', columns.Select(c => Cell(c.Value(row)))).Append("\r\n");
        }

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
    }

    /// <summary>A file name like "clientes-2026-11-29.csv".</summary>
    public static string FileName(string list, DateOnly today) => $"{list}-{today:yyyy-MM-dd}.csv";

    private static string Cell(object? value)
    {
        var text = value switch
        {
            null => "",
            DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTimeOffset t => t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            bool b => b ? "true" : "false",
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };
        if (text.Length > 0 && value is string && "=+-@\t\r".Contains(text[0]))
        {
            text = "'" + text;
        }

        return text.Length == 0 ? "" : $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
