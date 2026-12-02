using System.Globalization;
using System.Text;

namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>
/// A list exported as CSV, written straight to the response as rows are read (never held whole in memory): semicolons and a
/// UTF-8 BOM, so Excel in pt-BR opens it directly; dates as yyyy-MM-dd and numbers with a dot, so the file reads the same in every
/// language. A text cell that starts like a spreadsheet formula (=, +, -, @, tab, carriage return) is prefixed with an apostrophe
/// (CSV injection). docs/ux/list-parity.md.
/// </summary>
public static class ListCsv
{
    /// <summary>
    /// No list export holds more than this many rows (ADR-0048 §3): Excel and LibreOffice open at most 1,048,576 rows, and a larger
    /// extract belongs to the API, MCP or a report. A larger one is refused (422 <c>export-too-large</c>), never cut short.
    /// </summary>
    public const int SafetyLimit = 1_000_000;

    public const string ContentType = "text/csv; charset=utf-8";

    public const string TooLargeCode = "export-too-large";

    private static readonly byte[] Bom = Encoding.UTF8.GetPreamble();

    /// <summary>A file name with the moment the rows were read, like "clientes-2026-11-29-1432.csv" (ADR-0048, Spec §4.1).</summary>
    public static string FileName(string list, DateTime readAt) => $"{list}-{readAt:yyyy-MM-dd-HHmm}.csv";

    /// <summary>
    /// Writes the BOM once, the header and then each row as it arrives, flushing as it goes. <paramref name="progress"/>, when given,
    /// hears the rows written so far after each page (<see cref="ListPages.Size"/> rows) and at the end.
    /// </summary>
    public static async Task WriteAsync<TRow>(
        Stream stream, IAsyncEnumerable<TRow> rows, IReadOnlyList<(string Header, Func<TRow, object?> Value)> columns, CancellationToken ct,
        Func<long, Task>? progress = null, ListCsvLanguage? language = null)
    {
        language ??= ListCsvLanguage.Machine;
        await stream.WriteAsync(Bom, ct);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 16 * 1024, leaveOpen: true);
        await writer.WriteAsync(string.Join(';', columns.Select(c => language == ListCsvLanguage.Machine ? c.Header : Cell(language.Header(c.Header)))) + "\r\n");
        var count = 0;
        await foreach (var row in rows.WithCancellation(ct))
        {
            await writer.WriteAsync(string.Join(';', columns.Select(c => Cell(c.Value(row), language))) + "\r\n");
            if (++count % 500 == 0)
            {
                await writer.FlushAsync(ct);
            }

            if (progress is not null && count % ListPages.Size == 0)
            {
                await progress(count);
            }
        }

        await writer.FlushAsync(ct);
        if (progress is not null)
        {
            await progress(count);
        }
    }

    /// <summary>
    /// One CSV cell: quoted, quotes doubled, formula-like text neutralised. Yes/no and enum values (alone or a list) in
    /// <paramref name="language"/>; dates and numbers in the same format in every language.
    /// </summary>
    public static string Cell(object? value, ListCsvLanguage? language = null)
    {
        language ??= ListCsvLanguage.Machine;
        var text = value switch
        {
            null => "",
            DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTimeOffset t => t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            bool b => b ? language.Yes : language.No,
            Enum e => language.Label(e),
            System.Collections.IEnumerable list and not string => string.Join(language == ListCsvLanguage.Machine ? " " : ", ",
                list.Cast<object>().Select(v => v is Enum e ? language.Label(e) : Convert.ToString(v, CultureInfo.InvariantCulture))),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };
        if (text.Length > 0 && value is string && "=+-@\t\r".Contains(text[0]))
        {
            text = "'" + text;
        }

        return text.Length == 0 ? "" : $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    /// <summary>Rows already in memory, as the stream <see cref="WriteAsync{TRow}"/> takes.</summary>
    public static async IAsyncEnumerable<TRow> From<TRow>(IEnumerable<TRow> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask;
    }
}

/// <summary>
/// A list export ready to write (ADR-0048 §2): how many rows it holds now (counted with the list's filters), and how to write them
/// in the list's order, with the screen's visibility and masking. The rows are read when it is written (a snapshot then).
/// </summary>
/// <remarks><c>WriteAsync</c> takes the language of the User who asked for the file (headers, yes/no and enum labels).</remarks>
public sealed record ListExport(int Rows, Func<Stream, Func<long, Task>?, ListCsvLanguage, CancellationToken, Task> WriteAsync)
{
    /// <summary>Written in the worker whatever <see cref="Rows"/> says: reading the rows is costly (a broad Matters search).</summary>
    public bool Background { get; init; }

    /// <summary>
    /// When set, <see cref="Rows"/> only says whether any row matches (0 or 1): the real count is too costly for the request and
    /// is taken here by the worker, before it writes (a <see cref="Background"/> export only).
    /// </summary>
    public Func<CancellationToken, Task<int>>? CountLater { get; init; }

    /// <summary>An export of the rows a query will stream.</summary>
    public static ListExport Of<TRow>(int rows, Func<IAsyncEnumerable<TRow>> stream, IReadOnlyList<(string Header, Func<TRow, object?> Value)> columns) =>
        new(rows, (output, progress, language, ct) => ListCsv.WriteAsync(output, stream(), columns, ct, progress, language));
}
