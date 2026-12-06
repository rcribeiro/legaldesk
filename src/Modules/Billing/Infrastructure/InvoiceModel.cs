using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LegalDesk.Modules.Billing.Infrastructure;

/// <summary>
/// The Issuance, Draft Invoice and issue request tables (docs/specs/invoices.md §3.2, §3.4, §3.4.2, §4 "Queries and indexes").
/// draft_invoice.client_id and office_id reference Legal's tables (ADR-0031: raw SQL in the migration).
/// </summary>
internal static class InvoiceModel
{
    public static void Configure(ModelBuilder modelBuilder, DbContext context)
    {
        var issuance = modelBuilder.Entity<Issuance>();
        issuance.ToTable(context.PortableTable("issuance"), t =>
        {
            t.HasAllowedValues<IssuanceState>(context, "state");
            t.HasAllowedValues<SeriesDocument>(context, "document");
        });
        issuance.Property(i => i.Id).ValueGeneratedNever();
        issuance.Property(i => i.Document).HasConversion<string>().HasMaxLength(20);
        issuance.Property(i => i.State).HasConversion<string>().HasMaxLength(20);
        issuance.Property(i => i.FailureCode).HasMaxLength(Issuance.CodeMaxLength);
        issuance.Property(i => i.CreatedBy).HasMaxLength(200);
        issuance.Ignore(i => i.DatedAt);
        issuance.HasOne<Prebill>().WithMany().HasForeignKey(i => i.PrebillId).OnDelete(DeleteBehavior.Restrict);
        issuance.HasIndex(i => new { i.PrebillId, i.CreatedAt });
        issuance.HasIndex(i => i.RequestId);
        // Invoices from Draft Invoices (plan step 4d) reuse the Drafts' Issuance's rows: read by key from the unit's own Issuance. EF gives
        // the foreign key its index (ix_issuance_amounts_issuance_id), which the delete of a Drafts' Issuance needs.
        issuance.HasOne<Issuance>().WithMany().HasForeignKey(i => i.AmountsIssuanceId).OnDelete(DeleteBehavior.Restrict);
        issuance.Ignore(i => i.AmountsId);

        var amount = modelBuilder.Entity<IssuanceAmount>();
        amount.ToTable(context.PortableTable("issuance_amount"));
        amount.Property(a => a.Id).ValueGeneratedNever();
        amount.Property(a => a.ItemKind).HasMaxLength(20);
        Money(amount.Property(a => a.Gross));
        Money(amount.Property(a => a.Discounts));
        Money(amount.Property(a => a.Net));
        amount.HasOne<Issuance>().WithMany().HasForeignKey(a => a.IssuanceId).OnDelete(DeleteBehavior.Cascade);
        // A Payor's Matters, paged by keyset (the Draft page's Casos tab, §4).
        amount.HasIndex(a => new { a.IssuanceId, a.PayorPosition, a.MatterPosition, a.ItemKind }).IsUnique();

        var discount = modelBuilder.Entity<IssuanceDiscount>();
        discount.ToTable(context.PortableTable("issuance_discount"));
        discount.Property(d => d.Id).ValueGeneratedNever();
        discount.Property(d => d.Source).HasMaxLength(30);
        discount.Property(d => d.Label).HasMaxLength(IssuanceDiscount.LabelMaxLength);
        discount.Property(d => d.Percent).HasPrecision(9, 4).HasPortableName(context, "discount_percent");
        Money(discount.Property(d => d.Base));
        Money(discount.Property(d => d.Amount));
        discount.HasOne<Issuance>().WithMany().HasForeignKey(d => d.IssuanceId).OnDelete(DeleteBehavior.Cascade);
        discount.HasIndex(d => new { d.IssuanceId, d.PayorPosition, d.MatterPosition, d.Position });

        var rate = modelBuilder.Entity<IssuanceExchangeRate>();
        rate.ToTable(context.PortableTable("issuance_exchange_rate"));
        rate.Property(r => r.Id).ValueGeneratedNever();
        rate.Property(r => r.FromCurrency).HasMaxLength(3);
        rate.Property(r => r.ToCurrency).HasMaxLength(3);
        rate.Property(r => r.Rate).HasPrecision(18, 10);
        rate.Property(r => r.Source).HasMaxLength(20);
        rate.Property(r => r.Bulletin).HasMaxLength(40);
        rate.HasOne<Issuance>().WithMany().HasForeignKey(r => r.IssuanceId).OnDelete(DeleteBehavior.Cascade);
        rate.HasIndex(r => r.IssuanceId);

        var draft = modelBuilder.Entity<DraftInvoice>();
        draft.ToTable(context.PortableTable("draft_invoice"), t => t.HasAllowedValues<DraftInvoiceState>(context, "state"));
        draft.Property(d => d.Id).ValueGeneratedNever();
        draft.Property(d => d.Number).HasPortableName(context, "draft_number"); // NUMBER is reserved on Oracle
        draft.Property(d => d.Prefix).HasMaxLength(InvoiceNumberingSeries.PrefixMaxLength);
        draft.Property(d => d.PayorName).HasMaxLength(300);
        draft.Property(d => d.State).HasConversion<string>().HasMaxLength(20);
        draft.Property(d => d.Currency).HasMaxLength(3);
        draft.Property(d => d.PayorCurrency).HasMaxLength(3);
        draft.Property(d => d.PayorRate).HasPrecision(18, 10);
        Money(draft.Property(d => d.Gross));
        Money(draft.Property(d => d.Discounts));
        Money(draft.Property(d => d.Net));
        Money(draft.Property(d => d.NetPayorCurrency));
        draft.JsonColumn(d => d.Addressee, context, "addressee");
        draft.JsonColumn(d => d.Issuer, context, "issuer");
        draft.Property(d => d.ApprovedBy).HasMaxLength(200);
        draft.Property(d => d.ApproverName).HasMaxLength(DraftInvoice.ApproverMaxLength);
        draft.Property(d => d.ApprovalNote).HasMaxLength(DraftInvoice.TextMaxLength);
        draft.Property(d => d.CanceledBy).HasMaxLength(200);
        draft.Property(d => d.CancelReason).HasMaxLength(DraftInvoice.TextMaxLength);
        draft.Property(d => d.CreatedBy).HasMaxLength(200);
        draft.Property(d => d.Version).IsConcurrencyToken();
        draft.HasOne<Prebill>().WithMany().HasForeignKey(d => d.PrebillId).OnDelete(DeleteBehavior.Restrict);
        draft.HasOne<Issuance>().WithMany().HasForeignKey(d => d.IssuanceId).OnDelete(DeleteBehavior.Restrict);
        draft.HasOne<InvoiceNumberingSeries>().WithMany().HasForeignKey(d => d.SeriesId).OnDelete(DeleteBehavior.Restrict);
        draft.HasOne<BillingArrangement>().WithMany().HasForeignKey(d => d.ArrangementId).OnDelete(DeleteBehavior.Restrict);
        // Gapless and unique per series (§3.3): the integrity check, never expected to fire.
        draft.HasIndex(d => new { d.SeriesId, d.Number }).IsUnique();
        // The Minutas list (§4): keyset (issue date desc, id) per tab and filter; counts per state.
        draft.HasIndex(d => new { d.State, d.IssueDate, d.Id });
        draft.HasIndex(d => new { d.IssueDate, d.Id });
        draft.HasIndex(d => new { d.ClientId, d.IssueDate, d.Id });
        draft.HasIndex(d => new { d.ArrangementId, d.IssueDate, d.Id });
        draft.HasIndex(d => new { d.OfficeId, d.IssueDate, d.Id });
        draft.HasIndex(d => new { d.BillingAttorneyId, d.IssueDate, d.Id });
        draft.HasIndex(d => new { d.State, d.ApprovalDue, d.Id }); // Prazo vencido (plan step 3c)
        draft.HasIndex(d => new { d.PrebillId, d.Number });
        draft.HasIndex(d => d.IssuanceId);
        draft.HasOne<Invoice>().WithMany().HasForeignKey(d => d.InvoiceId).OnDelete(DeleteBehavior.Restrict); // the Invoice that replaced it (4d)

        // Invoices (§3.1, §3.4.4): as the Draft, numbered in the Series Kind Choose picked; the §4 list indexes. client_id and office_id
        // reference Legal's tables (ADR-0031: raw SQL in the InvoicesFromPrebill migration).
        var invoice = modelBuilder.Entity<Invoice>();
        invoice.ToTable(context.PortableTable("invoice"), t =>
        {
            t.HasAllowedValues<InvoiceState>(context, "state");
            // CK_INVOICE_SERIES_KIND is invoice_series.kind's (Oracle names constraints per schema).
            t.HasAllowedValues<SeriesKind>(context, "series_kind", "CK_INVOICE_KIND_OF_SERIES");
        });
        invoice.Property(i => i.Id).ValueGeneratedNever();
        invoice.Property(i => i.Number).HasPortableName(context, "invoice_number"); // NUMBER is reserved on Oracle
        invoice.Property(i => i.Prefix).HasMaxLength(InvoiceNumberingSeries.PrefixMaxLength);
        invoice.Property(i => i.SeriesKind).HasConversion<string>().HasMaxLength(20);
        invoice.Property(i => i.PayorName).HasMaxLength(300);
        invoice.Property(i => i.State).HasConversion<string>().HasMaxLength(20);
        invoice.Property(i => i.Currency).HasMaxLength(3);
        invoice.Property(i => i.PayorCurrency).HasMaxLength(3);
        invoice.Property(i => i.PayorRate).HasPrecision(18, 10);
        Money(invoice.Property(i => i.Gross));
        Money(invoice.Property(i => i.Discounts));
        Money(invoice.Property(i => i.Net));
        Money(invoice.Property(i => i.NetPayorCurrency));
        invoice.JsonColumn(i => i.Addressee, context, "addressee");
        invoice.JsonColumn(i => i.Issuer, context, "issuer");
        invoice.Property(i => i.LegacyKey).HasMaxLength(100);
        invoice.Property(i => i.CanceledBy).HasMaxLength(200);
        invoice.Property(i => i.CancelReason).HasMaxLength(Invoice.TextMaxLength);
        invoice.Property(i => i.CreatedBy).HasMaxLength(200);
        invoice.Property(i => i.Version).IsConcurrencyToken();
        invoice.HasOne<Prebill>().WithMany().HasForeignKey(i => i.PrebillId).OnDelete(DeleteBehavior.Restrict);
        invoice.HasOne<Issuance>().WithMany().HasForeignKey(i => i.IssuanceId).OnDelete(DeleteBehavior.Restrict);
        invoice.HasOne<InvoiceNumberingSeries>().WithMany().HasForeignKey(i => i.SeriesId).OnDelete(DeleteBehavior.Restrict);
        invoice.HasOne<BillingArrangement>().WithMany().HasForeignKey(i => i.ArrangementId).OnDelete(DeleteBehavior.Restrict);
        // Gapless and unique per series (§3.3): the integrity check, never expected to fire.
        invoice.HasIndex(i => new { i.SeriesId, i.Number }).IsUnique();
        // Continuous per billing office (§3.3, D3): never one number twice in an office, whatever series took it (SISJURI -20051,
        // ATU:10817-10834). The series admin keeps an office's Invoice series' ranges apart (series-overlaps), so it never fires.
        invoice.HasIndex(i => new { i.OfficeId, i.Number }).IsUnique();
        // The Faturas list (§4, plan step 4b-2): keyset (issue date desc, id) per tab and filter; counts per state.
        invoice.HasIndex(i => new { i.State, i.IssueDate, i.Id });
        invoice.HasIndex(i => new { i.IssueDate, i.Id });
        invoice.HasIndex(i => new { i.ClientId, i.IssueDate, i.Id });
        invoice.HasIndex(i => new { i.ArrangementId, i.IssueDate, i.Id });
        invoice.HasIndex(i => new { i.OfficeId, i.IssueDate, i.Id });
        invoice.HasIndex(i => new { i.BillingAttorneyId, i.IssueDate, i.Id });
        invoice.HasIndex(i => new { i.DueDate, i.Id });
        invoice.HasIndex(i => new { i.Number, i.Id }); // the list sorted by number (§3.4.5), keyset
        invoice.HasIndex(i => new { i.PrebillId, i.Number });
        // One Invoice per Payor of an Issuance: never fires (the header lock and state hold any second issue), a structural guard.
        invoice.HasIndex(i => new { i.IssuanceId, i.PayorPosition }).IsUnique();
        invoice.HasIndex(i => i.LegacyKey).IsUnique(); // the history Pre-load (plan step 9); a platform Invoice has none (NULLs never collide on either database)
        // One live Invoice per Pre-bill and Payor (§8, plan step 4d): unique over the platform's Emitida rows only. Partial on PostgreSQL;
        // on Oracle (no partial indexes) the InvoicesFromDrafts migration creates it function-based, both keys null on every other row.
        if (!context.IsOracle())
        {
            invoice.HasIndex(i => new { i.PrebillId, i.PayorPosition }, Invoice.LiveIndex).IsUnique()
                .HasFilter("state = 'Issued' AND legacy_key IS NULL").HasDatabaseName(Invoice.LiveIndex);
        }

        var invoiceEvent = modelBuilder.Entity<InvoiceEvent>();
        invoiceEvent.ToTable(context.PortableTable("invoice_event"), t =>
        {
            t.HasAllowedValues<InvoiceEventKind>(context, "kind");
            t.HasAllowedValues<SeriesDocument>(context, "document");
        });
        invoiceEvent.Property(e => e.Id).ValueGeneratedNever();
        invoiceEvent.Property(e => e.Document).HasConversion<string>().HasMaxLength(20);
        invoiceEvent.Property(e => e.Kind).HasConversion<string>().HasMaxLength(30);
        invoiceEvent.Property(e => e.By).HasMaxLength(200);
        invoiceEvent.Property(e => e.Reason).HasMaxLength(DraftInvoice.TextMaxLength);
        invoiceEvent.Property(e => e.Detail).HasMaxLength(InvoiceEvent.DetailMaxLength);
        invoiceEvent.HasIndex(e => new { e.DocumentId, e.At, e.Id });

        // A Draft Invoice's or Invoice's PDFs (§3.8.4): owner by id (no foreign key: the owner is one of two tables), one row per part,
        // language, volume and version; the Invoice page reads them by owner.
        var document = modelBuilder.Entity<InvoiceDocument>();
        document.ToTable(context.PortableTable("invoice_document"), t =>
        {
            t.HasAllowedValues<InvoiceDocumentState>(context, "state");
            t.HasAllowedValues<InvoiceDocumentPart>(context, "part");
            t.HasAllowedValues<SeriesDocument>(context, "owner_kind");
            t.HasAllowedValues<InvoiceDocumentOrigin>(context, "origin");
            t.HasRange(context, "volume", 1, 9999);
            t.HasRange(context, "document_version", 0, 9999);
        });
        document.Property(d => d.Id).ValueGeneratedNever();
        document.Property(d => d.OwnerKind).HasConversion<string>().HasMaxLength(20);
        document.Property(d => d.Part).HasConversion<string>().HasMaxLength(20);
        document.Property(d => d.State).HasConversion<string>().HasMaxLength(20);
        document.Property(d => d.Origin).HasConversion<string>().HasMaxLength(20);
        document.Property(d => d.Language).HasMaxLength(10);
        document.JsonColumn(d => d.Sections, context, "sections");
        document.Property(d => d.Renderer).HasMaxLength(20);
        document.Property(d => d.FileKey).HasMaxLength(InvoiceDocument.FileKeyMaxLength);
        document.Property(d => d.Sha256).HasMaxLength(64);
        document.Property(d => d.ErrorCode).HasMaxLength(Issuance.CodeMaxLength);
        document.Property(d => d.RequestedBy).HasMaxLength(200);
        document.HasIndex(d => new { d.OwnerId, d.Part, d.Language, d.Volume, d.DocumentVersion }).IsUnique();

        var download = modelBuilder.Entity<InvoiceDocumentDownload>();
        download.ToTable(context.PortableTable("invoice_document_download"), t => t.HasAllowedValues<DocumentDownloadVia>(context, "via"));
        download.Property(d => d.Id).ValueGeneratedNever();
        download.Property(d => d.By).HasMaxLength(200);
        download.Property(d => d.Via).HasConversion<string>().HasMaxLength(20);
        download.Property(d => d.TokenHash).HasMaxLength(64);
        download.HasOne<InvoiceDocument>().WithMany().HasForeignKey(d => d.DocumentId).OnDelete(DeleteBehavior.Restrict);
        download.HasIndex(d => new { d.DocumentId, d.At });

        var request = modelBuilder.Entity<IssueRequest>();
        request.ToTable(context.PortableTable("issue_request"), t =>
        {
            t.HasAllowedValues<IssueRequestState>(context, "state");
            t.HasAllowedValues<SeriesDocument>(context, "document");
        });
        request.Property(r => r.Id).ValueGeneratedNever();
        request.Property(r => r.Document).HasConversion<string>().HasMaxLength(20);
        request.Property(r => r.State).HasConversion<string>().HasMaxLength(20);
        request.Property(r => r.RequestedBy).HasMaxLength(200);
        request.Property(r => r.EndCode).HasMaxLength(Issuance.CodeMaxLength);
        request.HasIndex(r => new { r.RequestedBy, r.CreatedAt });

        var unit = modelBuilder.Entity<IssueRequestUnit>();
        unit.ToTable(context.PortableTable("issue_request_unit"), t => t.HasAllowedValues<IssueUnitOutcome>(context, "outcome"));
        unit.HasKey(u => new { u.RequestId, u.Seq });
        unit.Property(u => u.Outcome).HasConversion<string>().HasMaxLength(20);
        unit.Property(u => u.Code).HasMaxLength(Issuance.CodeMaxLength);
        unit.Property(u => u.DueDates).HasMaxLength(4000);
        unit.Property(u => u.UnapprovedConfirmed).HasMaxLength(4000);
        unit.HasOne<IssueRequest>().WithMany().HasForeignKey(u => u.RequestId).OnDelete(DeleteBehavior.Cascade);
        unit.HasOne<Prebill>().WithMany().HasForeignKey(u => u.PrebillId).OnDelete(DeleteBehavior.Restrict);
        unit.HasIndex(u => u.PrebillId);
    }

    /// <summary>Amounts in cents (decimal(18,2) on both databases), as the money function stores them.</summary>
    private static PropertyBuilder<T> Money<T>(PropertyBuilder<T> property) => property.HasPrecision(18, 2);
}
