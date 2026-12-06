using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Infrastructure;

/// <summary>The nightly integrity check's tables (docs/specs/billing-integrity-check.md §3).</summary>
internal static class IntegrityModel
{
    public static void Configure(ModelBuilder modelBuilder, DbContext context)
    {
        var finding = modelBuilder.Entity<IntegrityFinding>();
        finding.ToTable(context.PortableTable("integrity_finding"));
        finding.Property(f => f.Id).ValueGeneratedNever();
        finding.Property(f => f.CheckCode).HasMaxLength(IntegrityFinding.CodeMaxLength);
        finding.Property(f => f.SubjectKind).HasMaxLength(IntegrityFinding.KindMaxLength);
        finding.Property(f => f.Detail).HasMaxLength(IntegrityFinding.DetailMaxLength);
        finding.Ignore(f => f.Confirmed);
        finding.HasIndex(f => new { f.CheckCode, f.SubjectId, f.ResolvedAt }); // the open finding of a subject
        finding.HasIndex(f => new { f.ResolvedAt, f.LastSeenAt, f.Id }); // the page's tabs, keyset

        var run = modelBuilder.Entity<IntegrityCheckRun>();
        run.ToTable(context.PortableTable("integrity_check_run"));
        run.Property(r => r.Id).ValueGeneratedNever();
        run.JsonColumn(r => r.Marks, context, "marks");
        run.JsonColumn(r => r.Carry, context, "carry");
        run.HasIndex(r => r.StartedAt);
    }
}
