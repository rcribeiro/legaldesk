namespace LegalDesk.Modules.Billing.Contracts.Documents;

/// <summary>
/// Renders one document part from its Print Model into a PDF (docs/specs/invoices.md §3.8.3, §3.8.4). Billing registers a stub that writes
/// a small deterministic PDF; the Telerik Reporting renderer replaces it in builds that have the Telerik packages (§3.8.3 "Licence and
/// runtime"). A renderer writes into <paramref name="output"/> as it goes and never keeps the document whole in memory.
/// </summary>
public interface IDocumentRenderer
{
    /// <summary>The renderer's name, recorded on each document (<c>stub</c>, <c>telerik</c>).</summary>
    string Name { get; }

    /// <summary>Whether its output may reach a Client: false for the stub, which a deployed environment refuses (§3.8.3).</summary>
    bool Production { get; }

    Task RenderAsync(DocumentRenderRequest request, Stream output, CancellationToken cancellationToken);
}

/// <summary>
/// What to render into one file: its sections in order (one for a letter or a report alone; the letter then the report for the delivery
/// <c>combined</c>, §3.8.1).
/// </summary>
public sealed record DocumentRenderRequest(IReadOnlyList<DocumentRenderSection> Sections);

/// <summary>One section: its model (with <see cref="PrintMeta.Part"/> and language set) and its template, by code and version (null: built-in).</summary>
public sealed record DocumentRenderSection(InvoicePrintModel Model, string TemplateCode, int? TemplateVersion);
