using System.Text;
using LegalDesk.Modules.Billing.Application.Documents;
using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The pure parts of the invoice documents (docs/specs/invoices.md §3.8.1, §3.8.4): which files an Invoice gets for each delivery and
/// template choice, the languages read from the frozen addressee, the per-attempt file keys, and the stub renderer's deterministic PDF.
/// </summary>
public sealed class InvoiceDocumentPlanTests
{
    private static readonly Guid Owner = Guid.Parse("5f0c6a1e-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Now = new(2027, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<InvoiceDocument> Files(DocumentTemplates templates, string addressee = "{}", int version = 1) =>
        InvoiceDocumentPlan.Files(Owner, SeriesDocument.Invoice, addressee, templates, version, new DateOnly(2027, 3, 10), "diego.billing", Now);

    [Fact]
    public void Combined_delivery_is_one_file_with_the_letter_then_the_report()
    {
        var file = Assert.Single(Files(InvoiceDocumentPlan.BuiltIn));
        Assert.Equal((InvoiceDocumentPart.Combined, "pt-BR", 1, InvoiceDocumentState.Queued), (file.Part, file.Language, file.Volume, file.State));
        Assert.Equal(
            [(InvoiceDocumentPart.Letter, BuiltInTemplates.Letter), (InvoiceDocumentPart.Report, BuiltInTemplates.DetailedReport)],
            file.SectionList().Select(s => (s.Part, s.TemplateCode)));
    }

    [Fact]
    public void Separate_delivery_is_two_files_and_no_letter_template_is_the_report_alone()
    {
        var separate = Files(InvoiceDocumentPlan.BuiltIn with { Delivery = DocumentDelivery.Separate });
        Assert.Equal([InvoiceDocumentPart.Letter, InvoiceDocumentPart.Report], separate.Select(f => f.Part));
        Assert.All(separate, f => Assert.Equal(f.Part, Assert.Single(f.SectionList()).Part));

        var reportOnly = Assert.Single(Files(InvoiceDocumentPlan.BuiltIn with { Letter = null }));
        Assert.Equal(InvoiceDocumentPart.Report, reportOnly.Part);
    }

    [Theory]
    [InlineData("""{"payor":{"overrides":{"invoiceLanguage":{"language":"en"}}}}""", "en", "en")]
    [InlineData("""{"payor":{"overrides":{"invoiceLanguage":{"language":"es"},"coverLetterLanguage":{"language":"pt-BR"}}}}""", "es", "pt-BR")]
    [InlineData("""{"payor":{"overrides":{"invoiceLanguage":{"language":"fr"}}}}""", "pt-BR", "pt-BR")]
    [InlineData("""{"payor":null}""", "pt-BR", "pt-BR")]
    [InlineData("not json", "pt-BR", "pt-BR")]
    public void Languages_come_from_the_frozen_addressee_and_fall_back_to_pt_BR(string addressee, string invoice, string letter)
    {
        Assert.Equal((invoice, letter), InvoiceDocumentPlan.Languages(addressee));

        // Separate delivery: the letter file is in the cover-letter language, the report in the invoice language.
        var files = Files(InvoiceDocumentPlan.BuiltIn with { Delivery = DocumentDelivery.Separate }, addressee);
        Assert.Equal([letter, invoice], files.Select(f => f.Language));
    }

    [Fact]
    public void Each_attempt_writes_its_own_key_under_the_year_owner_and_version()
    {
        var file = Assert.Single(Files(InvoiceDocumentPlan.BuiltIn, version: 3));
        Assert.Equal($"invoices/2027/{Owner:N}/v3/combined.pt-BR.a1.pdf", file.KeyFor(1));
        Assert.Equal($"invoices/2027/{Owner:N}/v3/combined.pt-BR.a2.pdf", file.KeyFor(2));
    }

    [Fact]
    public void The_stub_PDF_is_deterministic_paged_and_replaces_characters_outside_WinAnsi()
    {
        var lines = Enumerable.Range(1, 61).Select(i => $"linha {i} (ação) ✓").ToList();
        var first = MinimalPdf.Write(lines);
        Assert.Equal(first, MinimalPdf.Write(lines));

        var text = Encoding.Latin1.GetString(first);
        Assert.StartsWith("%PDF-1.4", text);
        Assert.EndsWith("%%EOF\n", text);
        Assert.Contains("/Count 2", text);
        Assert.Contains("linha 61", text);
        Assert.Contains("ação", text);
        Assert.DoesNotContain("✓", text);
        Assert.Contains("/Count 1", Encoding.Latin1.GetString(MinimalPdf.Write([])));
    }
}
