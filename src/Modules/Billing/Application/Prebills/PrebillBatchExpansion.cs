using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Expands a Pre-bill Batch into its units in the worker (job kind <c>prebill-batch</c>; ADR-0047 §3, §6, §8): the arrangements its
/// criterion matches at that moment, 500 per transaction, each claimed for the batch or "skipped: in another batch" when another
/// running batch holds it, weighted by the billable items counted now; then one <c>prebill-unit</c> job per queued unit, largest
/// first. It can run again from the start (a worker died): units already made are kept, and only units without a job are queued.
/// </summary>
internal sealed class PrebillBatchExpansion(
    BillingDbContext db, IUnbilledWork unbilled, IJobQueue queue, BillingClock clock, PrebillBatchProgress progress) : IJobHandler
{
    public const string Kind = "prebill-batch";
    public const int Chunk = 500;

    string IJobHandler.Kind => Kind;

    public JobLimits Limits => new(2, TimeSpan.FromMinutes(30));

    public async Task RunAsync(JobRun run, CancellationToken ct)
    {
        var batch = await db.PrebillBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == run.SubjectId, ct);
        if (batch is null || batch.State is PrebillBatchState.Finished or PrebillBatchState.Canceled)
        {
            return;
        }

        if (batch.State == PrebillBatchState.Expanding)
        {
            await ExpandAsync(batch, ct);
        }

        await EnqueueAsync(batch, ct);
        await progress.FinishIfDoneAsync(batch.Id, ct);
    }

    public async Task EndedAsync(JobEnd end, CancellationToken ct)
    {
        // Expansion failed for good: the batch ends with the units it has (each one still runs or has run); none are added.
        db.ChangeTracker.Clear();
        var batch = await db.PrebillBatches.FirstOrDefaultAsync(b => b.Id == end.SubjectId, ct);
        if (batch is { State: PrebillBatchState.Expanding })
        {
            batch.Expanded(clock.Now);
            await db.SaveChangesAsync(ct);
            await progress.FinishIfDoneAsync(batch.Id, ct);
        }
    }

    private async Task ExpandAsync(PrebillBatch batch, CancellationToken ct)
    {
        var candidates = Candidates(batch);
        var done = await db.PrebillBatchUnits.AsNoTracking().Where(u => u.BatchId == batch.Id).Select(u => u.ArrangementId).ToListAsync(ct);
        var known = done.ToHashSet();
        var methods = await db.FeeTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Method, ct);
        var all = await candidates.OrderBy(a => a.Id).Select(a => new Candidate(a.Id, a.ClientId, a.FeeTypeId, a.CarriedBalance)).ToListAsync(ct);
        foreach (var chunk in all.Where(a => !known.Contains(a.Id)).Chunk(Chunk))
        {
            if (await db.PrebillBatches.AnyAsync(b => b.Id == batch.Id && b.State == PrebillBatchState.Canceled, ct))
            {
                return; // canceled while expanding: no more units
            }

            await ExpandChunkAsync(batch, chunk, methods, ct);
        }

        db.ChangeTracker.Clear();
        var tracked = await db.PrebillBatches.FirstAsync(b => b.Id == batch.Id, ct);
        tracked.Expanded(clock.Now);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The batch's criterion over active arrangements (an inactive one bills nothing).</summary>
    private IQueryable<BillingArrangement> Candidates(PrebillBatch batch)
    {
        var active = db.Arrangements.AsNoTracking().Where(a => a.Active);
        var ids = batch.SelectedIds.ToList();
        return batch.Criterion switch
        {
            PrebillBatchCriterion.Arrangements => active.Where(a => ids.Contains(a.Id)),
            PrebillBatchCriterion.Clients => active.Where(a => ids.Contains(a.ClientId)),
            _ => active,
        };
    }

    private async Task ExpandChunkAsync(PrebillBatch batch, Candidate[] chunk, IReadOnlyDictionary<Guid, BillingMethod> methods, CancellationToken ct)
    {
        var weights = await WeightsAsync(batch, chunk, ct);
        for (var attempt = 1; ; attempt++)
        {
            db.ChangeTracker.Clear();
            var ids = chunk.Select(a => a.Id).ToList();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var claims = await db.PrebillArrangementClaims.AsNoTracking().Where(c => ids.Contains(c.ArrangementId)).ToDictionaryAsync(c => c.ArrangementId, c => c.BatchId, ct);
            var now = clock.Now;
            foreach (var candidate in chunk)
            {
                var weight = weights.GetValueOrDefault(candidate.Id);
                // A capped hourly arrangement bills without time only a Carried Balance (billing-methods-m3.md §3.5).
                var timeless = candidate.FeeTypeId is { } type && methods.TryGetValue(type, out var method) && method switch
                {
                    BillingMethod.Hourly or BillingMethod.NoCharge => false,
                    BillingMethod.HourlyOverallCap or BillingMethod.HourlyInvoiceCap => candidate.CarriedBalance > 0m,
                    _ => true,
                };
                // Chosen one by one, an arrangement always gets a unit; matched by a Client or "all", only when it may have
                // something to bill (time in its period, a method with fixed amounts, or a balance carried by a per-invoice cap).
                if (batch.Criterion != PrebillBatchCriterion.Arrangements && weight == 0 && !timeless)
                {
                    continue;
                }

                if (claims.TryGetValue(candidate.Id, out var other) && other != batch.Id)
                {
                    db.PrebillBatchUnits.Add(PrebillBatchUnit.Skipped(batch.Id, candidate.Id, candidate.ClientId, weight, other, now));
                    continue;
                }

                var unit = PrebillBatchUnit.Queue(batch.Id, candidate.Id, candidate.ClientId, weight, now);
                db.PrebillBatchUnits.Add(unit);
                if (!claims.ContainsKey(candidate.Id))
                {
                    db.PrebillArrangementClaims.Add(PrebillArrangementClaim.Create(candidate.Id, batch.Id, unit.Id, now));
                }
            }

            try
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return;
            }
            catch (DbUpdateException) when (attempt < 3)
            {
                // Another batch claimed one of these arrangements meanwhile (the claim's key): read the claims again.
                await transaction.RollbackAsync(ct);
            }
        }
    }

    /// <summary>
    /// The billable, unbilled Time Entries of each arrangement's covered Matters in the months it bills within the batch's period
    /// (one grouped query per 500 Matters).
    /// </summary>
    private async Task<Dictionary<Guid, int>> WeightsAsync(PrebillBatch batch, Candidate[] chunk, CancellationToken ct)
    {
        var ids = chunk.Select(a => a.Id).ToList();
        var coverage = await db.Coverage.AsNoTracking().Where(c => ids.Contains(c.ArrangementId) && c.ItemKind == ItemKind.Fees).ToListAsync(ct);
        var weights = new Dictionary<Guid, int>();
        if (coverage.Count == 0)
        {
            return weights;
        }

        var months = await unbilled.UnbilledMonthsAsync(coverage.Select(c => c.MatterId).Distinct().ToList(), ct);
        var from = batch.FeesFrom is { } f ? Months.Start(f) : DateOnly.MinValue;
        var to = Months.Start(batch.FeesTo);
        foreach (var month in months.Where(m => m.Kind == WorkKinds.Fees && m.Month >= from && m.Month <= to))
        {
            foreach (var row in coverage.Where(c => c.MatterId == month.MatterId && c.Covers(month.Month)))
            {
                weights[row.ArrangementId] = weights.GetValueOrDefault(row.ArrangementId) + month.Items;
            }
        }

        return weights;
    }

    /// <summary>Queued units without a job get one, largest first (ADR-0047 §8), 500 per save.</summary>
    private async Task EnqueueAsync(PrebillBatch batch, CancellationToken ct)
    {
        while (true)
        {
            db.ChangeTracker.Clear();
            var page = await db.PrebillBatchUnits.Where(u => u.BatchId == batch.Id && u.Outcome == PrebillUnitOutcome.Queued && u.JobId == null)
                .OrderByDescending(u => u.Weight).ThenBy(u => u.Id).Take(Chunk).ToListAsync(ct);
            if (page.Count == 0)
            {
                return;
            }

            foreach (var unit in page)
            {
                unit.Enqueued(await queue.EnqueueAsync(PrebillUnitRunner.Kind, unit.Id, batch.RequestedBy, ct));
            }

            await db.SaveChangesAsync(ct);
        }
    }

    private sealed record Candidate(Guid Id, Guid ClientId, Guid? FeeTypeId, decimal CarriedBalance);
}

/// <summary>A batch ends when it has no unit left to run (progress is counted from the units, ADR-0047 §9).</summary>
internal sealed class PrebillBatchProgress(BillingDbContext db, BillingClock clock)
{
    public async Task FinishIfDoneAsync(Guid batchId, CancellationToken ct)
    {
        if (await db.PrebillBatchUnits.AnyAsync(u => u.BatchId == batchId && (u.Outcome == PrebillUnitOutcome.Queued || u.Outcome == PrebillUnitOutcome.Running), ct))
        {
            return;
        }

        var now = clock.Now;
        await db.PrebillBatches.Where(b => b.Id == batchId && b.State == PrebillBatchState.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.State, PrebillBatchState.Finished).SetProperty(b => b.FinishedAt, now), ct);
    }
}
