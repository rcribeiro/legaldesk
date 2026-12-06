using System.Globalization;
using System.Text;
using LegalDesk.Modules.Billing.Contracts.Documents;

namespace LegalDesk.Modules.Billing.Application.Documents;

/// <summary>
/// The renderer of builds without Telerik Reporting (docs/specs/invoices.md §3.8.3 "Licence and runtime"): a small, deterministic PDF that
/// lists each section's template and the Print Model's main fields, for tests and contributors without the licence. Never for a Client: it
/// says so on every page, and a deployed environment refuses it (<see cref="Production"/> is false).
/// </summary>
internal sealed class StubDocumentRenderer : IDocumentRenderer
{
    public string Name => "stub";

    public bool Production => false;

    public async Task RenderAsync(DocumentRenderRequest request, Stream output, CancellationToken cancellationToken)
    {
        var lines = new List<string> { "LegalDesk - documento de teste (sem Telerik Reporting): nao enviar ao cliente." };
        foreach (var section in request.Sections)
        {
            var m = section.Model;
            lines.Add("");
            lines.Add($"[{m.Meta.Part}] {section.TemplateCode} v{section.TemplateVersion?.ToString(CultureInfo.InvariantCulture) ?? "builtin"} {m.Meta.Language} {m.Meta.Watermark}".TrimEnd());
            lines.Add($"{m.Document.Kind} {m.Document.DisplayNumber} - {m.Document.IssueDate:yyyy-MM-dd} - {m.Document.DueDate:yyyy-MM-dd} - {m.Document.Currency}");
            lines.Add($"Issuer: {m.Issuer.OfficeCode} {m.Issuer.OfficeName}");
            lines.Add($"Payor: {m.Addressee.Name} {m.Addressee.TaxId} - {m.Addressee.AddressLabel}");
            lines.Add($"Client: {m.Client.Code} {m.Client.Name} - Arrangement: {m.Arrangement.Code} {m.Arrangement.Name}");
            foreach (var matter in m.Matters)
            {
                lines.Add($"  {matter.Position} {matter.Code} {matter.Title} {matter.ItemKind} {Money(matter.Gross)} {Money(matter.Discounts)} {Money(matter.Net)}");
            }

            foreach (var discount in m.Discounts)
            {
                lines.Add($"  - {discount.Label} {Money(discount.Amount)}");
            }

            lines.Add($"Total: {Money(m.Totals.Gross)} - {Money(m.Totals.Discounts)} = {Money(m.Totals.Net)}");
        }

        var pdf = MinimalPdf.Write(lines);
        await output.WriteAsync(pdf, cancellationToken);
    }

    private static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}

/// <summary>
/// A plain PDF 1.4 of text lines in Helvetica (WinAnsi; other characters become '?'), 60 lines a page, with no dates or ids of its own,
/// so the same lines always give the same bytes. Enough for the stub renderer; not PDF/A.
/// </summary>
internal static class MinimalPdf
{
    private const int LinesPerPage = 60;

    public static byte[] Write(IReadOnlyList<string> lines)
    {
        var pages = lines.Chunk(LinesPerPage).ToList();
        if (pages.Count == 0)
        {
            pages.Add([]);
        }

        var latin1 = Encoding.Latin1;
        using var buffer = new MemoryStream();
        var offsets = new List<long>();
        void Raw(string text) => buffer.Write(latin1.GetBytes(text));
        void Object(int number, string body)
        {
            offsets.Add(buffer.Position);
            Raw($"{number} 0 obj\n{body}\nendobj\n");
        }

        Raw("%PDF-1.4\n");
        // 1 catalog, 2 pages, 3 font, then per page: its page object and its content stream.
        Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var kids = string.Join(" ", pages.Select((_, i) => $"{4 + (i * 2)} 0 R"));
        Object(2, $"<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>");
        Object(3, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        for (var i = 0; i < pages.Count; i++)
        {
            var content = new StringBuilder("BT /F1 9 Tf 40 800 Td 12 TL\n");
            foreach (var line in pages[i])
            {
                content.Append('(').Append(Escape(line)).Append(") Tj T*\n");
            }

            content.Append("ET");
            var stream = content.ToString();
            Object(4 + (i * 2), $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents {5 + (i * 2)} 0 R >>");
            Object(5 + (i * 2), $"<< /Length {latin1.GetByteCount(stream)} >>\nstream\n{stream}\nendstream");
        }

        var xref = buffer.Position;
        Raw($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            Raw($"{offset:D10} 00000 n \n");
        }

        Raw($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return buffer.ToArray();
    }

    private static string Escape(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            sb.Append(c switch
            {
                '(' => "\\(",
                ')' => "\\)",
                '\\' => "\\\\",
                _ when c < ' ' || c > 'ÿ' => "?",
                _ => c.ToString(),
            });
        }

        return sb.ToString();
    }
}
