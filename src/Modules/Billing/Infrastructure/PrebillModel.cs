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
        prebill.Property(p => p.State).HasConversion<string>().HasMaxLength(20);
        prebill.Property(p => p.ItemKinds).HasMaxLength(100);
        prebill.Property(p => p.Currency).HasMaxLength(3);
        prebill.JsonColumn(p => p.Snapshot, context, "snapshot");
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
        prebill.Property(p => p.Version).IsConcurrencyToken();
        prebill.HasIndex(p => p.BatchUnitId).IsUnique(); // ADR-0047 §4: a unit never generates twice; NULLs never collide
        prebill.HasIndex(p => p.BatchId);
        prebill.HasIndex(p => new { p.State, p.GeneratedAt, p.Id });
        prebill.HasIndex(p => new { p.GeneratedAt, p.Id }); // the All tab
        prebill.HasIndex(p => new { p.ClientId, p.GeneratedAt, p.Id });
        prebill.HasIndex(p => new { p.ArrangementId, p.GeneratedAt, p.Id });
        prebill.HasIndex(p => new { p.BillingAttorneyId, p.GeneratedAt, p.Id });

        var section = modelBuilder.Entity<PrebillMatter>();
        section.ToTable(context.PortableTable("prebill_matter"));
        section.Property(s => s.Id).ValueGeneratedNever();
        section.HasOne<Prebill>().WithMany().HasForeignKey(s => s.PrebillId).OnDelete(DeleteBehavior.Cascade);
        section.HasIndex(s => new { s.PrebillId, s.Position }).IsUnique();
        section.HasIndex(s => s.MatterId);
        Money(section.Property(s => s.FeesGross));
        Money(section.Property(s => s.Discounts));
        Money(section.Property(s => s.FeesNet));
        Money(section.Property(s => s.Expenses));

        var line = modelBuilder.Entity<PrebillLine>();
        line.ToTable(context.PortableTable("prebill_line"), t => t.HasAllowedValues<PrebillLineKind>(context, "kind"));
        line.Property(l => l.Id).ValueGeneratedNever();
        line.HasOne<Prebill>().WithMany().HasForeignKey(l => l.PrebillId).OnDelete(DeleteBehavior.Cascade);
        line.Property(l => l.Kind).HasConversion<string>().HasMaxLength(30);
        line.HasIndex(l => new { l.PrebillId, l.MatterPosition, l.Day, l.Id }); // by day (exports; the review's sorts)
        // A section's lines in their default order, by keyset, and a scrollbar jump as one seek (prebill-review §3.15, §4).
        line.HasIndex(l => new { l.PrebillId, l.MatterPosition, l.LineOrdinal }).IsUnique();
        line.HasIndex(l => new { l.PrebillId, l.SourceId }).IsUnique();
        line.HasIndex(l => l.SourceId); // which Pre-bills hold an item (ids are unique across Time Entries and instalments)
        line.Property(l => l.Rate).HasPrecision(18, 6);
        line.Property(l => l.RateCurrency).HasMaxLength(3);
        line.Property(l => l.Value).HasPrecision(18, 6).HasPortableName(context, "line_value"); // VALUE is reserved on Oracle
        line.Property(l => l.Factor).HasPrecision(18, 10);
        line.Property(l => l.Fingerprint).HasMaxLength(64);
        line.Property(l => l.ReviewState).HasMaxLength(60);
        line.Property(l => l.OverrideNarrative).HasMaxLength(4000);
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
