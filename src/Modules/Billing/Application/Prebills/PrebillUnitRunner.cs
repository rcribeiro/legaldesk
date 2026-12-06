using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Runs one Pre-bill Batch unit in the worker (job kind <c>prebill-unit</c>; ADR-0047 §3-5, docs/specs/prebill-emission.md §3.4
/// step 9, §3.10). In one transaction: the generator's decision, the Pre-bill with its sections, lines, discounts, Payor amounts and
/// "generated" event, the items' link, the Billing Issues raised or resolved, the unit's outcome and the release of the arrangement's
/// claim. A Billing Issue is an outcome; any exception (a concurrent edit of an item, a lost connection) rolls everything back and
/// the queue retries the unit (3 runs, then <see cref="PrebillUnitOutcome.Failed"/>). A unit that committed is never run again: its
/// outcome is final and the Pre-bill's <c>batch_unit_id</c> is unique.
/// </summary>
internal sealed class PrebillUnitRunner(
    BillingDbContext db, IPrebillGenerator generator, IPrebillItems items, BillingClock clock, PrebillBatchProgress progress, PrebillValuesChanged valuesChanged,
    EmissionOptions options, PrebillReviewerFlows reviewerFlows) : IJobHandler
{
    public const string Kind = "prebill-unit";

    /// <summary>The worker runs this many units of a Tenant at once (ADR-0047 §8: <c>billing.prebillBatchParallelism</c>, default 4).</summary>
    public const int Parallelism = 4;

    /// <summary>Tests only: runs after a Pre-bill is written and checked, before its unit commits (a revaluation racing the commit).</summary>
    internal static Func<Task>? BeforeCommitForTests { get; set; }

    /// <summary>Lines written per statement batch (spec §4).</summary>
    public const int LineBatch = 500;

    /// <summary>The longest one statement of a unit may run (the job itself times out after 10 minutes).</summary>
    public static readonly TimeSpan StatementTimeout = TimeSpan.FromMinutes(5);

    /// <summary>Rounding groups written per statement batch (≈ 25,000 at the target, prebill-review §4).</summary>
    public const int GroupBatch = 1000;

    string IJobHandler.Kind => Kind;

    public JobLimits Limits => new(Parallelism, TimeSpan.FromMinutes(10));

    public async Task RunAsync(JobRun run, CancellationToken ct)
    {
        var unit = await db.PrebillBatchUnits.FirstOrDefaultAsync(u => u.Id == run.SubjectId, ct);
        if (unit is null || unit.Ended)
        {
            return;
        }

        var batch = await db.PrebillBatches.AsNoTracking().FirstAsync(b => b.Id == unit.BatchId, ct);
        if (batch.State == PrebillBatchState.Canceled)
        {
            unit.End(PrebillUnitOutcome.Canceled, clock.Now);
            await ReleaseClaimAsync(unit, ct);
            await db.SaveChangesAsync(ct);
            await progress.FinishIfDoneAsync(batch.Id, ct);
            return;
        }

        // Work that may wait runs before the transaction, holding no lock (the valuation drain, ADR-0041 §6).
        // Only what the drain and an early Billing Issue need (its id, Client and Coverage), in one query: the whole arrangement is read
        // once, under its lock, inside the transaction (prebill-review §4: one read per unit).
        var planned = await db.Arrangements.AsNoTracking().IgnoreAutoIncludes().Include(a => a.Coverage).AsSingleQuery().FirstAsync(a => a.Id == unit.ArrangementId, ct);
        var prepared = await generator.PrepareAsync(batch, planned, PrebillRouting.Ranges(planned.Coverage, ItemKind.Fees, batch.FeesFrom, batch.FeesTo), ct);

        // The drain shares this scope's context and clears it after each batch it values: read the unit again, as it is now.
        db.ChangeTracker.Clear();
        unit = await db.PrebillBatchUnits.FirstAsync(u => u.Id == run.SubjectId, ct);
        if (unit.Ended)
        {
            return;
        }

        if (prepared is PrebillIssuesFound { Issues.Count: > 0 } early)
        {
            // valuation-pending: linked to this batch, arrangement and period like every emission Issue.
            var raised = await RaiseIssuesAsync(planned, batch, early.Issues, clock.Now, ct);
            unit.End(PrebillUnitOutcome.BillingIssues, clock.Now, issues: raised, note: string.Join(", ", early.Issues.Select(i => i.Code).Distinct()));
            await ReleaseClaimAsync(unit, ct);
            await db.SaveChangesAsync(ct);
            await progress.FinishIfDoneAsync(batch.Id, ct);
            return;
        }

        unit.Start(clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The batch was canceled (or another worker took the unit) after it was read: whoever changed it decided its outcome.
            return;
        }

        // Set-based statements over the whole unit (1,000,000 lines at the target: the lines' INSERT … SELECT, the link) take longer than
        // a request's 30 s; the job's own timeout bounds the unit (prebill-review §4 "Time and timeouts").
        db.Database.SetCommandTimeout(StatementTimeout);
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            // The arrangement's row, locked until the commit: a revaluation of its Matters (ValuationWriter) takes the same row before
            // saving, so it either finishes before this unit reads the valuations or flags this Pre-bill once it is committed. The row
            // always exists (a claim row is inserted by the batch, possibly after a writer looked for it).
            await db.Arrangements.Where(a => a.Id == unit.ArrangementId).ExecuteUpdateAsync(u => u.SetProperty(a => a.UpdatedAt, a => a.UpdatedAt), ct);
            var arrangement = await db.Arrangements.Include(a => a.Coverage).AsSplitQuery().FirstAsync(a => a.Id == unit.ArrangementId, ct);
            var feeType = arrangement.FeeTypeId is { } typeId ? await db.FeeTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == typeId, ct) : null;
            var ranges = PrebillRouting.Ranges(arrangement.Coverage, ItemKind.Fees, batch.FeesFrom, batch.FeesTo);
            var input = new PrebillUnitInput(batch, unit, arrangement, feeType, ranges, transaction.GetDbTransaction());
            var result = await generator.GenerateAsync(input, ct);
            var now = clock.Now;
            Guid? written = null;
            switch (result)
            {
                case PrebillGenerated generated when Reconciliation.Check(generated.Draft) is { } broken:
                    // Never a Pre-bill whose amounts don't add up: a Billing Issue on its first Matter, nothing written.
                    var matter = generated.Draft.Sections.OrderBy(x => x.Position).Select(x => x.MatterId).FirstOrDefault(ranges.FirstOrDefault()?.MatterId ?? Guid.Empty);
                    await RaiseIssuesAsync(arrangement, batch, [new EmissionIssue(BillingIssue.NotReconciled, matter, batch.FeesTo, generated.Draft.Lines.Count + (generated.Draft.Staged?.Count ?? 0), broken)], now, ct);
                    unit.End(PrebillUnitOutcome.BillingIssues, now, issues: 1, note: BillingIssue.NotReconciled);
                    break;
                case PrebillGenerated generated:
                    var (prebill, withoutReviewer) = await WriteAsync(batch, unit, arrangement, generated.Draft, transaction, now, ct);
                    await valuesChanged.AtCommitAsync(prebill, ct);
                    if (BeforeCommitForTests is { } hook)
                    {
                        await hook();
                    }

                    await ResolveIssuesAsync(arrangement.Id, batch, now, ct);
                    unit.End(PrebillUnitOutcome.Generated, now, prebill.Id, sectionsWithoutReviewer: withoutReviewer);
                    written = prebill.Id;
                    break;
                case PrebillIssuesFound { Issues.Count: 0 }:
                    throw new JobFailedException("generator-empty-issues", "The generator answered Billing Issues without any.");
                case PrebillIssuesFound found:
                    var raised = await RaiseIssuesAsync(arrangement, batch, found.Issues, now, ct);
                    unit.End(PrebillUnitOutcome.BillingIssues, now, issues: raised, note: string.Join(", ", found.Issues.Select(i => i.Code).Distinct()));
                    break;
                case PrebillNothingToBill nothing:
                    await ResolveIssuesAsync(arrangement.Id, batch, now, ct);
                    unit.End(PrebillUnitOutcome.NothingToBill, now, note: nothing.Note);
                    break;
                default:
                    throw new InvalidOperationException($"Unknown unit result {result.GetType().Name}.");
            }

            if (options.BeforeCommit is { } probe)
            {
                await db.SaveChangesAsync(ct);
                await probe(db, result, written, ct);
            }

            await ReleaseClaimAsync(unit, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        await progress.FinishIfDoneAsync(batch.Id, ct);
    }

    public async Task EndedAsync(JobEnd end, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var unit = await db.PrebillBatchUnits.FirstOrDefaultAsync(u => u.Id == end.SubjectId, ct);
        if (unit is null || unit.Ended)
        {
            return;
        }

        var (outcome, code) = end.Outcome switch
        {
            JobOutcome.Canceled => (PrebillUnitOutcome.Canceled, (string?)null),
            JobOutcome.TimedOut => (PrebillUnitOutcome.Failed, "timeout"),
            _ => (PrebillUnitOutcome.Failed, end.ErrorCode),
        };
        unit.End(outcome, clock.Now, errorCode: code);
        await ReleaseClaimAsync(unit, ct);
        await db.SaveChangesAsync(ct);
        await progress.FinishIfDoneAsync(unit.BatchId, ct);
    }

    /// <summary>
    /// The Pre-bill and its rows (spec §3.4 step 9). The items are linked first (each one locked and version-checked); the number is
    /// taken last, so the counter's row lock is held only while the rows are written.
    /// </summary>
    private async Task<(Prebill Prebill, int SectionsWithoutReviewer)> WriteAsync(
        PrebillBatch batch, PrebillBatchUnit unit, BillingArrangement arrangement, PrebillDraft draft, IDbContextTransaction transaction, DateTimeOffset now, CancellationToken ct)
    {
        await items.LinkAsync(draft.TimeEntries, transaction.GetDbTransaction(), ct);

        // Its Fixed-fee Instalments: each must still be pending and as the generator read it (same version: not taken by another
        // Pre-bill, its value and approval unchanged), and approved when the arrangement requires it; else the unit retries.
        var read = (draft.Instalments ?? []).ToDictionary(i => i.Id, i => i.Version);
        var instalmentIds = draft.Lines.Where(l => l.Kind == PrebillLineKind.Instalment).Select(l => l.SourceId).ToList();
        foreach (var chunk in instalmentIds.Chunk(500))
        {
            var ids = chunk.ToList();
            var instalments = await db.Instalments.Where(i => ids.Contains(i.Id)).ToListAsync(ct);
            bool Current(FixedFeeInstalment i) => i.Status == InstalmentStatus.Pending && (draft.Instalments is null || (read.TryGetValue(i.Id, out var v) && v == i.Version))
                && (i.Approved || !arrangement.InstalmentsNeedApproval);
            if (instalments.Count != ids.Count || !instalments.All(Current))
            {
                throw new PrebillItemsChangedException(ids.Count, instalments.Count(Current));
            }

            foreach (var instalment in instalments)
            {
                instalment.MarkOnPrebill(batch.RequestedBy, now, draft.CorrectedInstalments?.GetValueOrDefault(instalment.Id) is { } c && c > 0m ? c : null);
            }
        }
        var number = await db.NextAsync(PrebillService.NumberKey, ct);
        var prebill = Prebill.Generate(
            number, arrangement.Id, arrangement.ClientId, batch.FeesFrom, batch.FeesTo, batch.ItemKinds, draft.Currency, draft.BillingAttorneyId,
            draft.BillingOfficeId, draft.Snapshot, draft.EngineVersion, batch.Id, unit.Id, batch.RequestedBy, now, draft.Terms?.ToJson());
        var positions = draft.Sections.ToDictionary(s => s.MatterId, s => s.Position);
        var perMatter = draft.Lines.GroupBy(l => l.MatterId).ToDictionary(g => g.Key, g => (Lines: g.Count(), Minutes: g.Sum(l => l.Minutes ?? 0)));
        foreach (var (matterId, fromStage) in draft.Staged?.PerMatter ?? new Dictionary<Guid, (int Lines, int Minutes, decimal Value)>())
        {
            var own = perMatter.GetValueOrDefault(matterId);
            perMatter[matterId] = (own.Lines + fromStage.Lines, own.Minutes + fromStage.Minutes);
        }

        var sections = draft.Sections.Select(s =>
        {
            var own = perMatter.GetValueOrDefault(s.MatterId);
            return PrebillMatter.Create(prebill.Id, s.MatterId, s.Position, s.FeesGross, s.Discounts, s.Expenses, own.Lines, own.Minutes, now);
        }).ToList();
        prebill.Totals(sections, perMatter.Values.Sum(m => m.Lines), perMatter.Values.Sum(m => m.Minutes));
        // Who reviews each section (prebill-review §3.2.1, ADR-0060): the first source that gives someone who may review, copied.
        var withoutReviewer = await reviewerFlows.AssignAsync(prebill.Id, arrangement.Id, arrangement.ClientId, sections, clock.Today, ct);
        db.Prebills.Add(prebill);
        db.PrebillMatters.AddRange(sections);
        // Discount lines: the first batch with the header, the rest in batches below (25,000 at the target, with Payors' own discounts).
        db.PrebillDiscounts.AddRange(draft.Discounts.Take(GroupBatch).Select(d => PrebillDiscount.Create(prebill.Id, d, now)));
        // One row per Payor with its sums (prebill-review §3.1). Payor × Matter amounts are not stored while the Pre-bill is in review:
        // pages compute them on read with the same split (§3.8.9); the Draft Invoice and Invoice materialise them at issue (M5).
        db.PrebillPayorTotals.AddRange(PrebillPayorTotal.Of(prebill.Id, draft.PayorAmounts, PrebillSnapshot.Payors(draft.Snapshot), now, draft.PayorCurrencies));
        // The Exchange Rates it used, frozen (billing-methods-m3b.md §3.4): a handful of rows, with the header.
        db.PrebillExchangeRates.AddRange(draft.ExchangeRates.Select(r => PrebillExchangeRate.Create(prebill.Id, r, now)));
        db.PrebillTotals.Add(PrebillTotalsRow.Of(prebill));
        // The first batch of rounding groups goes with the header (most Pre-bills have a handful); the rest below, in batches.
        var firstGroups = (draft.Groups ?? []).Take(GroupBatch).ToList();
        var firstAmounts = PrebillGroups.Amounts(draft.Groups ?? []);
        db.PrebillGroups.AddRange(firstGroups.Select(g => PrebillGroup.Create(prebill.Id, positions[g.Key.MatterId], g, firstAmounts[g.Key], now)));

        // Its Minimum Periods (billing-methods-m3.md §3.6) go on the Pre-bill: a reopened one must still be open, a new one is unique
        // per arrangement, kind and first month (another unit writing it first fails this one, which retries).
        var periods = draft.Periods ?? [];
        var reopened = periods.Where(p => p.Exists).Select(p => p.Id).ToList();
        var periodRows = reopened.Count == 0 ? new List<BillingPeriod>() : await db.BillingPeriods.Where(p => reopened.Contains(p.Id)).ToListAsync(ct);
        if (periodRows.Count != reopened.Count || periodRows.Any(r => r.State != BillingPeriodState.Open))
        {
            throw new PrebillItemsChangedException(reopened.Count, periodRows.Count(r => r.State == BillingPeriodState.Open));
        }

        foreach (var period in periods)
        {
            var periodRow = periodRows.FirstOrDefault(r => r.Id == period.Id);
            if (periodRow is null)
            {
                periodRow = BillingPeriod.Create(arrangement.Id, period.Kind, period.From, period.To, now, period.Id);
                db.BillingPeriods.Add(periodRow);
            }

            periodRow.PutOnPrebill(prebill.Id, period.Billed, now);
        }

        // What it moves of the arrangement's caps (billing-methods-m3.md §3.4-3.6): Cap Ledger rows and the running sums, under the
        // arrangement's row lock this unit holds since it read them, so two units never consume the same remaining.
        await CapLedgerWrites.ApplyAsync(db, arrangement.Id,
            [.. (draft.CapMoves ?? []).Select(m => CapLedgerEntry.Create(arrangement.Id, prebill.Id, m.Kind, m.Amount, m.Currency, batch.RequestedBy, now))], ct);

        await db.SaveChangesAsync(ct);

        // Its rounding groups (prebill-review §3.1): the review's recompute runs the money function on them, never on the lines. In
        // batches, each detached once written, so the change tracker never holds more than one batch (≈ 25,000 at the target).
        var groups = draft.Groups ?? [];
        var amounts = firstAmounts;
        foreach (var chunk in draft.Discounts.Skip(GroupBatch).Chunk(GroupBatch))
        {
            var rows = chunk.Select(d => PrebillDiscount.Create(prebill.Id, d, now)).ToList();
            db.PrebillDiscounts.AddRange(rows);
            await db.SaveChangesAsync(ct);
            foreach (var row in rows)
            {
                db.Entry(row).State = EntityState.Detached;
            }
        }

        foreach (var chunk in groups.Skip(GroupBatch).Chunk(GroupBatch))
        {
            var rows = chunk.Select(g => PrebillGroup.Create(prebill.Id, positions[g.Key.MatterId], g, amounts[g.Key], now)).ToList();
            db.PrebillGroups.AddRange(rows);
            await db.SaveChangesAsync(ct);
            foreach (var row in rows)
            {
                db.Entry(row).State = EntityState.Detached;
            }
        }

        // Each line's place in its section's default order (#249's line ordinal): the database numbers every section once its lines
        // are in, by one ORDER BY on both paths and providers (ItemStage.LineOrder: day, then the item's id as canonical text). The
        // draft's lines go in with temporary negative numbers, so none is in use when they are numbered.
        var mixed = draft.Lines.Select(l => positions[l.MatterId]).Distinct().ToList();
        // Lines 500 at a time, each batch detached once written: the change tracker never holds more than 500 lines (spec §4: a unit
        // stays within its memory budget however large the Pre-bill).
        var written = 0;
        foreach (var chunk in draft.Lines.Chunk(LineBatch))
        {
            var rows = chunk.Select((l, i) => PrebillLine.Create(prebill.Id, positions[l.MatterId], -(written + i + 1), l, now)).ToList();
            written += chunk.Length;
            db.PrebillLines.AddRange(rows);
            await db.SaveChangesAsync(ct);
            foreach (var row in rows)
            {
                db.Entry(row).State = EntityState.Detached;
            }
        }

        // The staged time lines in one INSERT … SELECT from the Item Stage, then the staged entries linked at the versions staged
        // (prebill-review §4 steps 4 and 6): no line enters memory, ≈ 30 statements per unit whatever its size.
        if (draft.Staged is { } staged)
        {
            var inserted = await StagedLines.InsertAsync(db, prebill.Id, staged.Kind, mixed, ct, staged.Factors);
            if (inserted != staged.Count)
            {
                throw new InvalidOperationException($"{staged.Count} entries staged, {inserted} lines inserted: a staged entry without its section.");
            }
        }

        await StagedLines.NumberAsync(db, prebill.Id, mixed, ct);
        // The per-Professional totals from the lines just written (ux-v2 §3.1): one statement, no line in memory.
        await ProfessionalTotalWrites.InsertAsync(db, prebill.Id, ct);
        if (draft.Staged is { } linked)
        {
            await items.LinkStagedAsync(linked.Count, transaction.GetDbTransaction(), ct);
        }

        var detail = JsonSerializer.Serialize(new { batch = batch.Number, matters = sections.Count, lines = prebill.LineCount, minutes = prebill.Minutes });
        db.PrebillEvents.Add(PrebillEvent.Record(prebill.Id, PrebillEventKind.Generated, batch.RequestedBy, now, prebill.Version, detail: detail));
        return (prebill, withoutReviewer);
    }

    /// <summary>
    /// One Billing Issue per cause (billing-arrangements §13): a new one, or the existing one met again (an attempt more; reopened when
    /// it had been resolved or dismissed). Identified as every issue by code, Matter, Item Kind and month.
    /// </summary>
    private async Task<int> RaiseIssuesAsync(BillingArrangement arrangement, PrebillBatch batch, IReadOnlyList<EmissionIssue> found, DateTimeOffset now, CancellationToken ct)
    {
        var today = clock.Today;
        var matterIds = found.Select(i => i.MatterId).Distinct().ToList();
        var codes = found.Select(i => i.Code).Distinct().ToList();
        var existing = new List<BillingIssue>();
        foreach (var chunk in matterIds.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            var ids = chunk.ToList();
            existing.AddRange(await db.Issues.Where(i => ids.Contains(i.MatterId) && codes.Contains(i.Code) && i.ItemKind == ItemKind.Fees).ToListAsync(ct));
        }

        foreach (var cause in found.GroupBy(i => (i.Code, i.MatterId, Month: Months.Start(i.Month))))
        {
            var items = cause.Sum(i => i.Items);
            var detail = cause.Select(i => i.Detail).LastOrDefault(d => d is not null);
            var issue = existing.FirstOrDefault(i => i.Code == cause.Key.Code && i.MatterId == cause.Key.MatterId && i.Month == cause.Key.Month);
            if (issue is null)
            {
                issue = BillingIssue.RaiseForEmission(cause.Key.Code, arrangement.Id, arrangement.ClientId, cause.Key.MatterId, ItemKind.Fees, cause.Key.Month, batch.Id, items, detail, batch.RequestedBy, now, today);
                db.Issues.Add(issue);
                db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Raised, batch.RequestedBy, now, items: items));
            }
            else if (issue.MetAgain(arrangement.Id, batch.Id, items, detail, now))
            {
                db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Recurred, batch.RequestedBy, now, items: items));
            }
        }

        return found.Select(i => (i.Code, i.MatterId, Months.Start(i.Month))).Distinct().Count();
    }

    /// <summary>
    /// The arrangement's open emission Issues of the batch's period are resolved when a unit generates its Pre-bill or finds nothing
    /// left (billing-arrangements §13 lifecycle).
    /// </summary>
    private async Task ResolveIssuesAsync(Guid arrangementId, PrebillBatch batch, DateTimeOffset now, CancellationToken ct)
    {
        // Only the months this unit billed: an Issue of another month is another period's cause.
        var from = batch.FeesFrom is { } f ? Months.Start(f) : DateOnly.MinValue;
        var to = Months.Start(batch.FeesTo);
        var open = await db.Issues
            .Where(i => i.ArrangementId == arrangementId && i.State == BillingIssueState.Open && i.Code != BillingIssue.NotCovered && i.Code != BillingIssue.ArrangementRepaired
                && i.Code != CapLedgerCheck.Mismatch
                && i.ItemKind == ItemKind.Fees && i.Month >= from && i.Month <= to) // milestone 2 bills fees only
            .ToListAsync(ct);
        foreach (var issue in open)
        {
            issue.Resolve(batch.RequestedBy, now);
            db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Resolved, batch.RequestedBy, now, reason: string.Create(CultureInfo.InvariantCulture, $"batch {batch.Number}")));
        }
    }

    private Task ReleaseClaimAsync(PrebillBatchUnit unit, CancellationToken ct) =>
        db.PrebillArrangementClaims.Where(c => c.ArrangementId == unit.ArrangementId && c.UnitId == unit.Id).ExecuteDeleteAsync(ct);
}
