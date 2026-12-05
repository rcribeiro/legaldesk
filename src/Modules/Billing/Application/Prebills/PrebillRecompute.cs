using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>A section an act edits, with the <c>content_version</c> the client last read (prebill-review §3.8.2).</summary>
/// <param name="CheckOnly">
/// Locked and checked against <paramref name="ContentVersion"/> but not changed by the act: it is left out of
/// <see cref="PrebillRecompute.Sections"/> and of what <see cref="PrebillRecompute.ApplyAsync"/> and <see cref="PrebillRecompute.TouchAsync"/>
/// write (no new version, no recompute). Edit Total's sections whose lines all keep their time (prebill-review §3.5 rule 2).
/// </param>
public sealed record SectionEdit(int Position, int ContentVersion, bool CheckOnly = false);

/// <summary>The header's fields an act reads under its sections' locks (§3.8.8: re-read, never locked).</summary>
public sealed record LockedHeader(
    PrebillState State, string? MathTerms, long Number, DateOnly? FeesFrom, DateOnly FeesTo, Guid ArrangementId, string Currency, int Version, DateTimeOffset GeneratedAt);

/// <summary>What a local recompute answered.</summary>
public abstract record RecomputeOutcome;

/// <summary>409 <c>stale</c>: a section moved since the client read it; nothing was saved.</summary>
public sealed record RecomputeStale(int Position, int ContentVersion) : RecomputeOutcome;

/// <summary>The act can't be applied: <c>prebill-not-in-review</c>, <c>prebill-terms-missing</c>.</summary>
public sealed record RecomputeRefused(string Code) : RecomputeOutcome;

/// <summary>A section after the act: both versions, its lines and minutes, and its amounts unless <paramref name="SpreadPending"/>.</summary>
public sealed record SectionAmounts(
    int Position, Guid MatterId, int ContentVersion, int AmountsVersion, int Lines, int Minutes, decimal FeesGross, decimal Discounts, decimal FeesNet, bool SpreadPending,
    int? EditedLines = null);

/// <summary>A Payor's total after the act (only those that changed).</summary>
public sealed record PayorTotalChange(Guid PayorId, int PayorPosition, decimal Gross, decimal Discounts, decimal Net);

/// <summary>The Pre-bill's totals after the act; <paramref name="Recalculating"/> while the re-spread is behind.</summary>
public sealed record PrebillTotalsNow(decimal FeesGross, decimal Discounts, decimal FeesNet, decimal Total, int Lines, int Minutes, bool Recalculating);

/// <summary>The act was applied; <paramref name="RespreadNeeded"/>: call <see cref="PrebillRecompute.AfterCommitAsync"/> once committed.</summary>
/// <param name="Spanning">The terms span Matters: the act left the Pre-bill dirty (a job runs, or <see cref="PrebillRespreadKick"/> starts one).</param>
public sealed record RecomputeDone(IReadOnlyList<SectionAmounts> Sections, PrebillTotalsNow Totals, IReadOnlyList<PayorTotalChange> Payors, bool RespreadNeeded, bool Spanning = false) : RecomputeOutcome;

/// <summary>
/// The incremental recompute of a Pre-bill in review (docs/specs/prebill-review.md §3.8.2): an act's lines change their rounding groups by
/// difference, then the touched sections are recomputed from their groups by the one money function (<see cref="PrebillLayers"/>), and the
/// Payor and Pre-bill totals change by difference. When the terms span Matters (§3.8.4) the act updates only the sections' own lines and
/// groups, marks them <c>spread_pending</c> and bumps the dirty generation; <see cref="PrebillRespread"/> re-spreads in the background.
/// Locks follow §3.8.8: its sections (3), a re-read of the header without a lock, its groups and lines (5), Payor totals (6), totals (8).
/// O(edited lines + the touched sections' groups); never reads another section or any line.
/// </summary>
internal sealed class PrebillRecompute(BillingDbContext db, IJobQueue jobs, BillingClock clock, PrebillRespreadKick kick)
{
    public const string NotInReview = "prebill-not-in-review";
    public const string TermsMissing = "prebill-terms-missing";

    /// <summary>
    /// The group key of a line on this Pre-bill: its Matter, billed-as, rate, invoice Category, currency, factor, month and, for Valor
    /// mínimo and Misto, the period it falls in (from the terms).
    /// </summary>
    public static PrebillGroupKey KeyOf(PrebillMathTerms terms, Guid matterId, Guid billedAs, decimal rate, Guid? invoiceCategoryId, string rateCurrency, decimal factor, DateOnly day) =>
        new(matterId, billedAs, rate, invoiceCategoryId, rateCurrency, factor, Months.Start(day), terms.Periods?.RoundingPeriodOf(day));

    /// <summary>
    /// Step 2 of an act (spec §3.8.2, §3.8.8), first in its transaction: locks its sections in position order (level 3), compares each
    /// <c>content_version</c> with what the client read (<c>stale</c>), and re-reads the header's state without locking it
    /// (<c>prebill-not-in-review</c>). Only then does the caller read its lines and entries and write them (levels 4, 5), and call
    /// <see cref="ApplyAsync"/> with what they were and are. Every line's section, before and after, must be among <paramref name="sections"/>.
    /// </summary>
    public async Task<RecomputeOutcome?> LockAsync(Guid prebillId, IReadOnlyList<SectionEdit> sections, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The recompute runs in the act's transaction.");
        }

        var positions = sections.Select(s => s.Position).Distinct().Order().ToList();
        await PrebillLocks.SectionsAsync(db, prebillId, positions, ct);
        var rows = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId && positions.Contains(s.Position)).OrderBy(s => s.Position).ToListAsync(ct);
        foreach (var sent in sections)
        {
            var row = rows.FirstOrDefault(r => r.Position == sent.Position) ?? throw new InvalidOperationException($"Section {sent.Position} isn't on Pre-bill {prebillId}.");
            if (row.ContentVersion != sent.ContentVersion)
            {
                return new RecomputeStale(row.Position, row.ContentVersion);
            }
        }

        // The header's state, re-read without a lock (READ COMMITTED): a state change that ends editing locks every section first, so
        // holding ours it is either committed (we see it and refuse) or waits for this act (§3.8.8).
        var header = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId)
            .Select(p => new LockedHeader(p.State, p.MathTerms, p.Number, p.FeesFrom, p.FeesTo, p.ArrangementId, p.Currency, p.Version, p.GeneratedAt)).FirstAsync(ct);
        Header = header;
        if (!PrebillStates.IsOpen(header.State))
        {
            return new RecomputeRefused(NotInReview);
        }

        if (header.MathTerms is null)
        {
            return new RecomputeRefused(TermsMissing);
        }

        // Check-only sections stay locked to the end of the transaction but take no part in the act's writes.
        var checkOnly = sections.Where(s => s.CheckOnly).Select(s => s.Position).Except(sections.Where(s => !s.CheckOnly).Select(s => s.Position)).ToHashSet();
        locked = (prebillId, [.. positions.Where(p => !checkOnly.Contains(p))], header.MathTerms);
        Sections = [.. rows.Where(r => !checkOnly.Contains(r.Position))];
        return null;
    }

    private (Guid PrebillId, List<int> Positions, string Terms)? locked;

    /// <summary>The header as <see cref="LockAsync"/> re-read it (without a lock), for the act's own checks and its event.</summary>
    public LockedHeader? Header { get; private set; }

    /// <summary>The sections <see cref="LockAsync"/> locked, as read under their locks (position order); empty before.</summary>
    public IReadOnlyList<PrebillMatter> Sections { get; private set; } = [];

    /// <summary>
    /// After <see cref="LockAsync"/>, for an act that changes what reviewers edit but no amount (a Narrative, Productive Time, a review
    /// state): bumps the locked sections' <c>content_version</c> only, and answers them and the totals as they are. No group, Payor or
    /// totals row is written. <paramref name="editedLines"/>: each section's change of edited lines (by position, ux-v2 §8), in the same
    /// statement.
    /// </summary>
    public async Task<RecomputeDone> TouchAsync(Guid prebillId, CancellationToken ct, IReadOnlyDictionary<int, int>? editedLines = null)
    {
        if (locked is not { } held || held.PrebillId != prebillId)
        {
            throw new InvalidOperationException("TouchAsync runs after LockAsync, in the same transaction.");
        }

        locked = null;
        var positions = held.Positions;
        var edited = EditedLinesAfter(editedLines);
        await db.PrebillMatters.Where(s => s.PrebillId == prebillId && positions.Contains(s.Position))
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.ContentVersion, s => s.ContentVersion + 1).SetProperty(s => s.EditedLines, edited), ct);
        var totals = await db.PrebillTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).FirstAsync(ct);
        return new RecomputeDone(
            [.. Sections.Select(r => new SectionAmounts(r.Position, r.MatterId, r.ContentVersion + 1, r.AmountsVersion, r.Lines, r.Minutes, r.FeesGross, r.Discounts, r.FeesNet, r.SpreadPending,
                r.EditedLines + (editedLines?.GetValueOrDefault(r.Position) ?? 0)))],
            new PrebillTotalsNow(totals.FeesGross, totals.Discounts, totals.FeesNet, totals.Total, totals.LineCount, totals.Minutes, totals.Recalculating), [], false);
    }

    /// <summary>
    /// Steps 4-6 and 8 of an act, after <see cref="LockAsync"/> and the caller's writes, in the same transaction: the act's line changes
    /// (each line's facts before and after; null before: added, null after: taken off) to the stored layers. The caller writes the event
    /// and the request's outcome (step 7). <paramref name="editedLines"/>: each section's change of edited lines (by position, ux-v2 §8),
    /// written by the statement that updates the section's row anyway.
    /// </summary>
    public async Task<RecomputeOutcome> ApplyAsync(
        Guid prebillId, IReadOnlyList<(GroupedLine? Before, GroupedLine? After)> lines, CancellationToken ct, IReadOnlyDictionary<int, int>? editedLines = null)
    {
        if (locked is not { } held || held.PrebillId != prebillId)
        {
            throw new InvalidOperationException("ApplyAsync runs after LockAsync, in the same transaction.");
        }

        locked = null;
        var positions = held.Positions;
        var rows = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId && positions.Contains(s.Position)).OrderBy(s => s.Position).ToListAsync(ct);
        var header = new { MathTerms = held.Terms };
        var terms = PrebillMathTerms.FromJson(header.MathTerms);
        var byMatter = rows.ToDictionary(r => r.MatterId);
        var deltas = PrebillGroups.Deltas(lines);
        if (deltas.Any(d => !byMatter.ContainsKey(d.Key.MatterId)))
        {
            throw new InvalidOperationException("An act changed a section it didn't lock.");
        }

        // 4. Level 5: the touched sections' groups (a few hundred at most), each changed by difference; the rows' amounts again.
        var groups = await db.PrebillGroups.Where(g => g.PrebillId == prebillId && positions.Contains(g.MatterPosition)).ToListAsync(ct);
        var before = groups.Select(g => g.AsStored()).ToList();
        var byKey = groups.ToDictionary(g => g.Key);
        var now = clock.Now;
        foreach (var delta in deltas)
        {
            if (byKey.TryGetValue(delta.Key, out var group))
            {
                group.Add(delta);
                if (group.Lines < 0)
                {
                    throw new InvalidOperationException("A group would have fewer than no lines: the act's 'before' doesn't match the stored lines.");
                }
            }
            else if (delta.Lines > 0)
            {
                group = PrebillGroup.Create(prebillId, byMatter[delta.Key.MatterId].Position, new StoredGroup(delta.Key, delta.Lines, delta.Minutes, delta.Value), 0m, now);
                byKey[delta.Key] = group;
                db.PrebillGroups.Add(group);
            }
            else
            {
                throw new InvalidOperationException("An act took a line off a group that isn't stored.");
            }
        }

        foreach (var empty in byKey.Values.Where(g => g.Lines == 0).ToList())
        {
            db.PrebillGroups.Remove(empty);
            byKey.Remove(empty.Key);
        }

        var after = byKey.Values.Select(g => g.AsStored()).ToList();
        var amounts = PrebillGroups.Amounts(after);
        foreach (var g in byKey.Values)
        {
            g.SetAmount(amounts[g.Key]);
        }

        var touched = rows.Select(r => r.MatterId).ToHashSet();
        var lineDelta = deltas.GroupBy(d => d.Key.MatterId).ToDictionary(g => g.Key, g => (Lines: g.Sum(d => d.Lines), Minutes: g.Sum(d => d.Minutes)));
        var spans = terms.SpansMatters;
        var result = new List<SectionAmounts>();
        var payorChanges = new List<PayorTotalChange>();
        var (dGross, dDiscounts, dNet) = (0m, 0m, 0m);
        if (spans)
        {
            // 5 (arrangement-level steps): the section's own lines, minutes and groups are current; its spread amounts wait.
            await db.SaveChangesAsync(ct);
            foreach (var row in rows)
            {
                var (dl, dm) = lineDelta.GetValueOrDefault(row.MatterId);
                var de = editedLines?.GetValueOrDefault(row.Position) ?? 0;
                await db.PrebillMatters.Where(s => s.Id == row.Id).ExecuteUpdateAsync(u => u
                    .SetProperty(s => s.Lines, s => s.Lines + dl)
                    .SetProperty(s => s.Minutes, s => s.Minutes + dm)
                    .SetProperty(s => s.EditedLines, s => s.EditedLines + de)
                    .SetProperty(s => s.SpreadPending, true)
                    .SetProperty(s => s.ContentVersion, s => s.ContentVersion + 1), ct);
                result.Add(new SectionAmounts(row.Position, row.MatterId, row.ContentVersion + 1, row.AmountsVersion, row.Lines + dl, row.Minutes + dm, row.FeesGross, row.Discounts, row.FeesNet, true, row.EditedLines + de));
            }
        }
        else
        {
            // 5-6. The touched sections from their groups alone (the terms don't span Matters), and their discount lines.
            var old = PrebillLayers.Compute(terms, before, touched).Math;
            var computed = PrebillLayers.Compute(terms, after, touched).Math;
            var labels = PrebillDiscountRows.Labels(terms);
            await db.PrebillDiscounts.Where(d => d.PrebillId == prebillId && touched.Contains(d.MatterId)).ExecuteDeleteAsync(ct);
            db.PrebillDiscounts.AddRange(computed.Discounts.Select(d => PrebillDiscount.Create(prebillId, PrebillDiscountRows.Draft(d, labels), now)));
            await db.SaveChangesAsync(ct);
            var counted = new HashSet<int>();
            foreach (var m in computed.Matters)
            {
                var row = byMatter[m.MatterId];
                var (dl, dm) = lineDelta.GetValueOrDefault(m.MatterId);
                var de = editedLines?.GetValueOrDefault(row.Position) ?? 0;
                counted.Add(row.Position);
                await db.PrebillMatters.Where(s => s.Id == row.Id).ExecuteUpdateAsync(u => u
                    .SetProperty(s => s.FeesGross, m.Gross)
                    .SetProperty(s => s.Discounts, m.Discounts)
                    .SetProperty(s => s.FeesNet, m.Net)
                    .SetProperty(s => s.Lines, s => s.Lines + dl)
                    .SetProperty(s => s.Minutes, s => s.Minutes + dm)
                    .SetProperty(s => s.EditedLines, s => s.EditedLines + de)
                    .SetProperty(s => s.ContentVersion, s => s.ContentVersion + 1)
                    .SetProperty(s => s.AmountsVersion, s => s.AmountsVersion + 1), ct);
                dGross += m.Gross - row.FeesGross;
                dDiscounts += m.Discounts - row.Discounts;
                dNet += m.Net - row.FeesNet;
                result.Add(new SectionAmounts(row.Position, m.MatterId, row.ContentVersion + 1, row.AmountsVersion + 1, row.Lines + dl, row.Minutes + dm, m.Gross, m.Discounts, m.Net, false, row.EditedLines + de));
            }

            // A locked section the layers left out (no amount of its changed) still counts its edited lines.
            var uncounted = rows.Where(r => !counted.Contains(r.Position) && (editedLines?.GetValueOrDefault(r.Position) ?? 0) != 0).ToList();
            if (uncounted.Count > 0)
            {
                var left = uncounted.Select(r => r.Position).ToList();
                var edited = EditedLinesAfter(editedLines);
                await db.PrebillMatters.Where(s => s.PrebillId == prebillId && left.Contains(s.Position))
                    .ExecuteUpdateAsync(u => u.SetProperty(s => s.EditedLines, edited).SetProperty(s => s.ContentVersion, s => s.ContentVersion + 1), ct);
                result.AddRange(uncounted.Select(r => new SectionAmounts(r.Position, r.MatterId, r.ContentVersion + 1, r.AmountsVersion, r.Lines, r.Minutes, r.FeesGross, r.Discounts, r.FeesNet, r.SpreadPending,
                    r.EditedLines + editedLines!.GetValueOrDefault(r.Position))));
            }

            // 8a. Level 6: each Payor's difference, in one statement (≤ 500 Payors, in position order).
            var differences = new List<(int Position, Guid PayorId, decimal Gross, decimal Discounts)>();
            var sums = new Dictionary<Guid, (decimal Gross, decimal Discounts)>();
            foreach (var part in computed.Payors)
            {
                var acc = sums.GetValueOrDefault(part.PayorId);
                sums[part.PayorId] = (acc.Gross + part.Gross, acc.Discounts + part.Discounts);
            }

            foreach (var part in old.Payors)
            {
                var acc = sums.GetValueOrDefault(part.PayorId);
                sums[part.PayorId] = (acc.Gross - part.Gross, acc.Discounts - part.Discounts);
            }

            for (var p = 0; p < terms.Payors.Count; p++)
            {
                var id = terms.Payors[p].PayorId;
                var (g, d) = sums.GetValueOrDefault(id);
                if (g != 0m || d != 0m)
                {
                    differences.Add((p + 1, id, g, d));
                }
            }

            if (differences.Count > 0)
            {
                await AddToPayorTotalsAsync(prebillId, differences, ct);
                var changed = differences.Select(x => x.Position).ToList();
                payorChanges.AddRange(await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == prebillId && changed.Contains(t.PayorPosition))
                    .OrderBy(t => t.PayorPosition).Select(t => new PayorTotalChange(t.PayorId, t.PayorPosition, t.Gross, t.Discounts, t.Net)).ToListAsync(ct));
            }
        }

        // 8b. Level 8, last: the totals row by difference in one statement; the dirty generation when a re-spread is needed.
        var (allLines, allMinutes) = (lineDelta.Values.Sum(x => x.Lines), lineDelta.Values.Sum(x => x.Minutes));
        var bump = spans ? 1L : 0L;
        await PrebillLocks.GuardAsync(() => db.PrebillTotals.Where(t => t.PrebillId == prebillId).ExecuteUpdateAsync(u => u
            .SetProperty(t => t.FeesGross, t => t.FeesGross + dGross)
            .SetProperty(t => t.Discounts, t => t.Discounts + dDiscounts)
            .SetProperty(t => t.FeesNet, t => t.FeesNet + dNet)
            .SetProperty(t => t.Total, t => t.Total + dNet)
            .SetProperty(t => t.LineCount, t => t.LineCount + allLines)
            .SetProperty(t => t.Minutes, t => t.Minutes + allMinutes)
            .SetProperty(t => t.RespreadGeneration, t => t.RespreadGeneration + bump), ct));
        var totals = await db.PrebillTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).FirstAsync(ct);

        // The first act that dirties a clean Pre-bill queues the job; a later one finds it queued or running, and it loops (§3.8.4).
        var respread = spans && totals.RespreadGeneration - 1 == totals.CleanGeneration;
        return new RecomputeDone(result, new PrebillTotalsNow(totals.FeesGross, totals.Discounts, totals.FeesNet, totals.Total, totals.LineCount, totals.Minutes, totals.Recalculating),
            payorChanges, respread, spans);
    }

    /// <summary>
    /// <c>edited_lines</c> plus each section's change, as one SQL expression (<c>CASE position WHEN … END</c>), so one statement updates
    /// every locked section whatever its own change.
    /// </summary>
    private static Expression<Func<PrebillMatter, int>> EditedLinesAfter(IReadOnlyDictionary<int, int>? changes)
    {
        var s = Expression.Parameter(typeof(PrebillMatter), "s");
        var current = Expression.Property(s, nameof(PrebillMatter.EditedLines));
        Expression change = Expression.Constant(0);
        foreach (var (position, by) in (changes ?? new Dictionary<int, int>()).Where(c => c.Value != 0).OrderBy(c => c.Key))
        {
            change = Expression.Condition(Expression.Equal(Expression.Property(s, nameof(PrebillMatter.Position)), Expression.Constant(position)), Expression.Constant(by), change);
        }

        return Expression.Lambda<Func<PrebillMatter, int>>(change is ConstantExpression ? current : Expression.Add(current, change), s);
    }

    /// <summary>After the act committed: queues the re-spread when it asked for one (never inside the act's transaction).</summary>
    public async Task AfterCommitAsync(Guid prebillId, RecomputeOutcome outcome, string requestedBy, CancellationToken ct)
    {
        if (outcome is RecomputeDone { RespreadNeeded: true })
        {
            await jobs.EnqueueAsync(PrebillRespread.Kind, prebillId, requestedBy, ct);
        }
        else if (outcome is RecomputeDone { Spanning: true })
        {
            // Already dirty before this act: its job is running, unless the chain stopped at its cap or failed; then a new one.
            await kick.KickAsync(prebillId, requestedBy, ct);
        }
    }

    /// <summary>
    /// <c>UPDATE prebill_payor_total SET gross = gross + CASE payor_position WHEN … END, …</c> for the Payors that changed: one statement,
    /// which takes their row locks by the (prebill_id, payor_position) index, in position order.
    /// </summary>
    private async Task AddToPayorTotalsAsync(Guid prebillId, IReadOnlyList<(int Position, Guid PayorId, decimal Gross, decimal Discounts)> differences, CancellationToken ct)
    {
        var oracle = db.IsOracle();
        string Name(string column) => oracle ? column.ToUpperInvariant() : column;
        var parameters = new List<object> { prebillId };
        string Case(string column, Func<(int Position, Guid PayorId, decimal Gross, decimal Discounts), decimal> value)
        {
            var sql = new StringBuilder();
            sql.Append(CultureInfo.InvariantCulture, $"{Name(column)} = {Name(column)} + CASE {Name("payor_position")}");
            foreach (var d in differences)
            {
                parameters.Add(value(d));
                sql.Append(CultureInfo.InvariantCulture, $" WHEN {d.Position} THEN {{{parameters.Count - 1}}}");
            }

            return sql.Append(" ELSE 0 END").ToString();
        }

        var set = string.Join(", ", Case("gross", d => d.Gross), Case("discounts", d => d.Discounts), Case("net", d => d.Gross - d.Discounts));
        var positions = string.Join(",", differences.Select(d => d.Position.ToString(CultureInfo.InvariantCulture)));
        var statement = $"UPDATE {Name("prebill_payor_total")} SET {set} WHERE {Name("prebill_id")} = {{0}} AND {Name("payor_position")} IN ({positions})";
        await PrebillLocks.GuardAsync(() => db.Database.ExecuteSqlRawAsync(statement, parameters, ct));
    }
}
