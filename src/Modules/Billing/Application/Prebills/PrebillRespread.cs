using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The background re-spread of a Pre-bill whose terms span its Matters (docs/specs/prebill-review.md §3.8.4; job <c>prebill-respread</c>,
/// subject the Pre-bill). Single-flight by generations, coalescing: it reads the dirty generation <i>g</i>, runs the money function over
/// the whole Pre-bill from its stored groups (never its lines), writes only the rows that changed (sections in position order, their
/// discount and arrangement-level lines, the Payor totals, the totals row), then in a final transaction re-reserves the cap and Minimum
/// Periods under the arrangement's lock and sets the clean generation to <i>g</i>; while edits moved the generation past <i>g</i>, it goes
/// again. It never takes the Pre-bill header (§3.8.8). Idempotent: running it twice, or after a crash, writes nothing new.
/// </summary>
internal sealed partial class PrebillRespread(PrebillLayerWriter writer, BillingClock clock, IJobQueue jobs, ILogger<PrebillRespread> logger) : IJobHandler
{
    /// <summary>Jobs in a row that may queue the next one while the Pre-bill stays dirty; then the nightly check takes over.</summary>
    public const int MaxRequeues = 10;

    public const string Kind = "prebill-respread";

    /// <summary>Passes before it gives up and leaves the rest to the next job or the nightly check (edits never stop for it).</summary>
    public const int MaxPasses = 50;

    string IJobHandler.Kind => Kind;

    public JobLimits Limits => new(4, TimeSpan.FromMinutes(5), Light: true);

    /// <summary>How long a job holds a Pre-bill before another may take it over (a worker that died).</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    public async Task RunAsync(JobRun run, CancellationToken ct)
    {
        // Single-flight per Pre-bill: a lease on its totals row. Another job finds it held and leaves; the holder releases it and looks
        // at the generation once more, so a change made between its last pass and the release always has a job.
        for (var round = 0; round < 3; round++)
        {
            var token = Guid.NewGuid();
            if (!await writer.TryLeaseAsync(run.SubjectId, token, clock.Now, Lease, ct))
            {
                return;
            }

            try
            {
                for (var pass = 0; pass < MaxPasses; pass++)
                {
                    // Renewed between passes; lost (another job took it over after it lapsed): stop, that job carries on.
                    if (!await writer.RenewLeaseAsync(run.SubjectId, token, clock.Now + Lease, ct)
                        || !await writer.RespreadOnceAsync(run.SubjectId, run.RequestedBy, clock.Now, ct))
                    {
                        break;
                    }
                }
            }
            finally
            {
                await writer.ReleaseLeaseAsync(run.SubjectId, token, CancellationToken.None);
            }

            if (!await writer.DirtyAsync(run.SubjectId, ct))
            {
                return;
            }
        }

        // Still dirty after every round (edits kept arriving, or passes kept finding a section moved): the next job carries on after a
        // short backoff (2 s, 4 s, … at most 60 s), so forwarding never waits for the nightly check (§3.8.4). At most MaxRequeues in a
        // row without reaching clean: then the chain stops, logged, and the nightly check queues it again.
        if (await writer.CountRequeueAsync(run.SubjectId, MaxRequeues, ct) is not { } requeues)
        {
            LogRequeueCap(run.SubjectId, MaxRequeues);
            return;
        }

        await jobs.EnqueueAsync(Kind, run.SubjectId, run.RequestedBy, TimeSpan.FromSeconds(Math.Min(60, 1 << Math.Min(requeues, 6))), ct);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Pre-bill {PrebillId}: still dirty after {Requeues} re-spread jobs in a row; left to the nightly check")]
    private partial void LogRequeueCap(Guid prebillId, int requeues);

    public Task EndedAsync(JobEnd end, CancellationToken ct) => Task.CompletedTask; // the generation stays dirty: the nightly check queues it again
}

/// <summary>
/// Starts a re-spread chain again when the Pre-bill is behind and no job is queued or running for it: one that stopped at its cap
/// (<see cref="PrebillRespread.MaxRequeues"/>), or whose last job failed. Called when an edit leaves a spanning Pre-bill dirty and when
/// an act is refused with <c>recalculating</c>, so "recalculando" never stays until the nightly check (§3.8.4).
/// </summary>
internal sealed class PrebillRespreadKick(BillingDbContext db, IJobQueue jobs)
{
    public async Task<bool> KickAsync(Guid prebillId, string requestedBy, CancellationToken ct)
    {
        if (await jobs.ActiveForSubjectAsync(PrebillRespread.Kind, prebillId, ct))
        {
            return false; // that job carries on (a second one would only find the lease held)
        }

        await db.PrebillTotals.Where(t => t.PrebillId == prebillId && t.RespreadRequeues > 0).ExecuteUpdateAsync(u => u.SetProperty(t => t.RespreadRequeues, 0), ct);
        await jobs.EnqueueAsync(PrebillRespread.Kind, prebillId, requestedBy, ct);
        return true;
    }
}

/// <summary>What a pass found against the stored layers; empty when they already equal a full run.</summary>
/// <param name="Retry">The pass found a section or the generation changed after it read them: nothing written, go again.</param>
/// <param name="Dirty">After the pass, the generation is still ahead of the one it computed: go again.</param>
internal sealed record LayerDrift(IReadOnlyList<int> Sections, int PayorTotals, bool Totals, bool CapOrPeriods, bool Retry = false, bool Dirty = false)
{
    public bool Any => Sections.Count > 0 || PayorTotals > 0 || Totals || CapOrPeriods;
}

/// <summary>
/// Writes the whole-Pre-bill result of the money function over the stored layers (spec §3.8.4 steps 2-4), for the re-spread job and the
/// nightly check's repair. Memory: every group (≈ 25,000 × ≈ 200 B), every section (≤ 500) with its discount and arrangement-level lines,
/// and ≤ 500 Payor totals: about 10 MB at the target, never a line.
/// </summary>
internal sealed class PrebillLayerWriter(BillingDbContext db)
{
    /// <summary>Tests only: runs after a pass computed, before its fenced transaction (an edit landing in that gap).</summary>
    internal static Func<Guid, Task>? BeforeFenceForTests { get; set; }

    /// <summary>Tests only: a pass found a section or the generation moved and wrote nothing.</summary>
    internal static Action<Guid>? RetriedForTests { get; set; }

    private static readonly PrebillLineKind[] ArrangementKinds =
        [PrebillLineKind.MinimumAdjustment, PrebillLineKind.ExcessAllowance, .. PrebillCapLines.Kinds];

    /// <summary>
    /// One pass: true when the generation moved during it (go again). With <paramref name="write"/> false it only measures the drift
    /// (the nightly check), through the same comparison.
    /// </summary>
    public async Task<bool> RespreadOnceAsync(Guid prebillId, string user, DateTimeOffset now, CancellationToken ct)
    {
        var totals = await db.PrebillTotals.AsNoTracking().FirstOrDefaultAsync(t => t.PrebillId == prebillId, ct);
        if (totals is null)
        {
            return false;
        }

        var generation = totals.RespreadGeneration;
        var pending = await db.PrebillMatters.AnyAsync(s => s.PrebillId == prebillId && s.SpreadPending, ct);
        if (generation == totals.CleanGeneration && !pending)
        {
            return false;
        }

        var header = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => new { p.State, p.MathTerms, p.ArrangementId }).FirstAsync(ct);
        if (PrebillStates.IsOpen(header.State) && header.MathTerms is not null)
        {
            var result = await WriteAsync(prebillId, header.ArrangementId, PrebillMathTerms.FromJson(header.MathTerms), true, user, now, ct, generation);
            return result.Retry || result.Dirty;
        }

        // Left review (canceled): nothing to spread. Its sections' marks go (level 3) and the generation is clean (level 8), so nothing
        // counts it dirty again and no job queues another.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await PrebillLocks.LockTimeoutAsync(db, ct);
        await PrebillLocks.GuardAsync(() => db.PrebillMatters.Where(s => s.PrebillId == prebillId && s.SpreadPending)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.SpreadPending, false), ct));
        await PrebillLocks.GuardAsync(() => db.PrebillTotals.Where(t => t.PrebillId == prebillId && t.CleanGeneration < generation)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.CleanGeneration, generation).SetProperty(t => t.RespreadRequeues, 0), ct));
        await transaction.CommitAsync(ct);
        return false;
    }

    /// <summary>
    /// Takes the Pre-bill's re-spread lease with <paramref name="token"/> when nobody holds it (or a holder's lapsed); false when another
    /// job holds it.
    /// </summary>
    public async Task<bool> TryLeaseAsync(Guid prebillId, Guid token, DateTimeOffset now, TimeSpan lease, CancellationToken ct)
    {
        var until = now + lease;
        return await db.PrebillTotals.Where(t => t.PrebillId == prebillId && (t.RespreadLeaseUntil == null || t.RespreadLeaseUntil < now))
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.RespreadLeaseUntil, until).SetProperty(t => t.RespreadLeaseToken, token), ct) == 1;
    }

    /// <summary>Extends the lease this <paramref name="token"/> holds; false when it no longer holds it.</summary>
    public async Task<bool> RenewLeaseAsync(Guid prebillId, Guid token, DateTimeOffset until, CancellationToken ct) =>
        await db.PrebillTotals.Where(t => t.PrebillId == prebillId && t.RespreadLeaseToken == token)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.RespreadLeaseUntil, until), ct) == 1;

    /// <summary>Gives the lease back, only when this <paramref name="token"/> still holds it.</summary>
    public Task ReleaseLeaseAsync(Guid prebillId, Guid token, CancellationToken ct) =>
        db.PrebillTotals.Where(t => t.PrebillId == prebillId && t.RespreadLeaseToken == token)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.RespreadLeaseUntil, (DateTimeOffset?)null).SetProperty(t => t.RespreadLeaseToken, (Guid?)null), ct);

    /// <summary>Whether a re-spread is still owed: the Pre-bill is in review and its generation is ahead, or a section waits for its spread amounts.</summary>
    public Task<bool> DirtyAsync(Guid prebillId, CancellationToken ct) =>
        db.Prebills.Where(p => p.Id == prebillId && p.State == PrebillState.InReview)
            .Select(p => db.PrebillTotals.Any(t => t.PrebillId == p.Id && t.RespreadGeneration != t.CleanGeneration)
                || db.PrebillMatters.Any(s => s.PrebillId == p.Id && s.SpreadPending))
            .FirstOrDefaultAsync(ct); // one statement; a Pre-bill out of review is never dirty

    /// <summary>
    /// Counts one more job queued in a row for this Pre-bill: the new count, or null when <paramref name="max"/> is reached (the
    /// chain stops).
    /// </summary>
    public async Task<int?> CountRequeueAsync(Guid prebillId, int max, CancellationToken ct)
    {
        if (await db.PrebillTotals.Where(t => t.PrebillId == prebillId && t.RespreadRequeues < max)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.RespreadRequeues, t => t.RespreadRequeues + 1), ct) == 0)
        {
            return null;
        }

        return await db.PrebillTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).Select(t => t.RespreadRequeues).FirstAsync(ct);
    }

    /// <summary>
    /// Computes the whole Pre-bill from its groups and, with <paramref name="write"/>, writes what differs from the stored layers. Returns
    /// what differed. Sections, their lines, Payor totals and totals in one transaction (levels 3, 5, 6, 8); the cap and periods in a
    /// second (levels 1, 7).
    /// </summary>
    /// <param name="generation">The dirty generation this pass computes (the job): written as clean in the final transaction, and checked
    /// again under the section locks.</param>
    public async Task<LayerDrift> WriteAsync(
        Guid prebillId, Guid arrangementId, PrebillMathTerms terms, bool write, string user, DateTimeOffset now, CancellationToken ct, long? generation = null)
    {
        // 2. Read the groups (projection, no tracking) and run the money function over the whole Pre-bill in memory.
        var groups = await db.PrebillGroups.AsNoTracking().Where(g => g.PrebillId == prebillId)
            .Select(g => new { g.MatterId, g.BilledAsId, g.Rate, g.InvoiceCategoryId, g.RateCurrency, g.Factor, g.Month, g.RoundingPeriod, g.Lines, g.Minutes, g.ValueSum })
            .ToListAsync(ct);
        var stored = groups.Select(g => new StoredGroup(new PrebillGroupKey(g.MatterId, g.BilledAsId, g.Rate, g.InvoiceCategoryId, g.RateCurrency, g.Factor, g.Month, g.RoundingPeriod), g.Lines, g.Minutes, g.ValueSum)).ToList();
        groups.Clear();
        var layers = PrebillLayers.Compute(terms, stored);
        var math = layers.Math;
        var feesTo = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => p.FeesTo).FirstAsync(ct);

        // What is stored: sections, discount lines, arrangement-level lines, Payor totals.
        var sections = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).OrderBy(s => s.Position).ToListAsync(ct);
        // The check (no write) compares every discount row too; the job doesn't read them: a section's lines follow from its amounts
        // (gross, discounts, the cap and period lines), and a changed section has its lines rewritten whole.
        var discounts = write
            ? Enumerable.Empty<PrebillDiscount>().ToLookup(d => d.MatterId)
            : (await db.PrebillDiscounts.AsNoTracking().Where(d => d.PrebillId == prebillId).ToListAsync(ct)).ToLookup(d => d.MatterId);
        var lines = (await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && ArrangementKinds.Contains(l.Kind))
            .Select(l => new StoredArrangementLine(l.Id, l.Kind, l.SourceId, l.MatterId, l.Day, l.Value, l.Instalment) { Ordinal = l.LineOrdinal }).ToListAsync(ct)).ToLookup(l => l.MatterId);
        var payorTotals = await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).OrderBy(t => t.PayorPosition).ToListAsync(ct);

        // What the result says.
        var labels = PrebillDiscountRows.Labels(terms);
        var wantedDiscounts = math.Discounts.Select(d => PrebillDiscountRows.Draft(d, labels)).ToLookup(d => d.MatterId);
        var wantedLines = WantedArrangementLines(terms, layers, feesTo, lines).ToLookup(l => l.MatterId);
        var amounts = math.Matters.ToDictionary(m => m.MatterId);
        var changed = new List<PrebillMatter>();
        foreach (var s in sections)
        {
            var m = amounts.GetValueOrDefault(s.MatterId);
            var gross = m?.Gross ?? 0m;
            var disc = m?.Discounts ?? 0m;
            if (s.SpreadPending || s.FeesGross != gross || s.Discounts != disc || s.FeesNet != gross - disc
                || (!write && !SameDiscounts(discounts[s.MatterId], wantedDiscounts[s.MatterId]))
                || !SameLines(lines[s.MatterId], wantedLines[s.MatterId]))
            {
                changed.Add(s);
            }
        }

        // Each Payor's sums in one pass over the Payor × Matter parts (250,000 at 500 × 500), never one pass per Payor.
        var sums = new Dictionary<Guid, (decimal Gross, decimal Discounts)>(terms.Payors.Count);
        foreach (var part in math.Payors)
        {
            var acc = sums.GetValueOrDefault(part.PayorId);
            sums[part.PayorId] = (acc.Gross + part.Gross, acc.Discounts + part.Discounts);
        }

        var storedPayors = payorTotals.ToDictionary(t => t.PayorPosition);
        var wantedPayors = terms.Payors.Select((p, n) => (Position: n + 1, sums.GetValueOrDefault(p.PayorId).Gross, sums.GetValueOrDefault(p.PayorId).Discounts)).ToList();
        var payorsChanged = wantedPayors.Where(w => storedPayors.GetValueOrDefault(w.Position) is not { } t || t.Gross != w.Gross || t.Discounts != w.Discounts || t.Net != w.Gross - w.Discounts).ToList();
        var storedTotals = await db.PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebillId, ct);
        var totalsChanged = storedTotals.FeesGross != math.Totals.Gross || storedTotals.Discounts != math.Totals.Discounts || storedTotals.FeesNet != math.Totals.Net;
        var capMoves = await CapMovesAsync(prebillId, terms, math, ct);
        var periodsChanged = await PeriodsChangedAsync(prebillId, layers, ct);
        var drift = new LayerDrift([.. changed.Select(s => s.Position)], payorsChanged.Count, totalsChanged, capMoves.Count > 0 || periodsChanged.Count > 0);
        if (!write)
        {
            return drift;
        }

        if (BeforeFenceForTests is { } beforeFence)
        {
            await beforeFence(prebillId);
        }

        // 3. One fenced transaction, in the global lock order (§3.8.8): the arrangement (1, when the terms have a cap or periods), every
        //    section in position order (3); nothing written unless every section and the generation are as this pass read them (an
        //    edit since then bumped its section's content version or the generation: go again). Then the changed sections and their
        //    lines (5), the Payor totals that changed (6), the Cap Ledger read again and what it must move (7), the periods, and the
        //    totals row with the clean generation last (8). So no cap reservation is ever booked from amounts an edit has moved.
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var capped = terms.Cap is not null || terms.Periods is not null;
            if (capped)
            {
                await PrebillLocks.ArrangementAsync(db, arrangementId, ct);
            }

            await PrebillLocks.SectionsAsync(db, prebillId, sections.Select(s => s.Position), ct);
            var current = await db.PrebillMatters.AsNoTracking().Where(x => x.PrebillId == prebillId).Select(x => new { x.Position, x.ContentVersion }).ToListAsync(ct);
            var read = sections.ToDictionary(x => x.Position, x => x.ContentVersion);
            var moved = current.Count != read.Count || current.Any(x => !read.TryGetValue(x.Position, out var v) || v != x.ContentVersion)
                || (generation is { } expected && await db.PrebillTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).Select(t => t.RespreadGeneration).FirstAsync(ct) != expected);
            if (moved)
            {
                await transaction.RollbackAsync(ct);
                RetriedForTests?.Invoke(prebillId);
                return drift with { Retry = true };
            }

            var addedLines = 0;
            if (drift.Sections.Count > 0 || drift.PayorTotals > 0)
            {
                var matterIds = changed.Select(s => s.MatterId).ToList();
                var positions = sections.ToDictionary(s => s.MatterId, s => s.Position);
                var lineCounts = new Dictionary<Guid, int>();
                foreach (var chunk in matterIds.Chunk(500))
                {
                    var ids = chunk.ToList();
                    await db.PrebillDiscounts.Where(d => d.PrebillId == prebillId && ids.Contains(d.MatterId)).ExecuteDeleteAsync(ct);
                }

                foreach (var s in changed)
                {
                    db.PrebillDiscounts.AddRange(wantedDiscounts[s.MatterId].Select(d => PrebillDiscount.Create(prebillId, d, now)));
                    var have = lines[s.MatterId].ToList();
                    var want = wantedLines[s.MatterId].ToList();
                    var goneLines = have.Where(h => !want.Any(w => w.Kind == h.Kind && w.SourceId == h.SourceId)).ToList();
                    var gone = goneLines.Select(h => h.Id).ToList();
                    if (gone.Count > 0)
                    {
                        await db.PrebillLines.Where(l => gone.Contains(l.Id)).ExecuteDeleteAsync(ct);
                        // The section's lines stay numbered 1..n with no gap: the grid places line #N, a page and "Ir para a linha" by it
                        // (prebill-review-ux-v2 §11). Only the lines after the first removed one move, under the section lock held above.
                        await LineOrdinals.CloseGapsAsync(db, prebillId, positions[s.MatterId], goneLines.Min(h => h.Ordinal), ct);
                    }

                    int? nextOrdinal = null;
                    foreach (var w in want)
                    {
                        if (have.FirstOrDefault(h => h.Kind == w.Kind && h.SourceId == w.SourceId) is { } h)
                        {
                            if (h.Value != w.Value || h.Instalment != w.Instalment || h.Day != w.Day)
                            {
                                await db.PrebillLines.Where(l => l.Id == h.Id).ExecuteUpdateAsync(u => u
                                    .SetProperty(l => l.Value, w.Value).SetProperty(l => l.Instalment, w.Instalment).SetProperty(l => l.Day, w.Day), ct);
                            }
                        }
                        else
                        {
                            // A new arrangement-level line goes after the section's last (its line ordinal is unique in the section).
                            var position = positions[s.MatterId];
                            nextOrdinal ??= (await db.PrebillLines.Where(l => l.PrebillId == prebillId && l.MatterPosition == position)
                                .MaxAsync(l => (int?)l.LineOrdinal, ct) ?? 0) + 1;
                            db.PrebillLines.Add(PrebillLine.Create(prebillId, position, nextOrdinal.Value, new PrebillDraftLine(w.Kind, w.SourceId, w.MatterId, w.Day, w.Value, Instalment: w.Instalment), now));
                            nextOrdinal++;
                        }
                    }

                    lineCounts[s.MatterId] = want.Count(w => !have.Any(h => h.Kind == w.Kind && h.SourceId == w.SourceId)) - gone.Count;
                }

                // Sections and Payor totals through the change tracker: EF batches the UPDATEs (a few round trips for 500 rows).
                var changedIds = changed.Select(x => x.Id).ToList();
                foreach (var row in await db.PrebillMatters.Where(x => x.PrebillId == prebillId && changedIds.Contains(x.Id)).ToListAsync(ct))
                {
                    var m = amounts.GetValueOrDefault(row.MatterId);
                    row.Respread(m?.Gross ?? 0m, m?.Discounts ?? 0m, lineCounts[row.MatterId]);
                }

                var positionsChanged = payorsChanged.Select(p => p.Position).ToList();
                var wanted = payorsChanged.ToDictionary(p => p.Position);
                foreach (var row in await db.PrebillPayorTotals.Where(t => t.PrebillId == prebillId && positionsChanged.Contains(t.PayorPosition)).ToListAsync(ct))
                {
                    row.Set(wanted[row.PayorPosition].Gross, wanted[row.PayorPosition].Discounts);
                }

                await PrebillLocks.GuardAsync(async () => await db.SaveChangesAsync(ct));
                db.ChangeTracker.Clear();

                addedLines = lineCounts.Values.Sum();
            }

            // Canceled meanwhile: its cancellation gave the cap back under the arrangement's lock; nothing to re-reserve.
            if (capped && await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => p.State).FirstAsync(ct) is PrebillState.InReview or PrebillState.Reviewed or PrebillState.ReviewedWithRestrictions)
            {
                var moves = await CapMovesAsync(prebillId, terms, math, ct);
                await CapLedgerWrites.ApplyAsync(db, arrangementId, [.. moves.Select(m => CapLedgerEntry.Create(arrangementId, prebillId, m.Kind, m.Amount, m.Currency, user, now))], ct);
                foreach (var (id, billed) in await PeriodsChangedAsync(prebillId, layers, ct))
                {
                    var period = await db.BillingPeriods.FirstAsync(p => p.Id == id, ct);
                    period.PutOnPrebill(prebillId, billed, now);
                }

                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }

            var g = generation ?? long.MinValue;
            await PrebillLocks.GuardAsync(() => db.PrebillTotals.Where(t => t.PrebillId == prebillId).ExecuteUpdateAsync(u => u
                .SetProperty(t => t.FeesGross, math.Totals.Gross)
                .SetProperty(t => t.Discounts, math.Totals.Discounts)
                .SetProperty(t => t.FeesNet, math.Totals.Net)
                .SetProperty(t => t.Total, t => math.Totals.Net + t.Expenses)
                .SetProperty(t => t.LineCount, t => t.LineCount + addedLines)
                .SetProperty(t => t.CleanGeneration, t => t.CleanGeneration < g ? g : t.CleanGeneration)
                .SetProperty(t => t.RespreadRequeues, t => generation == null ? t.RespreadRequeues : 0), ct));
            var dirty = generation is not null
                && await db.PrebillTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).Select(t => t.RespreadGeneration).FirstAsync(ct) > g;
            await transaction.CommitAsync(ct);
            db.ChangeTracker.Clear();
            return drift with { Dirty = dirty };
        }
    }

    /// <summary>
    /// The arrangement-level lines the result asks for: each period's adjustment per Matter (its source from the period and the Matter,
    /// as emission makes it), and each cap line per kind and Matter (the stored line's source kept, a new one for a new Matter).
    /// </summary>
    private static List<StoredArrangementLine> WantedArrangementLines(PrebillMathTerms terms, LayersResult layers, DateOnly feesTo, ILookup<Guid, StoredArrangementLine> stored)
    {
        var wanted = new List<StoredArrangementLine>();
        if (terms.Periods is { } periods)
        {
            var kind = periods.Mixed ? PrebillLineKind.ExcessAllowance : PrebillLineKind.MinimumAdjustment;
            foreach (var outcome in layers.Periods)
            {
                var details = PeriodAdjustments.Details(periods, outcome);
                for (var n = 0; n < outcome.Parts.Count; n++)
                {
                    var (matterId, amount) = outcome.Parts[n];
                    wanted.Add(new StoredArrangementLine(Guid.Empty, kind, EmissionGenerator.LineSource(outcome.Period.Id, matterId), matterId, outcome.Period.To, amount, details[n]));
                }
            }
        }

        if (layers.Math.Cap is { } capped && terms.Cap is { } cap)
        {
            var detail = PrebillCapLines.Detail(capped, cap, terms.CapOverall);
            foreach (var line in capped.Lines)
            {
                var kind = PrebillCapLines.Kind(line.Kind);
                var source = stored[line.MatterId].FirstOrDefault(l => l.Kind == kind)?.SourceId ?? EmissionGenerator.LineSource(Guid.CreateVersion7(), line.MatterId);
                wanted.Add(new StoredArrangementLine(Guid.Empty, kind, source, line.MatterId, feesTo, line.Amount, detail));
            }
        }

        return wanted;
    }

    /// <summary>What the Cap Ledger must move for this Pre-bill to hold what the result reserves, carries and draws (delta rows).</summary>
    private async Task<List<PrebillDraftCapMove>> CapMovesAsync(Guid prebillId, PrebillMathTerms terms, PrebillMathResult math, CancellationToken ct)
    {
        if (terms.Cap is null || math.Cap is not { } capped)
        {
            return [];
        }

        var moved = await db.CapLedger.AsNoTracking().Where(e => e.PrebillId == prebillId).Select(e => new { e.Kind, e.Amount, e.Currency }).ToListAsync(ct);
        var currency = moved.Select(m => m.Currency).FirstOrDefault();
        if (currency is null)
        {
            return []; // emission moved nothing (a cap in another currency never gets here); nothing to re-reserve against
        }

        var reserved = moved.Where(m => m.Kind is CapLedgerKind.Reserve or CapLedgerKind.Release).Sum(m => m.Amount);
        var carried = moved.Where(m => m.Kind == CapLedgerKind.Carry).Sum(m => m.Amount);
        var drawn = moved.Where(m => m.Kind == CapLedgerKind.Draw).Sum(m => m.Amount);
        var moves = new List<PrebillDraftCapMove>();
        // In the cap's currency: converted back from the Pre-bill's when the caps were converted (billing-methods-m3b.md §3.4).
        var (reserve, carry, draw) = terms.CapMoves(capped);
        if (reserve - reserved is var r && r != 0m)
        {
            moves.Add(new(r > 0m ? CapLedgerKind.Reserve : CapLedgerKind.Release, r, currency));
        }

        if (carry - carried is var c && c != 0m)
        {
            moves.Add(new(CapLedgerKind.Carry, c, currency));
        }

        if (-draw - drawn is var d && d != 0m)
        {
            moves.Add(new(CapLedgerKind.Draw, d, currency));
        }

        return moves;
    }

    /// <summary>The Minimum or Excess Periods on this Pre-bill whose billed amount the result changes.</summary>
    private async Task<List<(Guid Id, decimal Billed)>> PeriodsChangedAsync(Guid prebillId, LayersResult layers, CancellationToken ct)
    {
        var billed = layers.Periods.Where(o => !o.Period.Late).ToDictionary(o => o.Period.Id, o => o.Computed.Billed);
        if (billed.Count == 0)
        {
            return [];
        }

        var ids = billed.Keys.ToList();
        var rows = await db.BillingPeriods.AsNoTracking().Where(p => ids.Contains(p.Id) && p.PrebillId == prebillId).Select(p => new { p.Id, p.BilledAmount }).ToListAsync(ct);
        return [.. rows.Where(r => r.BilledAmount != billed[r.Id]).Select(r => (r.Id, billed[r.Id]))];
    }

    private static bool SameDiscounts(IEnumerable<PrebillDiscount> stored, IEnumerable<PrebillDraftDiscount> wanted)
    {
        // Decimals compare by value (2.50 == 2.5), so a stored row equals the computed one whatever its scale.
        var a = stored.Select(d => (d.PayorId, d.Source, d.SourceId, d.Percent, d.Base, d.Amount, d.Position, d.Month)).ToList();
        var b = wanted.Select(d => (d.PayorId, d.Source, d.SourceId, d.Percent, d.Base, d.Amount, d.Position, d.Month)).ToList();
        if (a.Count != b.Count)
        {
            return false;
        }

        var left = a.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        foreach (var x in b)
        {
            if (!left.TryGetValue(x, out var n) || n == 0)
            {
                return false;
            }

            left[x] = n - 1;
        }

        return true;
    }

    private static bool SameLines(IEnumerable<StoredArrangementLine> stored, IEnumerable<StoredArrangementLine> wanted)
    {
        var a = stored.Select(l => (l.Kind, l.SourceId, l.Value, l.Day, l.Instalment)).OrderBy(x => x.Kind).ThenBy(x => x.SourceId).ToList();
        var b = wanted.Select(l => (l.Kind, l.SourceId, l.Value, l.Day, l.Instalment)).OrderBy(x => x.Kind).ThenBy(x => x.SourceId).ToList();
        return a.Count == b.Count && a.Zip(b).All(p => p.First.Kind == p.Second.Kind && p.First.SourceId == p.Second.SourceId && p.First.Value == p.Second.Value
            && p.First.Day == p.Second.Day && p.First.Instalment == p.Second.Instalment);
    }
}

/// <summary>An arrangement-level line (period adjustment, cap) as stored or wanted.</summary>
internal sealed record StoredArrangementLine(Guid Id, PrebillLineKind Kind, Guid SourceId, Guid MatterId, DateOnly Day, decimal Value, string? Instalment)
{
    /// <summary>The stored line's place in its section (0 for a wanted line, not stored yet).</summary>
    public int Ordinal { get; init; }
}
