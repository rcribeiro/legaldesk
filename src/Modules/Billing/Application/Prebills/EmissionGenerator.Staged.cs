using System.Data.Common;
using System.Linq.Expressions;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>How emission reads the time it bills (prebill-review §4): set-based through the Item Stage, or item by item (tests only).</summary>
public sealed class EmissionOptions
{
    /// <summary>
    /// The item-by-item read of milestone 2 (pages of 2,000 entries, valuations by id): kept only so the property test can show that the
    /// set-based path gives exactly the same lines and amounts (prebill-review §4 "How it is tested"). Never set in production.
    /// </summary>
    public bool ItemByItem { get; set; }

    /// <summary>
    /// Tests only: called in the unit's transaction once its result is written (the Pre-bill's id when one was), before the commit; the
    /// property test reads what was written and throws to roll it back, then runs the same unit by the other path.
    /// </summary>
    internal Func<BillingDbContext, PrebillUnitResult, Guid?, CancellationToken, Task>? BeforeCommit { get; set; }
}

/// <summary>
/// What the set-based read found (prebill-review §4 "Set-based emission", steps 1-2): how many entries are staged (and will be linked),
/// the valuation causes and currencies per Matter, the rounding groups, the months billed and each Matter's line count, minutes and
/// exact value. Nothing per line: memory is the groups (≈ 25,000 at the target) whatever the number of lines.
/// </summary>
internal sealed record StagedTime(
    int Count,
    PrebillLineKind Kind,
    IReadOnlyList<(Guid MatterId, string? Problem, Guid BilledAs, int Count)> Causes,
    IReadOnlyList<(Guid MatterId, string Currency, int Count)> Currencies,
    IReadOnlyList<StoredGroup> Groups,
    IReadOnlyList<(Guid MatterId, DateOnly Month)> Months,
    IReadOnlyDictionary<Guid, (int Lines, int Minutes, decimal Value)> PerMatter)
{
    /// <summary>
    /// Valor mínimo or Misto: deferred entries (picked up before the period) whose work month is before every period this Pre-bill can
    /// bill, per Matter. They can't be billed by period, and are never dropped silently: Billing Issue <c>deferred-outside-period</c>.
    /// </summary>
    public IReadOnlyList<(Guid MatterId, int Count)> OutsidePeriods { get; init; } = [];
}

internal sealed partial class EmissionGenerator
{
    /// <summary>
    /// Stages the unit's entries (Time &amp; Expense), narrows the stage to what this Pre-bill bills (a fixed fee's consumed entries, a
    /// minimum's periods, each rounded apart), then reads in a handful of aggregate statements what the money function and the Billing
    /// Issues need. ≈ 10 statements whatever the size; the lines are inserted by the writer from the same stage.
    /// </summary>
    private async Task<StagedTime> StageAsync(
        BillingArrangement arrangement, PrebillBatch batch, IReadOnlyList<MatterDays> readRanges, DbTransaction transaction, bool fixedFee, bool consumes,
        IReadOnlyList<(DateOnly ReferenceStart, DateOnly ReferenceEnd)> periods, bool minimum, IReadOnlyList<MinimumPeriod> minimumPeriods, bool valuesNeeded, CancellationToken ct)
    {
        IReadOnlyList<(Guid MatterId, int Count)> outside = [];
        var staged = await items.StageAsync(readRanges, DeferredRanges(arrangement, batch.FeesFrom, readRanges), batch.FeesTo, transaction, ct);

        // Narrow: a fixed fee bills only the time its instalments consume (at 0,00); a minimum only its periods' time, each period's
        // time rounded apart (billing-methods-m3.md §3.3). What is taken out stays Unbilled (never linked).
        if (fixedFee)
        {
            staged -= !consumes || periods.Count == 0
                ? await db.StagedItems.ExecuteDeleteAsync(ct)
                : await db.StagedItems.Where(Not(InAny(periods.Select(p => (p.ReferenceStart, p.ReferenceEnd))))).ExecuteDeleteAsync(ct);
        }
        else if (minimum)
        {
            foreach (var period in minimumPeriods)
            {
                var from = period.From;
                await db.StagedItems.Where(s => s.WorkedOn >= period.From && s.WorkedOn <= period.To)
                    .ExecuteUpdateAsync(u => u.SetProperty(s => s.RoundingPeriod, (DateOnly?)from), ct);
            }

            // An entry outside every period this Pre-bill bills stays Unbilled (a period not yet ended); a deferred one outside every
            // period the arrangement has (before its reference start, after its end) can never be billed: a Billing Issue
            // (deferred-outside-period, billing-methods-m3.md §3.3), never silently left behind. The same test as item by item.
            if (arrangement.FixedReferenceStart is { } before)
            {
                var after = arrangement.FixedReferenceEnd ?? DateOnly.MaxValue;
                outside = [.. (await db.StagedItems.Where(s => s.RoundingPeriod == null && s.Deferred && (s.WorkedOn < before || s.WorkedOn > after))
                    .GroupBy(s => s.MatterId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct)).Select(x => (x.Key, x.Count))];
            }

            staged -= await db.StagedItems.Where(s => s.RoundingPeriod == null).ExecuteDeleteAsync(ct);
        }

        if (fixedFee)
        {
            var consumed = await db.StagedItems.GroupBy(s => new { s.MatterId, s.WorkedMonth })
                .Select(g => new { g.Key.MatterId, g.Key.WorkedMonth, Lines = g.Count(), Minutes = g.Sum(s => s.BillableMinutes) }).ToListAsync(ct);
            return new StagedTime(staged, PrebillLineKind.TimeInFixedFee, [], [], [], [.. consumed.Select(m => (m.MatterId, m.WorkedMonth))],
                consumed.GroupBy(m => m.MatterId).ToDictionary(g => g.Key, g => (g.Sum(m => m.Lines), g.Sum(m => m.Minutes), 0m)));
        }

        // Valuation causes (spec §3.4 step 4): entries without a valuation, or valued with a problem, per Matter and billed-as.
        var causes = await (
            from s in db.StagedItems
            join v in db.Valuations on s.Id equals v.TimeEntryId into vs
            from v in vs.DefaultIfEmpty()
            where v == null || v.Problem != null
            group s by new { s.MatterId, Problem = v == null ? null : v.Problem, s.BilledAsId } into g
            select new { g.Key.MatterId, g.Key.Problem, g.Key.BilledAsId, Count = g.Count() }).ToListAsync(ct);

        // 2. The rounding groups and months: one aggregate over the stage and the valuations (prebill-review §4 step 2). It also gives
        //    the rates' currencies per Matter (one must be the arrangement's) and each Matter's lines and minutes.
        var rows = await (
            from s in db.StagedItems
            join v in db.Valuations on s.Id equals v.TimeEntryId
            where v.Problem == null
            group new { s.BillableMinutes, v.Value } by new { s.MatterId, s.BilledAsId, v.Rate, v.InvoiceCategoryId, v.Currency, s.WorkedMonth, s.RoundingPeriod } into g
            select new
            {
                g.Key.MatterId,
                g.Key.BilledAsId,
                g.Key.Rate,
                g.Key.InvoiceCategoryId,
                g.Key.Currency,
                g.Key.WorkedMonth,
                g.Key.RoundingPeriod,
                Lines = g.Count(),
                Minutes = g.Sum(x => x.BillableMinutes),
                Value = g.Sum(x => x.Value),
            }).ToListAsync(ct);
        var currencies = rows.Where(r => r.Currency is not null).GroupBy(r => (r.MatterId, r.Currency!)).Select(g => (g.Key.MatterId, g.Key.Item2, g.Sum(r => r.Lines))).ToList();

        // A rate without a currency is the arrangement's: the same group as one stated in it. Only when nothing stops the Pre-bill.
        var groups = causes.Count == 0 && valuesNeeded
            ? [.. rows.GroupBy(r => new PrebillGroupKey(r.MatterId, r.BilledAsId, r.Rate, r.InvoiceCategoryId, r.Currency ?? arrangement.Currency, 1m, r.WorkedMonth, r.RoundingPeriod))
                .Select(g => new StoredGroup(g.Key, g.Sum(r => r.Lines), g.Sum(r => r.Minutes), g.Sum(r => r.Value)))]
            : new List<StoredGroup>();

        return new StagedTime(
            staged, PrebillLineKind.Time,
            [.. causes.Select(c => (c.MatterId, c.Problem, c.BilledAsId, c.Count))],
            currencies,
            groups,
            [.. groups.Select(g => (g.Key.MatterId, g.Key.Month)).Distinct()],
            groups.GroupBy(g => g.Key.MatterId).ToDictionary(g => g.Key, g => (g.Sum(x => x.Lines), g.Sum(x => x.Minutes), g.Sum(x => x.ValueSum))))
        {
            OutsidePeriods = outside,
        };
    }

    /// <summary>
    /// Where this unit picks up deferred entries whatever the batch's "from" (prebill-review §3.6): every month before the batch's "from"
    /// that this arrangement covers for a Matter's fees, ended coverage included (an entry deferred from this arrangement's Pre-bill is
    /// its pending work even after the Matter moved to another arrangement), up to the day before the first day the unit reads anyway;
    /// an entry of a month another arrangement covered is that one's. None without a "from" (everything pending is read).
    /// </summary>
    internal static List<MatterDays> DeferredRanges(BillingArrangement arrangement, DateOnly? feesFrom, IReadOnlyList<MatterDays> readRanges)
    {
        var deferred = new List<MatterDays>();
        if (feesFrom is not { } from)
        {
            return deferred;
        }

        foreach (var c in arrangement.Coverage.Where(c => c.ItemKind == ItemKind.Fees && c.FromMonth < from).OrderBy(c => c.MatterId).ThenBy(c => c.FromMonth))
        {
            var read = readRanges.Where(r => r.MatterId == c.MatterId).ToList();
            if (read.Any(r => r.From is null))
            {
                continue; // the Matter is read from its first pending entry
            }

            var cut = read.Select(r => r.From!.Value).Append(from).Min();
            var end = c.ToMonth is { } to ? to.AddMonths(1).AddDays(-1) : DateOnly.MaxValue;
            end = end < cut ? end : cut.AddDays(-1);
            if (c.FromMonth <= end)
            {
                deferred.Add(new MatterDays(c.MatterId, c.FromMonth, end));
            }
        }

        return deferred;
    }

    private static Expression<Func<StagedItem, bool>> InAny(IEnumerable<(DateOnly From, DateOnly To)> periods)
    {
        var s = Expression.Parameter(typeof(StagedItem), "s");
        var day = Expression.Property(s, nameof(StagedItem.WorkedOn));
        Expression body = Expression.Constant(false);
        foreach (var (from, to) in periods)
        {
            body = Expression.OrElse(body, Expression.AndAlso(
                Expression.GreaterThanOrEqual(day, Value(from)), Expression.LessThanOrEqual(day, Value(to))));
        }

        return Expression.Lambda<Func<StagedItem, bool>>(body, s);
    }

    private static Expression<Func<StagedItem, bool>> Not(Expression<Func<StagedItem, bool>> predicate) =>
        Expression.Lambda<Func<StagedItem, bool>>(Expression.Not(predicate.Body), predicate.Parameters);

    /// <summary>A value as a query parameter (a closure member), never inlined as a literal.</summary>
    private static MemberExpression Value(DateOnly value) => Expression.Property(Expression.Constant(new Holder(value)), nameof(Holder.Day));

    private sealed record Holder(DateOnly Day);
}
