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
    /// A list export holds at most this many rows. A larger one is refused (<see cref="ListExport.TooLarge"/>, 422
    /// <c>export-too-large</c>), never cut short: the User narrows the filters instead.
    /// </summary>
    public const int MaxRows = 50_000;

    /// <summary>
    /// No list export holds more than this many rows, whatever its own limit (ADR-0048 §3): Excel and LibreOffice open at most
    /// 1,048,576 rows, and a larger extract belongs to the API, MCP or a report.
    /// </summary>
    public const int SafetyLimit = 1_000_000;

    public const string ContentType = "text/csv; charset=utf-8";

    public const string TooLargeCode = "export-too-large";

    private static readonly byte[] Bom = Encoding.UTF8.GetPreamble();

    /// <summary>A file name like "clientes-2026-11-29.csv".</summary>
    public static string FileName(string list, DateOnly today) => $"{list}-{today:yyyy-MM-dd}.csv";

    /// <summary>Writes the BOM once, the header and then each row as it arrives, flushing as it goes.</summary>
    public static async Task WriteAsync<TRow>(
        Stream stream, IAsyncEnumerable<TRow> rows, IReadOnlyList<(string Header, Func<TRow, object?> Value)> columns, CancellationToken ct)
    {
        await stream.WriteAsync(Bom, ct);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 16 * 1024, leaveOpen: true);
        await writer.WriteAsync(string.Join(';', columns.Select(c => c.Header)) + "\r\n");
        var count = 0;
        await foreach (var row in rows.WithCancellation(ct))
        {
            await writer.WriteAsync(string.Join(';', columns.Select(c => Cell(c.Value(row)))) + "\r\n");
            if (++count % 500 == 0)
            {
                await writer.FlushAsync(ct);
            }
        }

        await writer.FlushAsync(ct);
    }

    /// <summary>One CSV cell: quoted, quotes doubled, formula-like text neutralised.</summary>
    public static string Cell(object? value)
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
/// An export ready to stream: how many rows it holds, and how to write them. <see cref="TooLarge"/> when it holds more than its
/// limit; the API then answers 422 <c>export-too-large</c> and writes nothing.
/// </summary>
public sealed record ListExport(int Rows, int? Limit, Func<Stream, CancellationToken, Task> WriteAsync)
{
    public bool TooLarge => Limit is { } limit && Rows > limit;

    /// <summary>An export of the rows a query will stream, limited to <see cref="ListCsv.MaxRows"/>.</summary>
    public static ListExport Of<TRow>(
        int rows, Func<IAsyncEnumerable<TRow>> stream, IReadOnlyList<(string Header, Func<TRow, object?> Value)> columns, int? limit = ListCsv.MaxRows) =>
        new(rows, limit, (output, ct) => ListCsv.WriteAsync(output, stream(), columns, ct));
}
