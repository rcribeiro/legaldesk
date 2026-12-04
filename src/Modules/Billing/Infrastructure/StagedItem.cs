using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Infrastructure;

/// <summary>
/// A row of the Item Stage as Billing reads it (<see cref="ItemStage"/>; ADR-0057 §7): an entry Time &amp; Expense staged for the unit,
/// with its routing columns. Billing narrows the stage (periods, fixed-fee consumption), aggregates its rounding groups and inserts its
/// lines from it, never reading Time &amp; Expense's tables. Mapped so the queries are LINQ on both providers; the table is not
/// Billing's (excluded from its migrations: a temporary table on PostgreSQL, Time &amp; Expense's Oracle migration on Oracle).
/// </summary>
internal sealed class StagedItem
{
    public Guid Id { get; private set; }
    public int ItemVersion { get; private set; }
    public Guid MatterId { get; private set; }
    public DateOnly WorkedOn { get; private set; }

    /// <summary>The first day of <see cref="WorkedOn"/>'s month (the groups are per month).</summary>
    public DateOnly WorkedMonth { get; private set; }
    public Guid ProfessionalId { get; private set; }
    public Guid BilledAsId { get; private set; }
    public int BillableMinutes { get; private set; }
    public string ApprovalStatus { get; private set; } = "";
    public string ReviewStatus { get; private set; } = "";

    /// <summary>The entry was deferred (<c>deferred_until</c> set, prebill-review §3.6): pending work this arrangement must bill.</summary>
    public bool Deferred { get; private set; }

    /// <summary>A Minimum or Excess Period's first day, set by the unit (billing-methods-m3.md §3.3); null otherwise.</summary>
    public DateOnly? RoundingPeriod { get; private set; }

    /// <summary>The entry's Worked Time, kept on its Pre-bill line for the per-Professional summary.</summary>
    public int? WorkedMinutes { get; private set; }

    public static void Configure(ModelBuilder modelBuilder, DbContext context)
    {
        var stage = modelBuilder.Entity<StagedItem>();
        stage.ToTable(context.PortableTable("item_stage"), t => t.ExcludeFromMigrations());
        stage.Property(s => s.Id).ValueGeneratedNever();
        stage.Property(s => s.ApprovalStatus).HasMaxLength(10);
        stage.Property(s => s.ReviewStatus).HasMaxLength(10);
    }
}
