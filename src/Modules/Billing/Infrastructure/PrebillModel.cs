using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Infrastructure;

/// <summary>
/// The Pre-bill and Pre-bill Batch tables (ADR-0047, ADR-0055; docs/specs/prebill-emission.md §3.1, §3.10, §4 "Queries and indexes").
/// client_id references Legal's client (ADR-0031: written as SQL in the migration). A line's source is a Time Entry or a Fixed-fee
/// Instalment, kept without a foreign key: Time &amp; Expense keeps only its flag, and "which Pre-bill holds this item" is answered by
/// the (source_kind, source_id) index.
/// </summary>
internal static class PrebillModel
{
    public static void Configure(ModelBuilder modelBuilder, DbContext context)
    {
        var prebill = modelBuilder.Entity<Prebill>();
        prebill.ToTable(context.PortableTable("prebill"), t => t.HasAllowedValues<PrebillState>(context, "state"));
        prebill.Property(p => p.Id).ValueGeneratedNever();
        prebill.Property(p => p.Number).HasPortableName(context, "prebill_number"); // NUMBER is reserved on Oracle
        prebill.HasIndex(p => p.Number).IsUnique();
        prebill.HasOne<BillingArrangement>().WithMany().HasForeignKey(p => p.ArrangementId).OnDelete(DeleteBehavior.Restrict);
        prebill.Property(p => p.State).HasConversion<string>().HasMaxLength(30); // "ReviewedWithRestrictions"
        prebill.Property(p => p.ItemKinds).HasMaxLength(100);
        prebill.Property(p => p.Currency).HasMaxLength(3);
        prebill.JsonColumn(p => p.Snapshot, context, "snapshot");
        prebill.JsonColumn(p => p.MathTerms, context, "math_terms");
        Money(prebill.Property(p => p.FeesGross));
        Money(prebill.Property(p => p.Discounts));
        Money(prebill.Property(p => p.FeesNet));
        Money(prebill.Property(p => p.Expenses));
        Money(prebill.Property(p => p.Total));
        Money(prebill.Property(p => p.ValuesChangedBy));
        prebill.Property(p => p.EngineVersion).HasMaxLength(20);
        prebill.Property(p => p.GeneratedBy).HasMaxLength(200);
        prebill.Property(p => p.CanceledBy).HasMaxLength(200);
        prebill.Property(p => p.CancelReason).HasMaxLength(Prebill.ReasonMaxLength);
        prebill.Property(p => p.ForwardedBy).HasMaxLength(200);
        prebill.Property(p => p.AdjustInstruction).HasMaxLength(Prebill.ReasonMaxLength);
        prebill.Property(p => p.AdjustedBy).HasMaxLength(200);
        prebill.Property(p => p.Version).IsConcurrencyToken();
        prebill.HasIndex(p => p.BatchUnitId).IsUnique(); // ADR-0047 §4: a unit never generates twice; NULLs never collide
        prebill.HasIndex(p => p.BatchId);
        prebill.HasIndex(p => new { p.State, p.GeneratedAt, p.Id });
        prebill.HasIndex(p => new { p.GeneratedAt, p.Id }); // the All tab
        prebill.HasIndex(p => new { p.ClientId, p.GeneratedAt, p.Id });
        prebill.HasIndex(p => new { p.ArrangementId, p.GeneratedAt, p.Id });
        prebill.HasIndex(p => new { p.BillingAttorneyId, p.GeneratedAt, p.Id });

        var section = modelBuilder.Entity<PrebillMatter>();
        section.ToTable(context.PortableTable("prebill_matter"), t =>
        {
            t.HasAllowedValues<PrebillSectionState>(context, "state");
            t.HasAllowedValues<ReviewerOrigin>(context, "reviewer_origin");
        });
        section.Property(s => s.Id).ValueGeneratedNever();
        section.HasOne<Prebill>().WithMany().HasForeignKey(s => s.PrebillId).OnDelete(DeleteBehavior.Cascade);
        section.HasIndex(s => new { s.PrebillId, s.Position }).IsUnique();
        section.HasIndex(s => s.MatterId);
        // The review (prebill-review §3.2, §4): counts per state on the summary; "Minhas revisões" and "Meus casos" by reviewer.
        section.Property(s => s.State).HasConversion<string>().HasMaxLength(30);
        section.HasIndex(s => new { s.PrebillId, s.State });
        section.HasIndex(s => new { s.ReviewerProfessionalId, s.State, s.PrebillId });
        section.Property(s => s.ReviewerFlow).HasMaxLength(PrebillMatter.FlowMaxLength); // null: nobody (Oracle keeps no empty strings)
        section.Property(s => s.ReviewerOrigin).HasConversion<string>().HasMaxLength(20); // ADR-0060
        section.Ignore(s => s.IsOpen);
        section.Property(s => s.ConcludedBy).HasMaxLength(200);
        section.Property(s => s.Restriction).HasMaxLength(PrebillMatter.TextMaxLength);
        section.Property(s => s.ReturnInstruction).HasMaxLength(PrebillMatter.TextMaxLength);
        section.Property(s => s.ReturnedBy).HasMaxLength(200);
        // The names the navigator sorts and filters by on a large Pre-bill (ux-v2 §11, step 8b2c): search keys, no index for the sorts
        // (every query stays inside the Pre-bill's (prebill_id, position) range); the ids are indexed for the outbox's refresh.
        section.Property(s => s.ClientCode).HasMaxLength(PrebillMatter.CodeKeyMaxLength);
        section.Property(s => s.ClientName).HasMaxLength(PrebillMatter.NameKeyMaxLength);
        section.Property(s => s.MatterCode).HasMaxLength(PrebillMatter.CodeKeyMaxLength);
        section.Property(s => s.MatterTitle).HasMaxLength(PrebillMatter.TitleKeyMaxLength);
        section.Property(s => s.ResponsiblePartnerName).HasMaxLength(PrebillMatter.NameKeyMaxLength);
        section.Property(s => s.ReviewerName).HasMaxLength(PrebillMatter.NameKeyMaxLength);
        section.HasIndex(s => s.ClientId);
        section.HasIndex(s => s.ResponsiblePartnerId);

        var reviewer = modelBuilder.Entity<PrebillReviewer>();
        reviewer.ToTable(context.PortableTable("prebill_reviewer"));
        reviewer.HasKey(r => new { r.PrebillId, r.MatterPosition, r.ProfessionalId });
        reviewer.HasOne<Prebill>().WithMany().HasForeignKey(r => r.PrebillId).OnDelete(DeleteBehavior.Cascade);
        reviewer.HasIndex(r => new { r.ProfessionalId, r.PrebillId }); // "may this Professional see this Pre-bill" (§3.2 Visibility)
        Money(section.Property(s => s.FeesGross));
        Money(section.Property(s => s.Discounts));
        Money(section.Property(s => s.FeesNet));
        Money(section.Property(s => s.Expenses));

        // The stored layers (prebill-review §3.1, §3.8.1): rounding groups, and the Pre-bill's totals apart from its header.
        var group = modelBuilder.Entity<PrebillGroup>();
        group.ToTable(context.PortableTable("prebill_group"));
        group.Property(g => g.Id).ValueGeneratedNever();
        group.HasOne<Prebill>().WithMany().HasForeignKey(g => g.PrebillId).OnDelete(DeleteBehavior.Cascade);
        group.Ignore(g => g.Key);
        group.HasIndex(g => new { g.PrebillId, g.MatterPosition, g.GroupKey }).IsUnique(); // a local edit finds its groups by key (§4)
        group.HasIndex(g => new { g.PrebillId, g.BilledAsId }); // the per-Professional card and tab (§4)
        group.Property(g => g.Rate).HasPrecision(24, 10);
        group.Property(g => g.RateCurrency).HasMaxLength(3);
        group.Property(g => g.Factor).HasPrecision(18, 10);
        group.Property(g => g.Month).HasPortableName(context, "group_month"); // MONTH is a keyword on Oracle
        group.Property(g => g.GroupKey).HasMaxLength(64);
        group.Property(g => g.Lines).HasPortableName(context, "line_count");
        group.Property(g => g.ValueSum).HasPrecision(38, 10); // exact: never rounded (§3.1)
        Money(group.Property(g => g.Amount));

        // The per-Professional totals (ux-v2 §3.1): one row per section, billed-as, Category, rate and exchange rate, kept by difference.
        var professional = modelBuilder.Entity<PrebillProfessionalTotal>();
        professional.ToTable(context.PortableTable("prebill_professional_total"));
        professional.Property(t => t.Id).ValueGeneratedNever();
        professional.HasOne<Prebill>().WithMany().HasForeignKey(t => t.PrebillId).OnDelete(DeleteBehavior.Cascade);
        professional.Ignore(t => t.Key);
        professional.HasIndex(t => new { t.PrebillId, t.MatterPosition }); // the tab's sum and an edit's sections (§11)
        professional.Property(t => t.Rate).HasPrecision(24, 10);
        professional.Property(t => t.RateCurrency).HasMaxLength(3);
        professional.Property(t => t.Factor).HasPrecision(18, 10);
        professional.Property(t => t.Lines).HasPortableName(context, "line_count");
        professional.Property(t => t.ValueSum).HasPrecision(38, 10); // exact: never rounded

        var totals = modelBuilder.Entity<PrebillTotalsRow>();
        totals.ToTable(context.PortableTable("prebill_totals"));
        totals.HasKey(t => t.PrebillId);
        totals.Property(t => t.PrebillId).ValueGeneratedNever();
        totals.HasOne<Prebill>().WithOne().HasForeignKey<PrebillTotalsRow>(t => t.PrebillId).OnDelete(DeleteBehavior.Cascade);
        totals.Ignore(t => t.Recalculating);
        Money(totals.Property(t => t.FeesGross));
        Money(totals.Property(t => t.Discounts));
        Money(totals.Property(t => t.FeesNet));
        Money(totals.Property(t => t.Expenses));
        Money(totals.Property(t => t.Total));

        var request = modelBuilder.Entity<PrebillReviewRequest>();
        request.ToTable(context.PortableTable("prebill_review_request"));
        request.Property(r => r.Id).ValueGeneratedNever();
        request.HasOne<Prebill>().WithMany().HasForeignKey(r => r.PrebillId).OnDelete(DeleteBehavior.Cascade);
        request.Property(r => r.IdempotencyKey).HasMaxLength(PrebillReviewRequest.KeyMaxLength);
        request.HasIndex(r => new { r.PrebillId, r.IdempotencyKey }).IsUnique(); // §3.8.3
        request.HasIndex(r => r.CreatedAt); // the nightly purge
        request.Property(r => r.BodyHash).HasMaxLength(64);
        request.Property(r => r.Status).HasPortableName(context, "http_status");
        request.JsonColumn(r => r.Outcome, context, "outcome");

        var line = modelBuilder.Entity<PrebillLine>();
        line.ToTable(context.PortableTable("prebill_line"), t =>
        {
            t.HasAllowedValues<PrebillLineKind>(context, "kind");
            t.HasAllowedValues<PrebillLineState>(context, "state");
        });
        line.Property(l => l.Id).ValueGeneratedNever();
        line.HasOne<Prebill>().WithMany().HasForeignKey(l => l.PrebillId).OnDelete(DeleteBehavior.Cascade);
        line.Property(l => l.Kind).HasConversion<string>().HasMaxLength(30);
        line.HasIndex(l => new { l.PrebillId, l.MatterPosition, l.Day, l.Id }); // by day (exports; the review's sorts)
        // A section's lines in their default order, by keyset, and a scrollbar jump as one seek (prebill-review §3.15, §4).
        line.HasIndex(l => new { l.PrebillId, l.MatterPosition, l.LineOrdinal }).IsUnique();
        line.HasIndex(l => new { l.PrebillId, l.SourceId }).IsUnique();
        line.HasIndex(l => l.SourceId); // which Pre-bills hold an item (ids are unique across Time Entries and instalments)
        line.Property(l => l.Rate).HasPrecision(24, 10); // the valuation's rate, exact (it decides the line's group)
        line.Property(l => l.RateCurrency).HasMaxLength(3);
        // As the valuation keeps it (24,10: a raw value has up to 10 decimals, Money.RawScale): the lines add up to their groups exactly.
        line.Property(l => l.Value).HasPrecision(24, 10).HasPortableName(context, "line_value"); // VALUE is reserved on Oracle
        line.Property(l => l.Factor).HasPrecision(18, 10);
        line.Property(l => l.Fingerprint).HasMaxLength(64);
        line.Property(l => l.ReviewState).HasMaxLength(60);
        // In the totals or out (prebill-review §3.1); 'Billable' by the column's default too, which the set-based emission's INSERT … SELECT
        // leaves to the database (it names only the columns it fills).
        line.Property(l => l.State).HasConversion<string>().HasMaxLength(20).HasDefaultValue(PrebillLineState.Billable).HasSentinel((PrebillLineState)(-1));
        line.Property(l => l.Edited).HasDefaultValue(false);
        // Which fields differ from the originals (ux-v2 §8); 0 by the column's default for the set-based emission's INSERT … SELECT.
        line.Property(l => l.ChangedFields).HasDefaultValue(PrebillLineChanges.None);
        line.Property(l => l.OriginalNarrativeHash).HasMaxLength(64);
        line.Ignore(l => l.HasOriginals);
        line.Property(l => l.OriginalValue).HasPrecision(24, 10);
        line.Property(l => l.Instalment).HasMaxLength(1000);

        var discount = modelBuilder.Entity<PrebillDiscount>();
        discount.ToTable(context.PortableTable("prebill_discount"));
        discount.Property(d => d.Id).ValueGeneratedNever();
        discount.HasOne<Prebill>().WithMany().HasForeignKey(d => d.PrebillId).OnDelete(DeleteBehavior.Cascade);
        discount.HasIndex(d => new { d.PrebillId, d.MatterId, d.Position });
        discount.Property(d => d.Source).HasMaxLength(30);
        discount.Property(d => d.Label).HasMaxLength(200);
        discount.Property(d => d.Percent).HasPrecision(9, 4).HasPortableName(context, "discount_percent");
        Money(discount.Property(d => d.Base)).HasPortableName(context, "discount_base");
        Money(discount.Property(d => d.Amount));
        discount.Property(d => d.Month).HasPortableName(context, "discount_month");

        var payor = modelBuilder.Entity<PrebillPayorAmount>();
        payor.ToTable(context.PortableTable("prebill_payor_amount"));
        payor.Property(p => p.Id).ValueGeneratedNever();
        payor.HasOne<Prebill>().WithMany().HasForeignKey(p => p.PrebillId).OnDelete(DeleteBehavior.Cascade);
        payor.HasIndex(p => new { p.PrebillId, p.PayorPosition, p.MatterId });
        payor.Property(p => p.ItemKind).HasMaxLength(20);
        Money(payor.Property(p => p.Gross));
        Money(payor.Property(p => p.Discounts));
        Money(payor.Property(p => p.Net));

        // One row per Payor (prebill-review §3.1): the Payors tab by position or by net, and the summary's top Payors.
        var payorTotal = modelBuilder.Entity<PrebillPayorTotal>();
        payorTotal.ToTable(context.PortableTable("prebill_payor_total"));
        payorTotal.Property(p => p.Id).ValueGeneratedNever();
        payorTotal.HasOne<Prebill>().WithMany().HasForeignKey(p => p.PrebillId).OnDelete(DeleteBehavior.Cascade);
        payorTotal.HasIndex(p => new { p.PrebillId, p.PayorPosition }).IsUnique();
        payorTotal.HasIndex(p => new { p.PrebillId, p.Net, p.PayorPosition });
        payorTotal.Property(p => p.Share).HasPrecision(5, 2).HasPortableName(context, "share_percent"); // SHARE is reserved on Oracle
        payorTotal.Property(p => p.OwnDiscountPercent).HasPrecision(5, 2);
        payorTotal.Property(p => p.SplitStored);
        Money(payorTotal.Property(p => p.Gross));
        Money(payorTotal.Property(p => p.Discounts));
        Money(payorTotal.Property(p => p.Net));
        payorTotal.Property(p => p.PayorCurrency).HasMaxLength(3);
        payorTotal.Property(p => p.PayorRate).HasPrecision(18, 10);
        payorTotal.Ignore(p => p.NetInPayorCurrency);
        // Its key to Legal's office is raw SQL (ADR-0031, PayorBillingOfficeSql); read by Pre-bill id only, so no index of its own.

        // The Exchange Rates a Pre-bill used (billing-methods-m3b.md §3.4, §3.7): one row per pair, read by Pre-bill.
        var rate = modelBuilder.Entity<PrebillExchangeRate>();
        rate.ToTable(context.PortableTable("prebill_exchange_rate"), t =>
        {
            t.HasAllowedValues<LegalDesk.Platform.Indicators.Contracts.ExchangeRateSource>(context, "source");
            t.HasRange(context, "rate", 0.0000000001m, 99999999.9999999999m); // > 0, within numeric(18,10)
        });
        rate.Property(r => r.Id).ValueGeneratedNever();
        rate.HasOne<Prebill>().WithMany().HasForeignKey(r => r.PrebillId).OnDelete(DeleteBehavior.Cascade);
        rate.HasIndex(r => new { r.PrebillId, r.FromCurrency, r.ToCurrency }).IsUnique();
        rate.Property(r => r.FromCurrency).HasMaxLength(10);
        rate.Property(r => r.ToCurrency).HasMaxLength(10);
        rate.Property(r => r.Rate).HasPrecision(18, 10);
        rate.Property(r => r.Source).HasMaxLength(10);
        rate.Property(r => r.Bulletin).HasMaxLength(40);

        var history = modelBuilder.Entity<PrebillEvent>();
        history.ToTable(context.PortableTable("prebill_event"), t => t.HasAllowedValues<PrebillEventKind>(context, "kind"));
        history.Property(e => e.Id).ValueGeneratedNever();
        history.HasOne<Prebill>().WithMany().HasForeignKey(e => e.PrebillId).OnDelete(DeleteBehavior.Cascade);
        history.HasIndex(e => new { e.PrebillId, e.At, e.Id }); // the history, newest first, by keyset (prebill-review §3.14)
        history.Property(e => e.Kind).HasConversion<string>().HasMaxLength(30);
        history.Property(e => e.At).HasPortableName(context, "occurred_at"); // AT and BY are reserved on Oracle
        history.Property(e => e.By).HasMaxLength(200).HasPortableName(context, "changed_by");
        history.Property(e => e.Version).HasPortableName(context, "prebill_version");
        history.Property(e => e.Reason).HasMaxLength(Prebill.ReasonMaxLength);
        history.Property(e => e.Detail).HasMaxLength(2000);

        var batch = modelBuilder.Entity<PrebillBatch>();
        batch.ToTable(context.PortableTable("prebill_batch"), t =>
        {
            t.HasAllowedValues<PrebillBatchState>(context, "state");
            t.HasAllowedValues<PrebillBatchCriterion>(context, "criterion");
        });
        batch.Property(b => b.Id).ValueGeneratedNever();
        batch.Property(b => b.Number).HasPortableName(context, "batch_number");
        batch.HasIndex(b => b.Number).IsUnique();
        batch.Property(b => b.State).HasConversion<string>().HasMaxLength(20);
        batch.Property(b => b.Criterion).HasConversion<string>().HasMaxLength(20);
        batch.JsonColumn(b => b.Selection, context, "selection");
        batch.Property(b => b.ItemKinds).HasMaxLength(100);
        batch.Property(b => b.RequestedBy).HasMaxLength(200);
        batch.Property(b => b.CanceledBy).HasMaxLength(200);
        batch.Property(b => b.IdempotencyKey).HasMaxLength(320);
        batch.HasIndex(b => b.IdempotencyKey).IsUnique(); // NULLs never collide on either database
        batch.HasIndex(b => new { b.RequestedBy, b.RequestedAt });
        batch.HasIndex(b => new { b.State, b.RequestedAt });

        var unit = modelBuilder.Entity<PrebillBatchUnit>();
        unit.ToTable(context.PortableTable("prebill_batch_unit"), t => t.HasAllowedValues<PrebillUnitOutcome>(context, "outcome"));
        unit.Property(u => u.Id).ValueGeneratedNever();
        unit.HasOne<PrebillBatch>().WithMany().HasForeignKey(u => u.BatchId).OnDelete(DeleteBehavior.Cascade);
        unit.HasOne<BillingArrangement>().WithMany().HasForeignKey(u => u.ArrangementId).OnDelete(DeleteBehavior.Restrict);
        unit.Property(u => u.Outcome).HasConversion<string>().HasMaxLength(30);
        unit.Property(u => u.ErrorCode).HasMaxLength(60);
        unit.Property(u => u.Note).HasMaxLength(PrebillBatchUnit.NoteMaxLength);
        unit.Property(u => u.Version).IsConcurrencyToken();
        unit.HasIndex(u => new { u.BatchId, u.ArrangementId }).IsUnique();
        unit.HasIndex(u => new { u.BatchId, u.Outcome, u.Weight, u.Id }); // counts per outcome and the units page (keyset)

        var claim = modelBuilder.Entity<PrebillArrangementClaim>();
        claim.ToTable(context.PortableTable("prebill_arrangement_claim"));
        claim.HasKey(c => c.ArrangementId);
        claim.Property(c => c.ArrangementId).ValueGeneratedNever();
        claim.HasOne<BillingArrangement>().WithMany().HasForeignKey(c => c.ArrangementId).OnDelete(DeleteBehavior.Cascade);
        claim.HasOne<PrebillBatch>().WithMany().HasForeignKey(c => c.BatchId).OnDelete(DeleteBehavior.Cascade);
        claim.HasIndex(c => c.BatchId);
    }

    /// <summary>Amounts in cents, as stored by the money function (decimal(18,2) on both databases).</summary>
    private static Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<T> Money<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<T> property) =>
        property.HasPrecision(18, 2);
}
