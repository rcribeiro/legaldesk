using System.Globalization;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Starts and follows Pre-bill Batches (the milestone 2 core: docs/specs/prebill-emission.md §3.10, ADR-0047). Starting returns at
/// once; the worker expands and runs it. The batch page polls <c>GET /api/prebill-batches/{id}</c>, whose counts come from one
/// grouped query over the units (ADR-0047 §9).
/// </summary>
internal sealed class PrebillBatchService(
    BillingDbContext db, IJobQueue queue, BillingClock clock, LegalDesk.Platform.Configuration.Contracts.ITenantSettings settings, PrebillReviewerSettings reviewerSettings)
{
    public const string NumberKey = "prebill-batch";

    /// <summary>
    /// Why a batch would be refused now (ADR-0060 §3), or null: the rule <see cref="StartAsync"/> applies, asked before a batch is
    /// requested (Gerar pré-faturas shows it up front; Cancelar e gerar de novo asks before cancelling).
    /// </summary>
    public async Task<(string Code, string Message)?> RefusalAsync(CancellationToken ct) =>
        await reviewerSettings.BatchRefusalAsync(await settings.GetAsync(ct), ct);

    public async Task<Outcome<PrebillBatchView>> StartAsync(StartBatch request, Actor actor, Guid? profileId, string? idempotencyKey, CancellationToken ct)
    {
        idempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (idempotencyKey is { Length: > 100 })
        {
            return Outcome<PrebillBatchView>.Invalid("Idempotency-Key", "too-long", "At most 100 characters.");
        }

        if (idempotencyKey is not null
            && PrebillBatch.KeyOf(actor.Login, idempotencyKey) is { } composite
            && await db.PrebillBatches.AsNoTracking().Where(b => b.IdempotencyKey == composite).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct) is { } same)
        {
            return Outcome<PrebillBatchView>.Ok((await GetAsync(same, actor, ct))!);
        }

        var problems = new List<FieldProblem>();
        var chosen = (request.ArrangementIds?.Count > 0 ? 1 : 0) + (request.ClientIds?.Count > 0 ? 1 : 0) + (request.All == true ? 1 : 0);
        if (chosen != 1)
        {
            problems.Add(new("criteria", "one-criterion", "Choose arrangements, Clients or all."));
        }

        var ids = (request.ArrangementIds ?? request.ClientIds ?? []).Distinct().ToList();
        if (ids.Count > PrebillBatch.MaxSelection)
        {
            problems.Add(new(request.ArrangementIds is not null ? "arrangementIds" : "clientIds", "too-many", $"At most {PrebillBatch.MaxSelection}."));
        }

        if (request.FeesTo is not { } feesTo)
        {
            problems.Add(new("feesTo", "required", "Say up to which day fees are billed."));
            feesTo = default;
        }
        else if (request.FeesFrom is { } from && from > feesTo)
        {
            problems.Add(new("feesFrom", "after-to", "The period starts after it ends."));
        }

        var kinds = request.ItemKinds is { Count: > 0 } k ? k.Distinct().ToList() : [nameof(ItemKind.Fees)];
        if (kinds.Any(kind => kind != nameof(ItemKind.Fees)))
        {
            // Milestone 2 bills fees only (spec §1, decision C).
            problems.Add(new("itemKinds", "not-available", "Only fees are billed in this version."));
        }

        if (problems.Count > 0)
        {
            return Outcome<PrebillBatchView>.Invalid(problems);
        }

        // A Default Pre-bill Reviewer who may review is required before every batch, re-runs included (owner decision 2026-12-05, Q3;
        // ADR-0060 §3): it is the last source a section's reviewer comes from. Unset → default-reviewer-required; saved but inactive,
        // without a User or without the Permission → default-reviewer-ineligible (it counts as no default).
        if (await RefusalAsync(ct) is { } refusal)
        {
            return Outcome<PrebillBatchView>.Invalid("settings", refusal.Code, refusal.Message);
        }

        var criterion = request.All == true ? PrebillBatchCriterion.All : request.ArrangementIds?.Count > 0 ? PrebillBatchCriterion.Arrangements : PrebillBatchCriterion.Clients;
        if (criterion == PrebillBatchCriterion.Arrangements && ids.Count == 1 && await ClaimOfAsync(ids[0], ct) is { } running)
        {
            // "Gerar pré-fatura" on an arrangement in a running batch (ADR-0047 §6).
            return new Outcome<PrebillBatchView>(null, [new("arrangementIds", "arrangement-in-batch", running.ToString())], Stale: true);
        }

        return await CreateAsync(criterion, ids, request.FeesFrom, feesTo, string.Join(',', kinds), null, actor, profileId, idempotencyKey, ct);
    }

    /// <summary>
    /// A successor of <paramref name="parentId"/> over these arrangements (ADR-0047 §12: "Reprocessar falhas", and "Reprocessar"
    /// from Billing Issues), with the parent's period and Item Kinds.
    /// </summary>
    public async Task<Outcome<PrebillBatchView>> SuccessorAsync(Guid parentId, IReadOnlyCollection<Guid>? arrangementIds, Actor actor, Guid? profileId, CancellationToken ct)
    {
        var parent = await db.PrebillBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == parentId, ct);
        if (parent is null || !MaySee(parent, actor))
        {
            return Outcome<PrebillBatchView>.Missing(); // only its owner or prebill-batches.view-all re-runs a batch
        }

        var retry = await db.PrebillBatchUnits.AsNoTracking()
            .Where(u => u.BatchId == parentId && (u.Outcome == PrebillUnitOutcome.Failed || u.Outcome == PrebillUnitOutcome.BillingIssues))
            .Select(u => u.ArrangementId).ToListAsync(ct);
        var ids = arrangementIds is { Count: > 0 } chosen ? retry.Intersect(chosen).ToList() : retry;
        if (ids.Count == 0)
        {
            return Outcome<PrebillBatchView>.Invalid("arrangementIds", "nothing-to-rerun", "No failed unit or Billing Issue to re-run.");
        }

        return await CreateAsync(PrebillBatchCriterion.Arrangements, ids.Take(PrebillBatch.MaxSelection).ToList(), parent.FeesFrom, parent.FeesTo, parent.ItemKinds, parent.Id, actor, profileId, null, ct);
    }

    private async Task<Outcome<PrebillBatchView>> CreateAsync(
        PrebillBatchCriterion criterion, IReadOnlyCollection<Guid> ids, DateOnly? from, DateOnly to, string kinds, Guid? parentId, Actor actor, Guid? profileId,
        string? idempotencyKey, CancellationToken ct)
    {
        var number = await db.NextAsync(NumberKey, ct);
        var batch = PrebillBatch.Start(number, criterion, ids, from, to, kinds, parentId, actor.Login, profileId, idempotencyKey, clock.Now);
        db.PrebillBatches.Add(batch);
        await db.SaveChangesAsync(ct);
        await queue.EnqueueAsync(PrebillBatchExpansion.Kind, batch.Id, actor.Login, ct);
        return Outcome<PrebillBatchView>.Ok((await GetAsync(batch.Id, actor, ct))!);
    }

    /// <summary>The running batch that holds an arrangement, if any.</summary>
    public Task<Guid?> ClaimOfAsync(Guid arrangementId, CancellationToken ct) =>
        db.PrebillArrangementClaims.AsNoTracking().Where(c => c.ArrangementId == arrangementId).Select(c => (Guid?)c.BatchId).FirstOrDefaultAsync(ct);

    /// <summary>A batch with its counts; its owner, or a User with <c>prebill-batches.view-all</c>, sees it (ADR-0047 §14).</summary>
    public async Task<PrebillBatchView?> GetAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var batch = await db.PrebillBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (batch is null || !MaySee(batch, actor))
        {
            return null;
        }

        var outcomes = await db.PrebillBatchUnits.AsNoTracking().Where(u => u.BatchId == id).GroupBy(u => u.Outcome)
            .Select(g => new { g.Key, Count = g.Count(), Weight = g.Sum(u => u.Weight), WithoutReviewer = g.Sum(u => u.SectionsWithoutReviewer) }).ToListAsync(ct);
        var notCovered = await NotCoveredAsync(batch, ct);
        var counts = Enum.GetValues<PrebillUnitOutcome>().ToDictionary(o => o, o => outcomes.Where(x => x.Key == o).Sum(x => x.Count));
        var totalWeight = outcomes.Sum(o => o.Weight);
        var doneWeight = outcomes.Where(o => o.Key is not (PrebillUnitOutcome.Queued or PrebillUnitOutcome.Running)).Sum(o => o.Weight);
        return new PrebillBatchView(
            batch.Id, batch.Number, batch.State, batch.Criterion, batch.SelectedIds, batch.FeesFrom, batch.FeesTo, batch.ItemKinds.Split(','), batch.ParentId,
            batch.RequestedBy, batch.RequestedAt, batch.FinishedAt, batch.CanceledBy, counts, outcomes.Sum(o => o.Count), totalWeight, doneWeight, notCovered,
            outcomes.Sum(o => o.WithoutReviewer));
    }

    /// <summary>
    /// Batches newest first by keyset on the batch number (unique, rising), 25–100 a page: the User's own, or everyone's with
    /// <c>prebill-batches.view-all</c> when <paramref name="everyone"/>. Counts per tab come with the first page only; outcome
    /// counts for the page's batches come from one grouped query over their units (IN list ≤ 100).
    /// </summary>
    public async Task<PrebillBatchPage> ListAsync(string? tab, bool everyone, string? after, int pageSize, Actor actor, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 25, 100);
        var all = everyone && actor.Can(Permissions.PrebillBatchesViewAll);
        var mine = db.PrebillBatches.AsNoTracking();
        if (!all)
        {
            mine = mine.Where(b => b.RequestedBy == actor.Login);
        }

        PrebillBatchCounts? counts = null;
        if (after is null)
        {
            var byState = await mine.GroupBy(b => b.State).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            int Of(params PrebillBatchState[] states) => byState.Where(s => states.Contains(s.Key)).Sum(s => s.Count);
            counts = new PrebillBatchCounts(Of(PrebillBatchState.Expanding, PrebillBatchState.Running), Of(PrebillBatchState.Finished), Of(PrebillBatchState.Canceled), byState.Sum(s => s.Count));
        }

        var query = tab switch
        {
            "running" => mine.Where(b => b.State == PrebillBatchState.Expanding || b.State == PrebillBatchState.Running),
            "finished" => mine.Where(b => b.State == PrebillBatchState.Finished),
            "canceled" => mine.Where(b => b.State == PrebillBatchState.Canceled),
            _ => mine,
        };
        if (long.TryParse(after, NumberStyles.None, CultureInfo.InvariantCulture, out var before))
        {
            query = query.Where(b => b.Number < before);
        }

        var rows = await query.OrderByDescending(b => b.Number).Take(pageSize + 1)
            .Select(b => new { b.Id, b.Number, b.State, b.Criterion, b.FeesFrom, b.FeesTo, b.ParentId, b.RequestedBy, b.RequestedAt, b.FinishedAt })
            .ToListAsync(ct);
        var page = rows.Take(pageSize).ToList();
        var ids = page.Select(b => b.Id).ToList();
        var outcomes = (await db.PrebillBatchUnits.AsNoTracking().Where(u => ids.Contains(u.BatchId))
            .GroupBy(u => new { u.BatchId, u.Outcome })
            .Select(g => new { g.Key.BatchId, g.Key.Outcome, Count = g.Count(), Weight = g.Sum(u => u.Weight) }).ToListAsync(ct))
            .ToLookup(o => o.BatchId);
        var items = page.Select(b =>
        {
            var of = outcomes[b.Id].ToList();
            return new PrebillBatchRow(
                b.Id, b.Number, b.State, b.Criterion, b.FeesFrom, b.FeesTo, b.ParentId, b.RequestedBy, b.RequestedAt, b.FinishedAt,
                of.ToDictionary(o => o.Outcome, o => o.Count), of.Sum(o => o.Count), of.Sum(o => o.Weight),
                of.Where(o => o.Outcome is not (PrebillUnitOutcome.Queued or PrebillUnitOutcome.Running)).Sum(o => o.Weight));
        }).ToList();
        var next = rows.Count > pageSize ? page[^1].Number.ToString(CultureInfo.InvariantCulture) : null;
        return new PrebillBatchPage(items, next, pageSize, counts);
    }

    /// <param name="withoutReviewer">Only units whose Pre-bill has sections with nobody who may review (ADR-0060 §3, the batch's warning).</param>
    public async Task<PrebillUnitPage?> UnitsAsync(
        Guid id, PrebillUnitOutcome? outcome, string? after, int pageSize, Actor actor, CancellationToken ct, bool withoutReviewer = false)
    {
        var batch = await db.PrebillBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (batch is null || !MaySee(batch, actor))
        {
            return null;
        }

        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = db.PrebillBatchUnits.AsNoTracking().Where(u => u.BatchId == id);
        if (outcome is { } o)
        {
            query = query.Where(u => u.Outcome == o);
        }

        if (withoutReviewer)
        {
            query = query.Where(u => u.SectionsWithoutReviewer > 0);
        }

        if (UnitCursor.Parse(after) is { } c)
        {
            query = query.Where(u => u.Weight < c.Weight || (u.Weight == c.Weight && u.Id.CompareTo(c.Id) > 0));
        }

        var rows = await query.OrderByDescending(u => u.Weight).ThenBy(u => u.Id).Take(pageSize + 1).ToListAsync(ct);
        var page = rows.Take(pageSize).ToList();
        var arrangementIds = page.Select(u => u.ArrangementId).Distinct().ToList();
        var arrangements = await db.Arrangements.AsNoTracking().Where(a => arrangementIds.Contains(a.Id))
            .Select(a => new ArrangementRef(a.Id, a.Code, a.Name, a.Active)).ToDictionaryAsync(a => a.Id, ct);
        var prebillIds = page.Where(u => u.PrebillId is not null).Select(u => u.PrebillId!.Value).ToList();
        var numbers = await db.Prebills.AsNoTracking().Where(p => prebillIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Number, ct);
        var next = rows.Count > pageSize ? new UnitCursor(page[^1].Weight, page[^1].Id).ToString() : null;
        return new PrebillUnitPage(page.Select(u => new PrebillUnitView(
            u.Id, arrangements.GetValueOrDefault(u.ArrangementId), u.ClientId, u.Outcome, u.Weight, u.Attempts, u.PrebillId,
            u.PrebillId is { } p ? numbers.GetValueOrDefault(p) : null, u.OtherBatchId, u.ErrorCode, u.Note, u.Issues, u.FinishedAt, u.SectionsWithoutReviewer)).ToList(), next, pageSize);
    }

    /// <summary>
    /// Cancels a batch (ADR-0047 §12): queued units become Canceled and free their arrangements; running units finish, so there is
    /// never half a Pre-bill. Its owner cancels; milestone 4 adds <c>manage-all</c>.
    /// </summary>
    public async Task<Outcome<PrebillBatchView>> CancelAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var batch = await db.PrebillBatches.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (batch is null || !MaySee(batch, actor))
        {
            return Outcome<PrebillBatchView>.Missing();
        }

        if (batch.RequestedBy != actor.Login)
        {
            return new Outcome<PrebillBatchView>(null, [], Forbidden: true);
        }

        if (batch.State is PrebillBatchState.Finished or PrebillBatchState.Canceled)
        {
            return Outcome<PrebillBatchView>.Conflict();
        }

        // One transaction: the batch, its queued units (each a conditional update that bumps the unit's version, so a worker that
        // read the unit as queued fails its save instead of running it) and their claims.
        var now = clock.Now;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            batch.Cancel(actor.Login, now);
            await db.SaveChangesAsync(ct);
            var queued = db.PrebillBatchUnits.Where(u => u.BatchId == id && u.Outcome == PrebillUnitOutcome.Queued);
            await db.PrebillArrangementClaims.Where(c => queued.Any(u => u.Id == c.UnitId)).ExecuteDeleteAsync(ct);
            await queued.ExecuteUpdateAsync(s => s
                .SetProperty(u => u.Outcome, PrebillUnitOutcome.Canceled)
                .SetProperty(u => u.FinishedAt, now)
                .SetProperty(u => u.Version, u => u.Version + 1), ct);
            await transaction.CommitAsync(ct);
        }

        return Outcome<PrebillBatchView>.Ok((await GetAsync(id, actor, ct))!);
    }

    private static bool MaySee(PrebillBatch batch, Actor actor) => batch.RequestedBy == actor.Login || actor.Can(Permissions.PrebillBatchesViewAll);

    /// <summary>Open <c>not-covered</c> Issues of the batch's Clients (or all), so the operator sees uncovered work before billing (spec §3.9).</summary>
    private async Task<int> NotCoveredAsync(PrebillBatch batch, CancellationToken ct)
    {
        var open = db.Issues.AsNoTracking().Where(i => i.Code == BillingIssue.NotCovered && i.State == BillingIssueState.Open);
        if (batch.Criterion == PrebillBatchCriterion.All)
        {
            return await open.CountAsync(ct);
        }

        var ids = batch.SelectedIds.ToList();
        var clientIds = batch.Criterion == PrebillBatchCriterion.Clients
            ? ids
            : await db.Arrangements.AsNoTracking().Where(a => ids.Contains(a.Id)).Select(a => a.ClientId).Distinct().ToListAsync(ct);
        return await open.CountAsync(i => i.ClientId != null && clientIds.Contains(i.ClientId.Value), ct);
    }

    private readonly record struct UnitCursor(int Weight, Guid Id)
    {
        public override string ToString() => $"{Weight.ToString(CultureInfo.InvariantCulture)}_{Id:N}";

        public static UnitCursor? Parse(string? text) =>
            text?.Split('_') is [var w, var id] && int.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out var weight) && Guid.TryParseExact(id, "N", out var g)
                ? new UnitCursor(weight, g)
                : null;
    }
}

/// <summary>What <c>POST /api/prebill-batches</c> takes (milestone 2: spec §3.11).</summary>
public sealed record StartBatch(
    IReadOnlyList<Guid>? ArrangementIds, IReadOnlyList<Guid>? ClientIds, bool? All, DateOnly? FeesTo, DateOnly? FeesFrom, IReadOnlyList<string>? ItemKinds);

public sealed record PrebillBatchView(
    Guid Id, long Number, PrebillBatchState State, PrebillBatchCriterion Criterion, IReadOnlyList<Guid> Selection, DateOnly? FeesFrom, DateOnly FeesTo,
    IReadOnlyList<string> ItemKinds, Guid? ParentId, string RequestedBy, DateTimeOffset RequestedAt, DateTimeOffset? FinishedAt, string? CanceledBy,
    IReadOnlyDictionary<PrebillUnitOutcome, int> Outcomes, int Units, int Weight, int WeightDone, int NotCoveredIssues, int SectionsWithoutReviewer = 0);

public sealed record PrebillUnitView(
    Guid Id, ArrangementRef? Arrangement, Guid ClientId, PrebillUnitOutcome Outcome, int Weight, int Attempts, Guid? PrebillId, long? PrebillNumber,
    Guid? OtherBatchId, string? ErrorCode, string? Note, int Issues, DateTimeOffset? FinishedAt, int SectionsWithoutReviewer = 0);

public sealed record PrebillBatchCounts(int Running, int Finished, int Canceled, int All);

public sealed record PrebillBatchRow(
    Guid Id, long Number, PrebillBatchState State, PrebillBatchCriterion Criterion, DateOnly? FeesFrom, DateOnly FeesTo, Guid? ParentId,
    string RequestedBy, DateTimeOffset RequestedAt, DateTimeOffset? FinishedAt, IReadOnlyDictionary<PrebillUnitOutcome, int> Outcomes, int Units,
    int Weight, int WeightDone);

public sealed record PrebillBatchPage(IReadOnlyList<PrebillBatchRow> Items, string? Next, int PageSize, PrebillBatchCounts? Counts);

public sealed record PrebillUnitPage(IReadOnlyList<PrebillUnitView> Items, string? Next, int PageSize);
