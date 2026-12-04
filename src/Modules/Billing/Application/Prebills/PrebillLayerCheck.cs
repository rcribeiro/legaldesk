using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The nightly layer check (docs/specs/prebill-review.md §3.8.4 "Correctness rule"): once a Tenant day, for every Pre-bill in review it
/// compares the stored groups with its lines, and the stored sections, discount and arrangement-level lines, Payor totals and totals with
/// a full run of the money function over the groups. It should never find any drift; when it does, it logs an error (the Operations
/// alert) and repairs: groups rebuilt from the lines, then the re-spread queued, which rewrites what differs. It also queues the
/// re-spread of a Pre-bill whose dirty generation has no job (a worker died between the commit and the queue), sets again a section's
/// edited-line count that differs from its lines (prebill-review-ux-v2 §8), rebuilds per-Professional totals that differ from the lines
/// (ux-v2 §3.1), backfills the groups of
/// Pre-bills generated before they were kept, and purges the review requests older than 7 days (§3.8.3).
/// Memory: one Pre-bill at a time; its lines are streamed into their groups (≈ 25,000 at the target), never held.
/// </summary>
internal sealed partial class PrebillLayerCheck(
    BillingDbContext db, PrebillLayerWriter writer, IJobQueue jobs, BillingClock clock, ILogger<PrebillLayerCheck> logger) : IPeriodicJob
{
    public const string RequestedBy = "system:prebill-layer-check";

    public string Name => "prebill-layer-check";

    public TimeSpan Interval => TimeSpan.FromMinutes(30);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            if (await db.NextAsync($"prebill-layer-check:{clock.Today:yyyy-MM-dd}", cancellationToken) != 1)
            {
                return; // already run today (rolled back on dispose)
            }

            await transaction.CommitAsync(cancellationToken);
        }

        await RunNowAsync(cancellationToken);
    }

    /// <summary>The check itself, whatever the day (tests call it). Returns the Pre-bills it found drift on.</summary>
    public async Task<IReadOnlyList<Guid>> RunNowAsync(CancellationToken ct)
    {
        var cutoff = clock.Now - PrebillReviewRequest.Kept;
        while (true)
        {
            // By id, 500 at a time (a DELETE with ORDER BY … FETCH isn't portable to Oracle through EF).
            var old = await db.PrebillReviewRequests.Where(r => r.CreatedAt < cutoff).OrderBy(r => r.CreatedAt).Select(r => r.Id).Take(500).ToListAsync(ct);
            if (old.Count == 0)
            {
                break;
            }

            await db.PrebillReviewRequests.Where(r => old.Contains(r.Id)).ExecuteDeleteAsync(ct);
        }

        var drifted = new List<Guid>();
        Guid? after = null;
        while (true)
        {
            var page = await db.Prebills.AsNoTracking().Where(p => PrebillStates.Open.Contains(p.State) && (after == null || p.Id.CompareTo(after.Value) > 0))
                .OrderBy(p => p.Id).Select(p => new { p.Id, p.ArrangementId, p.MathTerms }).Take(100).ToListAsync(ct);
            if (page.Count == 0)
            {
                break;
            }

            foreach (var prebill in page)
            {
                if (await CheckAsync(prebill.Id, prebill.ArrangementId, prebill.MathTerms, ct))
                {
                    drifted.Add(prebill.Id);
                }
            }

            after = page[^1].Id;
        }

        return drifted;
    }

    private async Task<bool> CheckAsync(Guid prebillId, Guid arrangementId, string? mathTerms, CancellationToken ct)
    {
        var editedDrift = await CheckEditedLinesAsync(prebillId, ct);
        editedDrift |= await CheckProfessionalTotalsAsync(prebillId, ct);
        var terms = mathTerms is null ? null : PrebillMathTerms.FromJson(mathTerms);
        var fromLines = await GroupsFromLinesAsync(prebillId, terms, ct);
        var stored = await db.PrebillGroups.AsNoTracking().Where(g => g.PrebillId == prebillId)
            .Select(g => new { g.MatterId, g.BilledAsId, g.Rate, g.InvoiceCategoryId, g.RateCurrency, g.Factor, g.Month, g.RoundingPeriod, g.Lines, g.Minutes, g.ValueSum })
            .ToListAsync(ct);
        var storedByKey = stored.ToDictionary(
            g => new PrebillGroupKey(g.MatterId, g.BilledAsId, g.Rate, g.InvoiceCategoryId, g.RateCurrency, g.Factor, g.Month, g.RoundingPeriod), g => (g.Lines, g.Minutes, g.ValueSum));
        var groupsDrift = storedByKey.Count != fromLines.Count
            || fromLines.Any(g => !storedByKey.TryGetValue(g.Key, out var s) || s != (g.Lines, g.Minutes, g.ValueSum));
        if (groupsDrift)
        {
            // Rebuilt under every section's lock (position order, §3.8.8), from the lines read again inside that transaction: an edit
            // either committed before (its lines are read) or waits for the rebuild.
            var rebuilt = await RebuildGroupsAsync(prebillId, terms, ct);
            if (rebuilt && (terms is not null || stored.Count > 0))
            {
                LogGroupsDrift(prebillId, stored.Count, fromLines.Count);
            }

            groupsDrift = rebuilt;
        }

        if (terms is null)
        {
            return editedDrift || (groupsDrift && stored.Count > 0); // generated before the terms were kept: groups only (backfill), never recomputed
        }

        var drift = await writer.WriteAsync(prebillId, arrangementId, terms, write: false, RequestedBy, clock.Now, ct);
        var totals = await db.PrebillTotals.AsNoTracking().FirstOrDefaultAsync(t => t.PrebillId == prebillId, ct);
        var behind = totals is not null && totals.RespreadGeneration != totals.CleanGeneration;
        var amountsDrift = drift.Any && !behind;
        if (amountsDrift)
        {
            LogAmountsDrift(prebillId, drift.Sections.Count, drift.PayorTotals, drift.Totals, drift.CapOrPeriods);
        }

        if (groupsDrift || amountsDrift)
        {
            // Repair through the re-spread: the drifted sections marked (so it rewrites them whole, discount rows included) and the
            // dirty generation, under their locks and the totals row's, then the job.
            await using (var transaction = await db.Database.BeginTransactionAsync(ct))
            {
                await PrebillLocks.SectionsAsync(db, prebillId, drift.Sections, ct);
                var positions = drift.Sections.ToList();
                if (positions.Count > 0)
                {
                    await db.PrebillMatters.Where(x => x.PrebillId == prebillId && positions.Contains(x.Position))
                        .ExecuteUpdateAsync(u => u.SetProperty(x => x.SpreadPending, true), ct);
                }

                await db.PrebillTotals.Where(t => t.PrebillId == prebillId).ExecuteUpdateAsync(u => u.SetProperty(t => t.RespreadGeneration, t => t.RespreadGeneration + 1), ct);
                await transaction.CommitAsync(ct);
            }

            await jobs.EnqueueAsync(PrebillRespread.Kind, prebillId, RequestedBy, ct);
            return true;
        }

        if (behind)
        {
            // A dirty generation left without its job (or a chain that stopped at its cap): a new chain.
            await db.PrebillTotals.Where(t => t.PrebillId == prebillId && t.RespreadRequeues > 0).ExecuteUpdateAsync(u => u.SetProperty(t => t.RespreadRequeues, 0), ct);
            await jobs.EnqueueAsync(PrebillRespread.Kind, prebillId, RequestedBy, ct);
        }

        return editedDrift;
    }

    /// <summary>
    /// Each section's <c>edited_lines</c> against a count of its edited lines (ux-v2 §8): one grouped count, and when a section differs,
    /// the counts set again under the drifted sections' locks (position order, ADR-0057) from a count read inside that transaction, so an
    /// edit either committed before or waits. True when it repaired.
    /// </summary>
    private async Task<bool> CheckEditedLinesAsync(Guid prebillId, CancellationToken ct)
    {
        var drifted = await EditedLinesDriftAsync(prebillId, ct);
        if (drifted.Count == 0)
        {
            return false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await PrebillLocks.SectionsAsync(db, prebillId, drifted.Keys, ct);
        var again = await EditedLinesDriftAsync(prebillId, ct);
        foreach (var (position, count) in again)
        {
            await db.PrebillMatters.Where(m => m.PrebillId == prebillId && m.Position == position).ExecuteUpdateAsync(u => u.SetProperty(m => m.EditedLines, count), ct);
        }

        await transaction.CommitAsync(ct);
        if (again.Count > 0)
        {
            LogEditedLinesDrift(prebillId, again.Count);
        }

        return again.Count > 0;
    }

    /// <summary>
    /// The per-Professional totals (ux-v2 §3.1) against an aggregate of the lines: when they differ, rebuilt from the lines under every
    /// section's lock (position order), compared again inside that transaction so an edit either committed before or waits. True when it
    /// repaired.
    /// </summary>
    private async Task<bool> CheckProfessionalTotalsAsync(Guid prebillId, CancellationToken ct)
    {
        if (Same(await ProfessionalTotalWrites.FromLinesAsync(db, prebillId, ct), await ProfessionalTotalWrites.StoredAsync(db, prebillId, ct)))
        {
            return false;
        }

        var positions = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).Select(s => s.Position).ToListAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await PrebillLocks.SectionsAsync(db, prebillId, positions, ct);
        var fromLines = await ProfessionalTotalWrites.FromLinesAsync(db, prebillId, ct);
        var stored = await ProfessionalTotalWrites.StoredAsync(db, prebillId, ct);
        if (Same(fromLines, stored))
        {
            return false; // an edit settled it between the first read and the lock
        }

        await ProfessionalTotalWrites.RebuildAsync(db, prebillId, ct);
        await transaction.CommitAsync(ct);
        LogProfessionalTotalsDrift(prebillId, stored.Count, fromLines.Count);
        return true;

        static bool Same<TKey, TValue>(Dictionary<TKey, TValue> a, Dictionary<TKey, TValue> b)
            where TKey : notnull => a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var y) && EqualityComparer<TValue>.Default.Equals(x.Value, y));
    }

    /// <summary>The sections whose stored <c>edited_lines</c> differs from their edited lines, with the right count.</summary>
    private async Task<Dictionary<int, int>> EditedLinesDriftAsync(Guid prebillId, CancellationToken ct)
    {
        var counted = await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && l.Edited).GroupBy(l => l.MatterPosition)
            .Select(g => new { Position = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Position, x => x.Count, ct);
        var stored = await db.PrebillMatters.AsNoTracking().Where(m => m.PrebillId == prebillId).Select(m => new { m.Position, m.EditedLines }).ToListAsync(ct);
        return stored.Where(m => m.EditedLines != counted.GetValueOrDefault(m.Position))
            .ToDictionary(m => m.Position, m => counted.GetValueOrDefault(m.Position));
    }

    /// <summary>The groups of the Pre-bill's time lines, streamed in section order (the lines are never held).</summary>
    private async Task<List<StoredGroup>> GroupsFromLinesAsync(Guid prebillId, PrebillMathTerms? terms, CancellationToken ct)
    {
        var lines = db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && l.Kind == PrebillLineKind.Time && l.State == PrebillLineState.Billable)
            .OrderBy(l => l.MatterPosition).ThenBy(l => l.Day).ThenBy(l => l.Id)
            .Select(l => new { l.MatterId, l.BilledAsId, l.Rate, l.InvoiceCategoryId, l.RateCurrency, l.Factor, l.Day, l.Minutes, l.Value })
            .AsAsyncEnumerable();
        var sums = new Dictionary<PrebillGroupKey, (int Lines, int Minutes, decimal Value)>();
        var currency = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => p.Currency).FirstAsync(ct);
        await foreach (var l in lines.WithCancellation(ct))
        {
            var key = new PrebillGroupKey(l.MatterId, l.BilledAsId ?? Guid.Empty, l.Rate ?? 0m, l.InvoiceCategoryId, l.RateCurrency ?? currency, l.Factor, Months.Start(l.Day),
                terms?.Periods?.RoundingPeriodOf(l.Day));
            var acc = sums.GetValueOrDefault(key);
            sums[key] = (acc.Lines + 1, acc.Minutes + (l.Minutes ?? 0), acc.Value + l.Value);
        }

        return [.. sums.Select(s => new StoredGroup(s.Key, s.Value.Lines, s.Value.Minutes, s.Value.Value))];
    }

    /// <summary>
    /// Replaces the Pre-bill's groups with those of its lines when they differ, every section locked first; true when it did.
    /// </summary>
    private async Task<bool> RebuildGroupsAsync(Guid prebillId, PrebillMathTerms? terms, CancellationToken ct)
    {
        var sections = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).ToDictionaryAsync(s => s.MatterId, s => s.Position, ct);
        var now = clock.Now;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await PrebillLocks.SectionsAsync(db, prebillId, sections.Values, ct);
        var groups = await GroupsFromLinesAsync(prebillId, terms, ct);
        var stored = await db.PrebillGroups.AsNoTracking().Where(g => g.PrebillId == prebillId)
            .Select(g => new { g.MatterId, g.BilledAsId, g.Rate, g.InvoiceCategoryId, g.RateCurrency, g.Factor, g.Month, g.RoundingPeriod, g.Lines, g.Minutes, g.ValueSum })
            .ToListAsync(ct);
        var storedByKey = stored.ToDictionary(
            g => new PrebillGroupKey(g.MatterId, g.BilledAsId, g.Rate, g.InvoiceCategoryId, g.RateCurrency, g.Factor, g.Month, g.RoundingPeriod), g => (g.Lines, g.Minutes, g.ValueSum));
        if (storedByKey.Count == groups.Count && groups.All(g => storedByKey.TryGetValue(g.Key, out var x) && x == (g.Lines, g.Minutes, g.ValueSum)))
        {
            return false; // an edit settled it between the first read and the lock
        }

        var amounts = PrebillGroups.Amounts(groups);
        await db.PrebillGroups.Where(g => g.PrebillId == prebillId).ExecuteDeleteAsync(ct);
        foreach (var chunk in groups.Chunk(1000))
        {
            db.PrebillGroups.AddRange(chunk.Select(g => PrebillGroup.Create(prebillId, sections[g.Key.MatterId], g, amounts[g.Key], now)));
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        // The new groups and a dirty generation commit together, so no re-spread ever marks clean amounts computed from the old groups.
        await db.PrebillTotals.Where(t => t.PrebillId == prebillId).ExecuteUpdateAsync(u => u.SetProperty(t => t.RespreadGeneration, t => t.RespreadGeneration + 1), ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Pre-bill {PrebillId}: stored rounding groups differ from its lines ({Stored} stored, {FromLines} from the lines); rebuilt")]
    private partial void LogGroupsDrift(Guid prebillId, int stored, int fromLines);

    [LoggerMessage(Level = LogLevel.Error, Message = "Pre-bill {PrebillId}: stored amounts differ from a full recompute ({Sections} sections, {Payors} Payor totals, totals {Totals}, cap or periods {Cap}); re-spread queued")]
    private partial void LogAmountsDrift(Guid prebillId, int sections, int payors, bool totals, bool cap);

    [LoggerMessage(Level = LogLevel.Error, Message = "Pre-bill {PrebillId}: stored per-Professional totals differ from its lines ({Stored} stored, {FromLines} from the lines); rebuilt")]
    private partial void LogProfessionalTotalsDrift(Guid prebillId, int stored, int fromLines);

    [LoggerMessage(Level = LogLevel.Error, Message = "Pre-bill {PrebillId}: stored edited-line counts differ from its lines ({Sections} sections); set again")]
    private partial void LogEditedLinesDrift(Guid prebillId, int sections);
}
