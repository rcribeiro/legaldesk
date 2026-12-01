using System.Globalization;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// Billing Arrangements, their Payors and their Billing Coverage (ADR-0045; docs/specs/billing-arrangements.md §1, §2, §7).
/// Every rule is checked here, on the server: Payor shares add up to 100.00, coverage never overlaps (under the Matter's lock),
/// the Matters are the arrangement's Client's.
/// </summary>
internal sealed partial class BillingArrangementService(
    BillingDbContext db, BillingClock clock, IPersonDirectory persons, IClientDirectory clients, IMatterDirectory matters, IDataIssues dataIssues,
    IUnbilledWork work, CoverageCheck coverageCheck, Microsoft.Extensions.Logging.ILogger<BillingArrangementService> logger)
{
    /// <summary>The fields the list may be sorted and filtered by (docs/ux/list-parity.md).</summary>
    public static readonly ListFields<BillingArrangement> Fields = new ListFields<BillingArrangement>()
        .Code("code", a => a.Code)
        .Text("name", a => a.Name, key: a => a.NameSearch)
        .Reference("clientId", a => a.ClientId)
        .Reference("feeTypeId", a => a.FeeTypeId)
        .Code("currency", a => a.Currency)
        .Boolean("active", a => a.Active)
        .Instant("updatedAt", a => a.UpdatedAt)
        .ThenBy(a => a.Id)
        .SortByDefault("name,code");

    public async Task<ArrangementPage> ListAsync(ArrangementQuery q, ListCriteria<BillingArrangement> criteria, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        var page = Math.Max(q.Page, 1);

        // The stored status is this month's once the month has turned (three set-based updates, once a month per Tenant).
        var query = Filtered(q, criteria);

        // Counts per status for the status tabs, with every other filter applied (docs/ux/reference-patterns.md): one grouped
        // count over an indexed column.
        var byStatus = await query.GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var counts = new ArrangementCounts(byStatus.GetValueOrDefault(ArrangementStatus.Ready), byStatus.GetValueOrDefault(ArrangementStatus.Incomplete),
            byStatus.GetValueOrDefault(ArrangementStatus.Inactive), byStatus.Values.Sum());
        if (q.Status is { } status)
        {
            query = query.Where(a => a.Status == status);
        }

        var total = await query.CountAsync(ct);
        var rows = await criteria.Order(query, db.Database).Skip((page - 1) * pageSize).Take(pageSize)
            .Include(a => a.Coverage).ToListAsync(ct);
        var views = await SummariesAsync(rows, ct);
        return new ArrangementPage(views, total, page, pageSize, counts);
    }

    /// <summary>Every arrangement the list shows with these filters, in its order, as a CSV export.</summary>
    public async Task<ListExport> ExportAsync(ArrangementQuery q, ListCriteria<BillingArrangement> criteria, CancellationToken ct)
    {
        var query = Filtered(q, criteria);
        if (q.Status is { } status)
        {
            query = query.Where(a => a.Status == status);
        }

        // A Tenant's Fee Types are a few dozen: read before the rows, since the reader holds this context's connection (ADR-0048 §5).
        var feeTypes = await db.FeeTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Code, ct);
        var ordered = criteria.Order(query, db.Database);
        return ListExport.Of(await query.CountAsync(ct), () => ListPages.DescribeAsync<BillingArrangement, (BillingArrangement A, ClientSummary? C)>(
            ListSnapshot.ReadAsync(db.Database, ordered.AsAsyncEnumerable, ct),
            async (page, t) =>
            {
                var info = await clients.GetAsync(page.Select(r => r.ClientId).Distinct().ToList(), t);
                return page.Select(a => (a, info.GetValueOrDefault(a.ClientId))).ToList();
            }, cancellationToken: ct), [
            ("code", r => r.A.Code), ("name", r => r.A.Name), ("client_code", r => r.C?.Code), ("client_name", r => r.C?.Name),
            ("fee_type", r => r.A.FeeTypeId is { } f ? feeTypes.GetValueOrDefault(f) : null),
            ("currency", r => r.A.Currency), ("status", r => r.A.Status), ("active", r => r.A.Active)]);
    }

    /// <summary>The list's filters, except the status (the status tabs count across it).</summary>
    private IQueryable<BillingArrangement> Filtered(ArrangementQuery q, ListCriteria<BillingArrangement> criteria)
    {
        var query = db.Arrangements.AsNoTracking();
        if (q.ClientId is { } clientId)
        {
            query = query.Where(a => a.ClientId == clientId);
        }

        if (q.FeeTypeId is { } feeTypeId)
        {
            query = query.Where(a => a.FeeTypeId == feeTypeId);
        }

        if (q.MatterId is { } matterId)
        {
            query = query.Where(a => a.Coverage.Any(c => c.MatterId == matterId));
        }

        if (q.Ids is { Count: > 0 } ids)
        {
            var wanted = ids.Distinct().Take(100).ToList();
            query = query.Where(a => wanted.Contains(a.Id));
        }

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var key = ListText.SearchKey(q.Search)!;
            var pattern = $"%{key}%";
            var code = q.Search.Trim().ToUpperInvariant();
            query = query.Where(a => EF.Functions.Like(a.NameSearch!, pattern) || a.Code.ToUpper() == code);
        }

        return criteria.Filter(query);
    }

    public async Task<ArrangementView?> GetAsync(Guid id, CancellationToken ct)
    {
        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (arrangement is null)
        {
            return null;
        }

        if (!await RepairMergedPayorsAsync(arrangement, ct) && db.ChangeTracker.Entries().Any() is false)
        {
            arrangement = await db.Arrangements.Include(a => a.Coverage).FirstAsync(a => a.Id == id, ct);
        }

        return await ViewAsync(arrangement, ct);
    }

    /// <summary>
    /// A Payor still on a merged Person (the merge handler didn't run, or failed) moves to the Person it was merged into, now
    /// (ADR-0028 §5): no arrangement stays stuck with <c>merged-person</c>. Idempotent; the merge handler does the same.
    /// </summary>
    internal async Task<bool> RepairMergedPayorsAsync(BillingArrangement arrangement, CancellationToken ct)
    {
        var people = await persons.GetAsync(arrangement.Payors.Select(p => p.PersonId).ToList(), ct);
        var merged = people.Values.Where(p => p.MergedIntoId is not null).ToList();
        if (merged.Count == 0)
        {
            return false;
        }

        foreach (var person in merged)
        {
            var survivor = person.MergedIntoId!.Value;
            for (var depth = 0; depth < 20 && (await persons.GetAsync([survivor], ct)).GetValueOrDefault(survivor)?.MergedIntoId is { } next; depth++)
            {
                survivor = next;
            }

            arrangement.MovePayors(new HashSet<Guid> { person.Id }, survivor);
        }

        arrangement.Touch(PersonsMergedHandler.Actor, clock.Now);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.PayorsMerged, null, null, PersonsMergedHandler.Actor, clock.Now));
        try
        {
            await db.SaveChangesAsync(ct);
            LogMergedPayorsRepaired(logger, arrangement.Id);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone saved it first (the merge handler, another read): theirs stands; the caller reads it again.
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<Outcome<ArrangementView>> CreateAsync(Guid clientId, ArrangementData data, IReadOnlyList<PayorData>? payors, Actor actor, CancellationToken ct)
    {
        var client = (await clients.GetAsync([clientId], ct)).GetValueOrDefault(clientId);
        if (client is null)
        {
            return Outcome<ArrangementView>.Invalid("clientId", "not-found", "This Client does not exist.");
        }

        // A new arrangement copies the Client's defaults (ADR-0045 §3): today, its Person paying 100% at its main address.
        payors = payors is { Count: > 0 } ? payors : [new PayorData(client.PersonId, null, 100m)];
        payors = await WithMainAddressesAsync(payors, ct);
        var problems = await ValidateAsync(clientId, null, data, payors, ct);
        if (problems.Count > 0)
        {
            return Outcome<ArrangementView>.Invalid(problems);
        }

        var code = (await db.NextAsync(CodeCounter, ct)).ToString(CultureInfo.InvariantCulture);
        var arrangement = BillingArrangement.Create(clientId, code, data, payors, actor.Login, clock.Now);
        arrangement.MarkPayorsChangedByUser(); // made by a User: never the Pre-load's to replace
        db.Arrangements.Add(arrangement);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Created, null, null, actor.Login, clock.Now));
        await db.SaveChangesAsync(ct);
        return Outcome<ArrangementView>.Ok(await ViewAsync(arrangement, ct));
    }

    public async Task<Outcome<ArrangementView>> UpdateAsync(Guid id, int version, ArrangementData data, IReadOnlyList<PayorData> payors, Actor actor, CancellationToken ct)
    {
        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (arrangement is null)
        {
            return Outcome<ArrangementView>.Missing();
        }

        if (arrangement.Version != version)
        {
            return Outcome<ArrangementView>.Conflict();
        }

        payors = await WithMainAddressesAsync(payors, ct);
        var problems = await ValidateAsync(arrangement.ClientId, arrangement.Id, data, payors, ct);
        if (problems.Count > 0)
        {
            return Outcome<ArrangementView>.Invalid(problems);
        }

        var payorsBefore = PayorsKey(arrangement.Payors);
        var before = await DescribeAsync(arrangement, ct);
        arrangement.Update(data, payors, actor.Login, clock.Now);
        if (PayorsKey(arrangement.Payors) != payorsBefore)
        {
            arrangement.MarkPayorsChangedByUser(); // the Pre-load no longer replaces them (ADR-0017)
        }

        var after = await DescribeAsync(arrangement, ct);
        var detail = HistoryDetail.Serialize(Diff(before, after), BillingArrangement.TextMaxLength);
        if (detail is not null)
        {
            db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Updated, null, detail, actor.Login, clock.Now));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ArrangementView>.Conflict();
        }

        // Valid Payors settle the legacy Payor issues of the Matters whose fees it bills (ADR-0028; raised on the Matter, whose
        // fees the legacy Payor paid).
        foreach (var matterId in arrangement.Coverage.Where(c => c.ItemKind == ItemKind.Fees).Select(c => c.MatterId).Distinct())
        {
            await dataIssues.ResolveAsync(MatterPayorIssues.Entity, matterId, MatterPayorIssues.Codes, actor.Login, ct);
        }

        await ResolveRepairedAsync(arrangement.Id, actor.Login, ct);
        return Outcome<ArrangementView>.Ok(await ViewAsync(arrangement, ct));
    }

    /// <summary>
    /// A User saved an arrangement the Coverage Check made for a Matter left without one: reviewing it was the fix, so its
    /// <see cref="BillingIssue.ArrangementRepaired"/> issue is resolved (spec §13a).
    /// </summary>
    private async Task ResolveRepairedAsync(Guid arrangementId, string user, CancellationToken ct)
    {
        var repaired = await db.Issues.AsNoTracking()
            .Where(i => i.ArrangementId == arrangementId && i.Code == BillingIssue.ArrangementRepaired && i.State == BillingIssueState.Open)
            .Select(i => i.Id).ToListAsync(ct);
        if (repaired.Count == 0)
        {
            return;
        }

        // Only the history rows are tracked here: the arrangement was saved already.
        db.ChangeTracker.Clear();
        await BillingIssueResolution.ResolveAsync(db, repaired, alsoDismissed: false, user, clock.Now, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Replaces the arrangement's coverage with these rows (spec §7 <c>PUT .../coverage</c>). Refused when a row overlaps another
    /// row of the same Matter and kind, here or in another arrangement (<c>coverage-overlap</c>), or covers another Client's Matter.
    /// </summary>
    public async Task<Outcome<ArrangementView>> SetCoverageAsync(Guid id, int version, IReadOnlyList<CoverageInput> rows, string? reason, Actor actor, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (arrangement is null)
        {
            return Outcome<ArrangementView>.Missing();
        }

        if (arrangement.Version != version)
        {
            return Outcome<ArrangementView>.Conflict();
        }

        if (!arrangement.Active)
        {
            return Outcome<ArrangementView>.Invalid("coverage", "arrangement-inactive", "The arrangement is inactive; activate it before changing its coverage.");
        }

        var problems = new List<FieldProblem>();
        var matterIds = rows.Select(r => r.MatterId).Concat(arrangement.Coverage.Select(c => c.MatterId)).Distinct().ToList();
        var found = await matters.GetAsync(matterIds, ct);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (!found.TryGetValue(row.MatterId, out var matter))
            {
                problems.Add(new($"coverage[{i}].matterId", "not-found", "This Matter does not exist."));
            }
            else if (matter.ClientId != arrangement.ClientId)
            {
                problems.Add(new($"coverage[{i}].matterId", "arrangement-client-mismatch", "The Matter belongs to another Client."));
            }

            if (!Enum.IsDefined(row.ItemKind))
            {
                problems.Add(new($"coverage[{i}].itemKind", "invalid-item-kind", "Choose fees, services, expenses or success fees."));
            }

            if (row.ToMonth is { } to && Months.Start(to) < Months.Start(row.FromMonth))
            {
                problems.Add(new($"coverage[{i}].toMonth", "before-from-month", "The last month can't be before the first."));
            }

            var twin = rows.Take(i).Select((r, j) => (r, j)).FirstOrDefault(x => x.r.MatterId == row.MatterId && x.r.ItemKind == row.ItemKind
                && Months.Overlap(x.r.FromMonth, x.r.ToMonth, row.FromMonth, row.ToMonth));
            if (twin.r is not null)
            {
                problems.Add(new($"coverage[{i}].fromMonth", "coverage-overlap-row", $"This row overlaps row {twin.j + 1} of this arrangement.",
                    new Dictionary<string, string> { ["row"] = (twin.j + 1).ToString(CultureInfo.InvariantCulture) }));
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<ArrangementView>.Invalid(problems);
        }

        // Lock each Matter's coverage (in a fixed order, so two saves never wait on each other), then check the other arrangements.
        foreach (var matterId in matterIds.Order())
        {
            await db.NextAsync(LockKey(matterId), ct);
        }

        var others = await OtherCoverageAsync(matterIds, arrangement.Id, ct);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (others.FirstOrDefault(o => o.Row.MatterId == row.MatterId && o.Row.ItemKind == row.ItemKind && o.Row.Overlaps(row.FromMonth, row.ToMonth)) is { Row: not null } clash)
            {
                problems.Add(OverlapProblem($"coverage[{i}].fromMonth", clash.Arrangement, clash.Row, row.FromMonth));
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<ArrangementView>.Invalid(problems);
        }

        // Never leave unbilled work without an arrangement (owner decision 2026-11-30): what this arrangement stops covering
        // must be covered by another one, or have no unbilled items.
        var otherRows = others.Select(o => o.Row).ToList();
        var afterRows = rows.Select(r => (r.MatterId, r.ItemKind, Months.Start(r.FromMonth), r.ToMonth is { } t ? Months.Start(t) : (DateOnly?)null))
            .Concat(otherRows.Select(o => (o.MatterId, o.ItemKind, o.FromMonth, o.ToMonth))).ToList();
        if (LastCoverageRemoved(matterIds, afterRows, found, "coverage") is { } last)
        {
            return Outcome<ArrangementView>.Invalid([last]);
        }

        if (await LeftUncoveredAsync(matterIds, arrangement.Coverage.Concat(otherRows).ToList(), afterRows, found, ct) is { } uncovered)
        {
            return Outcome<ArrangementView>.Invalid([uncovered]);
        }

        var before = CoverageLine.Of(arrangement.Coverage, found);
        var now = clock.Now;
        var kept = new HashSet<BillingCoverage>();
        foreach (var row in rows)
        {
            var same = arrangement.Coverage.FirstOrDefault(c => !kept.Contains(c) && c.MatterId == row.MatterId && c.ItemKind == row.ItemKind
                && c.FromMonth == Months.Start(row.FromMonth));
            if (same is not null)
            {
                same.Set(row.FromMonth, row.ToMonth);
                kept.Add(same);
            }
            else
            {
                var created = BillingCoverage.Create(arrangement.Id, row.MatterId, row.ItemKind, row.FromMonth, row.ToMonth, actor.Login, now);
                arrangement.AddCoverage(created);
                db.Coverage.Add(created);
                kept.Add(created);
            }
        }

        foreach (var gone in arrangement.Coverage.Where(c => !kept.Contains(c)).ToList())
        {
            arrangement.RemoveCoverage(gone);
            db.Coverage.Remove(gone);
        }

        var changes = HistoryDetail.CoverageDiff(before, CoverageLine.Of(arrangement.Coverage, found)).ToList();
        arrangement.Touch(actor.Login, now);
        if (changes.Count > 0)
        {
            db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.CoverageChanged, reason,
                HistoryDetail.Serialize(changes, BillingArrangement.TextMaxLength), actor.Login, now));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ArrangementView>.Conflict();
        }

        await transaction.CommitAsync(ct);
        await CheckQuietlyAsync(matterIds, actor.Login, ct); // settles the "not covered" issues this coverage now covers
        await ResolveRepairedAsync(arrangement.Id, actor.Login, ct);
        return Outcome<ArrangementView>.Ok(await ViewAsync(arrangement, ct));
    }

    /// <summary>
    /// Moves a Matter's kind of item to another arrangement from a month (spec §2 rule 6): coverage of other arrangements ends
    /// the month before; rows that would start on or after it are removed. One transaction, under the Matter's lock, recorded in
    /// both arrangements' history with the reason.
    /// </summary>
    public async Task<Outcome<MatterCoverageView>> MoveAsync(Guid matterId, MoveCoverage move, Actor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(move.Reason))
        {
            return Outcome<MatterCoverageView>.Invalid("reason", "reason-required", "Say why the coverage moves.");
        }

        if (!Enum.IsDefined(move.ItemKind))
        {
            return Outcome<MatterCoverageView>.Invalid("itemKind", "invalid-item-kind", "Choose fees, services, expenses or success fees.");
        }

        var matter = (await matters.GetAsync([matterId], ct)).GetValueOrDefault(matterId);
        if (matter is null)
        {
            return Outcome<MatterCoverageView>.Missing();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var target = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == move.ArrangementId, ct);
        if (target is null)
        {
            return Outcome<MatterCoverageView>.Invalid("arrangementId", "not-found", "This Billing Arrangement does not exist.");
        }

        if (target.ClientId != matter.ClientId)
        {
            return Outcome<MatterCoverageView>.Invalid("arrangementId", "arrangement-client-mismatch", "The Billing Arrangement belongs to another Client.");
        }

        if (!target.Active)
        {
            return Outcome<MatterCoverageView>.Invalid("arrangementId", "arrangement-inactive", "The Billing Arrangement is inactive.");
        }

        await db.NextAsync(LockKey(matterId), ct);
        var from = Months.Start(move.FromMonth);
        var now = clock.Now;
        var rows = await db.Coverage.Where(c => c.MatterId == matterId && c.ItemKind == move.ItemKind).ToListAsync(ct);
        if (rows.Any(c => c.ArrangementId == target.Id && c.Covers(from) && c.ToMonth is null))
        {
            return Outcome<MatterCoverageView>.Invalid("arrangementId", "already-covered", "This arrangement already bills it from that month.");
        }

        var touched = new Dictionary<Guid, List<System.Text.Json.Nodes.JsonObject>>();
        var label = MatterLabel(matter, matterId);
        foreach (var row in rows.Where(r => r.Overlaps(from, null)))
        {
            var was = new CoverageSpan(row.FromMonth, row.ToMonth);
            if (row.FromMonth >= from)
            {
                db.Coverage.Remove(row);
                Note(touched, row.ArrangementId, HistoryDetail.Coverage(label, move.ItemKind, was, null));
            }
            else
            {
                row.EndAt(Months.Previous(from));
                Note(touched, row.ArrangementId, HistoryDetail.Coverage(label, move.ItemKind, was, new CoverageSpan(row.FromMonth, row.ToMonth)));
            }
        }

        var created = BillingCoverage.Create(target.Id, matterId, move.ItemKind, from, null, actor.Login, now);
        target.AddCoverage(created);
        db.Coverage.Add(created);
        target.Touch(actor.Login, now);
        foreach (var (arrangementId, lines) in touched.Where(t => t.Key != target.Id))
        {
            db.ArrangementChanges.Add(ArrangementChange.Record(arrangementId, ArrangementChangeKind.CoverageMovedOut, move.Reason,
                HistoryDetail.Serialize(lines, BillingArrangement.TextMaxLength), actor.Login, now));
            if (await db.Arrangements.FirstOrDefaultAsync(a => a.Id == arrangementId, ct) is { } source)
            {
                source.Touch(actor.Login, now);
            }
        }

        var inLines = touched.GetValueOrDefault(target.Id) ?? [];
        inLines.Add(HistoryDetail.Coverage(label, move.ItemKind, null, new CoverageSpan(from, null)));
        db.ArrangementChanges.Add(ArrangementChange.Record(target.Id, ArrangementChangeKind.CoverageMovedIn, move.Reason,
            HistoryDetail.Serialize(inLines, BillingArrangement.TextMaxLength), actor.Login, now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<MatterCoverageView>.Conflict();
        }

        await transaction.CommitAsync(ct);
        await CheckQuietlyAsync([matterId], actor.Login, ct);
        return Outcome<MatterCoverageView>.Ok(await MatterCoverageAsync(matterId, clock.Today, ct));
    }

    /// <summary>A Matter's Billing card (spec §7): per kind, the arrangement billing it in the month, and every coverage row.</summary>
    public async Task<MatterCoverageView> MatterCoverageAsync(Guid matterId, DateOnly month, CancellationToken ct)
    {
        var rows = await db.Coverage.AsNoTracking().Where(c => c.MatterId == matterId).OrderBy(c => c.ItemKind).ThenBy(c => c.FromMonth).ToListAsync(ct);

        var ids = rows.Select(r => r.ArrangementId).Distinct().ToList();
        var arrangements = await db.Arrangements.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        ArrangementRef Ref(Guid id) => arrangements.TryGetValue(id, out var a) ? new(a.Id, a.Code, a.Name, a.Active) : new(id, "", "", false);
        var kinds = Enum.GetValues<ItemKind>().Select(kind =>
        {
            var current = rows.FirstOrDefault(r => r.ItemKind == kind && r.Covers(month));
            return new KindCoverage(kind, current is null ? null : Ref(current.ArrangementId));
        }).ToList();
        var history = rows.Select(r => new MatterCoverageRow(r.Id, r.ItemKind, Ref(r.ArrangementId), r.FromMonth, r.ToMonth)).ToList();
        var issues = await db.Issues.AsNoTracking().Where(i => i.MatterId == matterId && i.Code == BillingIssue.NotCovered && i.State == BillingIssueState.Open)
            .OrderBy(i => i.Month).ThenBy(i => i.ItemKind).Select(i => new UncoveredMonth(i.ItemKind, i.Month, i.Items)).ToListAsync(ct);
        return new MatterCoverageView(matterId, Months.Start(month), kinds, history, issues);
    }

    /// <summary>Deactivate (spec §2 rule 9): coverage ends at <paramref name="lastMonth"/>; rows starting after it are removed.</summary>
    public async Task<Outcome<ArrangementView>> DeactivateAsync(Guid id, DateOnly lastMonth, string? reason, Actor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Outcome<ArrangementView>.Invalid("reason", "reason-required", "Say why the arrangement is deactivated.");
        }

        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (arrangement is null)
        {
            return Outcome<ArrangementView>.Missing();
        }

        if (!arrangement.Active)
        {
            return Outcome<ArrangementView>.Invalid("status", "already-inactive", "The arrangement is already inactive.");
        }

        var last = Months.Start(lastMonth);
        var matterIds = arrangement.Coverage.Select(c => c.MatterId).Distinct().ToList();
        var found = await matters.GetAsync(matterIds, ct);
        var otherRows = (await OtherCoverageAsync(matterIds, arrangement.Id, ct)).Select(o => o.Row).ToList();
        var after = arrangement.Coverage.Where(c => c.FromMonth <= last)
            .Select(c => (c.MatterId, c.ItemKind, c.FromMonth, c.ToMonth is { } t && t <= last ? t : (DateOnly?)last))
            .Concat(otherRows.Select(o => (o.MatterId, o.ItemKind, o.FromMonth, o.ToMonth))).ToList();
        if (LastCoverageRemoved(matterIds, after, found, "lastMonth") is { } lastRow)
        {
            return Outcome<ArrangementView>.Invalid([lastRow]);
        }

        if (await LeftUncoveredAsync(matterIds, arrangement.Coverage.Concat(otherRows).ToList(), after, found, ct) is { } uncovered)
        {
            return Outcome<ArrangementView>.Invalid([uncovered with { Path = "lastMonth" }]);
        }

        var before = CoverageLine.Of(arrangement.Coverage, found);
        foreach (var row in arrangement.Coverage.ToList())
        {
            if (row.FromMonth > last)
            {
                arrangement.RemoveCoverage(row);
                db.Coverage.Remove(row);
            }
            else if (row.ToMonth is null || row.ToMonth > last)
            {
                row.EndAt(last);
            }
        }

        arrangement.Deactivate(reason.Trim(), actor.Login, clock.Now);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Deactivated, reason,
            HistoryDetail.Serialize([.. HistoryDetail.CoverageDiff(before, CoverageLine.Of(arrangement.Coverage, found))], BillingArrangement.TextMaxLength),
            actor.Login, clock.Now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ArrangementView>.Conflict();
        }
        return Outcome<ArrangementView>.Ok(await ViewAsync(arrangement, ct));
    }

    public async Task<Outcome<ArrangementView>> ActivateAsync(Guid id, string? reason, Actor actor, CancellationToken ct)
    {
        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (arrangement is null)
        {
            return Outcome<ArrangementView>.Missing();
        }

        if (arrangement.Active)
        {
            return Outcome<ArrangementView>.Invalid("status", "already-active", "The arrangement is already active.");
        }

        arrangement.Activate(actor.Login, clock.Now);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Activated, reason, null, actor.Login, clock.Now));
        await db.SaveChangesAsync(ct);
        return Outcome<ArrangementView>.Ok(await ViewAsync(arrangement, ct));
    }

    public async Task<IReadOnlyList<ArrangementChange>> HistoryAsync(Guid id, CancellationToken ct) =>
        await db.ArrangementChanges.AsNoTracking().Where(c => c.ArrangementId == id).OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id).ToListAsync(ct);

    /// <summary>
    /// Persons to choose as a Payor (any Person not merged; spec §1.2), by name or CPF/CNPJ. A CPF is masked unless the User may
    /// export full CPFs (ADR-0036 §8 amendment); a CNPJ is public company data and never masked.
    /// </summary>
    public async Task<IReadOnlyList<PayorCandidate>> PayorCandidatesAsync(string search, Actor actor, CancellationToken ct)
    {
        var found = await persons.SearchAsync(search, 10, ct);
        var addresses = await persons.AddressesAsync(found.Select(p => p.Id).ToList(), ct);
        var full = actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.ClientsExportTaxIds);
        return found.Select(p => new PayorCandidate(p.Id, p.Name, p.Kind, full ? p.TaxId : MaskCpf(p.TaxId), addresses.GetValueOrDefault(p.Id) ?? [])).ToList();
    }

    /// <summary>***.456.789-** for a CPF; anything else as it is (the same rule as the Clients export).</summary>
    internal static string? MaskCpf(string? taxId) =>
        taxId is { Length: 11 } cpf && cpf.All(char.IsAsciiDigit) ? $"***.{cpf[3..6]}.{cpf[6..9]}-**" : taxId;

    /// <summary>
    /// The unbilled work that the coverage <paramref name="before"/> bills and <paramref name="after"/> (every arrangement's rows
    /// for these Matters once the change is made) would leave without an arrangement; null when there is none.
    /// </summary>
    private async Task<FieldProblem?> LeftUncoveredAsync(
        IReadOnlyCollection<Guid> matterIds, IReadOnlyList<BillingCoverage> before, IReadOnlyList<(Guid MatterId, ItemKind Kind, DateOnly From, DateOnly? To)> after,
        IReadOnlyDictionary<Guid, MatterSummary> found, CancellationToken ct)
    {
        var left = new List<string>();
        var codes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var u in await work.UnbilledMonthsAsync(matterIds, ct))
        {
            if (!Enum.TryParse<ItemKind>(u.Kind, out var kind))
            {
                continue;
            }

            var month = Months.Start(u.Month);
            var wasCovered = before.Any(r => r.MatterId == u.MatterId && r.ItemKind == kind && r.Covers(month));
            var staysCovered = after.Any(r => r.MatterId == u.MatterId && r.Kind == kind && Months.Overlap(r.From, r.To, month, month));
            if (wasCovered && !staysCovered)
            {
                left.Add($"{MatterLabel(found.GetValueOrDefault(u.MatterId), u.MatterId)} {kind} {Months.Text(month)} ({u.Items})");
                codes.Add(MatterLabel(found.GetValueOrDefault(u.MatterId), u.MatterId));
            }
        }

        return left.Count == 0
            ? null
            : new FieldProblem("coverage", "would-leave-items-uncovered",
                "This change would leave unbilled items without a Billing Arrangement: " + string.Join("; ", left.Take(20)) + (left.Count > 20 ? "; …" : "")
                + ". Cover them with another arrangement first (Change arrangement on the Matter), or keep them here.",
                new Dictionary<string, string> { ["matters"] = string.Join(", ", codes.Take(20)) + (codes.Count > 20 ? ", …" : "") });
    }

    /// <summary>The coverage is saved; its "not covered" issues are settled now if possible, else by the nightly check.</summary>
    private async Task CheckQuietlyAsync(IReadOnlyCollection<Guid> matterIds, string user, CancellationToken ct)
    {
        try
        {
            await coverageCheck.CheckAsync(matterIds, user, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogCheckFailed(logger, e);
        }
    }

    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Error, Message = "The Coverage Check after a coverage change failed; the nightly check repeats it")]
    private static partial void LogCheckFailed(Microsoft.Extensions.Logging.ILogger logger, Exception exception);

    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Warning, Message = "Payors of Billing Arrangement {Id} were still on a merged Person; moved to the kept one")]
    private static partial void LogMergedPayorsRepaired(Microsoft.Extensions.Logging.ILogger logger, Guid id);

    /// <summary>The Matters this change would leave with no coverage row at all (refused: a Matter always keeps at least one).</summary>
    private static FieldProblem? LastCoverageRemoved(
        IReadOnlyCollection<Guid> matterIds, IReadOnlyList<(Guid MatterId, ItemKind Kind, DateOnly From, DateOnly? To)> after,
        IReadOnlyDictionary<Guid, MatterSummary> found, string path)
    {
        var left = matterIds.Where(id => !after.Any(r => r.MatterId == id)).Select(id => MatterLabel(found.GetValueOrDefault(id), id)).ToList();
        return left.Count == 0
            ? null
            : new FieldProblem(path, "last-coverage", "A Matter must keep at least one coverage row (it can be ended, not removed): " + string.Join(", ", left.Take(20)) + ".",
                new Dictionary<string, string> { ["matters"] = string.Join(", ", left.Take(20)) });
    }

    internal const string CodeCounter = "arrangement";

    private static string PayorsKey(IEnumerable<ArrangementPayor> payors) =>
        string.Join(';', payors.OrderBy(p => p.PersonId).Select(p => $"{p.PersonId}/{p.AddressId}/{p.Share.ToString(CultureInfo.InvariantCulture)}/{p.PoNumber}"));

    internal static string LockKey(Guid matterId) => $"coverage:{matterId}";

    private async Task<List<(BillingArrangement Arrangement, BillingCoverage Row)>> OtherCoverageAsync(IReadOnlyList<Guid> matterIds, Guid exceptArrangementId, CancellationToken ct)
    {
        var rows = new List<BillingCoverage>();
        foreach (var chunk in matterIds.Chunk(500))
        {
            rows.AddRange(await db.Coverage.AsNoTracking().Where(c => chunk.Contains(c.MatterId) && c.ArrangementId != exceptArrangementId).ToListAsync(ct));
        }

        var ids = rows.Select(r => r.ArrangementId).Distinct().ToList();
        var arrangements = await db.Arrangements.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        return rows.Select(r => (arrangements[r.ArrangementId], r)).ToList();
    }

    private static FieldProblem OverlapProblem(string path, BillingArrangement other, BillingCoverage row, DateOnly from)
    {
        var start = Months.Start(from) > row.FromMonth ? Months.Start(from) : row.FromMonth;
        var parameters = new Dictionary<string, string>
        {
            ["arrangement"] = $"{other.Code} · {other.Name}",
            ["from"] = Months.Text(row.FromMonth),
            ["first"] = Months.Text(start),
        };
        if (row.ToMonth is { } to)
        {
            parameters["until"] = Months.Text(to);
        }

        return new(path, row.ToMonth is null ? "coverage-overlap" : "coverage-overlap-until",
            $"\"{other.Code} – {other.Name}\" already bills this kind of item of this Matter from {Months.Text(row.FromMonth)}"
            + (row.ToMonth is { } t ? $" until {Months.Text(t)}" : "") + $"; the first month in both is {Months.Text(start)}.", parameters);
    }

    /// <summary>How every screen writes a Matter: its Matter Code (ADR-0049), or client code/number for a summary without one.</summary>
    internal static string MatterLabel(MatterSummary? matter, Guid id) =>
        matter is null ? id.ToString() : matter.Code.Length > 0 ? matter.Code : $"{matter.ClientCode}/{matter.Number}";

    private static void Note(Dictionary<Guid, List<System.Text.Json.Nodes.JsonObject>> notes, Guid arrangementId, System.Text.Json.Nodes.JsonObject line) =>
        (notes.TryGetValue(arrangementId, out var list) ? list : notes[arrangementId] = []).Add(line);

    private async Task<List<FieldProblem>> ValidateAsync(Guid clientId, Guid? arrangementId, ArrangementData data, IReadOnlyList<PayorData> payors, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var name = BillingArrangement.Normalize(data.Name ?? "");
        if (name.Length == 0)
        {
            problems.Add(new("name", "required", "The name is required."));
        }
        else if (name.Length > BillingArrangement.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {BillingArrangement.NameMaxLength} characters."));
        }
        else
        {
            var key = name.ToLowerInvariant();
            if (await db.Arrangements.AnyAsync(a => a.ClientId == clientId && a.NameKey == key && a.Id != arrangementId, ct))
            {
                problems.Add(new("name", "duplicate-name", "This Client already has a Billing Arrangement with this name."));
            }
        }

        if (data.FeeTypeId is not { } feeTypeId)
        {
            problems.Add(new("feeTypeId", "required", "Choose the Fee Type."));
        }
        else if (await db.FeeTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == feeTypeId, ct) is not { } feeType)
        {
            problems.Add(new("feeTypeId", "not-found", "This Fee Type does not exist."));
        }
        else if (!feeType.Active && !await db.Arrangements.AnyAsync(a => a.Id == arrangementId && a.FeeTypeId == feeTypeId, ct))
        {
            problems.Add(new("feeTypeId", "fee-type-inactive", "This Fee Type is inactive and can't be chosen."));
        }

        var currency = data.Currency?.Trim() ?? "";
        if (currency.Length != 3 || !currency.All(char.IsAsciiLetter))
        {
            problems.Add(new("currency", "invalid-currency", "Use the currency's three-letter code, for example BRL or USD."));
        }

        if (!BillingArrangement.Languages.Contains(data.InvoiceLanguage))
        {
            problems.Add(new("invoiceLanguage", "invalid-language", "Choose Portuguese, English or Spanish."));
        }

        if (data.CoverLetterLanguage is { } letter && !BillingArrangement.Languages.Contains(letter))
        {
            problems.Add(new("coverLetterLanguage", "invalid-language", "Choose Portuguese, English or Spanish."));
        }

        foreach (var (path, text) in new[] { ("narrative", data.Narrative), ("notes", data.Notes) })
        {
            if (text is not null && text.Trim().Length > BillingArrangement.TextMaxLength)
            {
                problems.Add(new(path, "too-long", $"At most {BillingArrangement.TextMaxLength} characters."));
            }
        }

        problems.AddRange(await ValidatePayorsAsync(payors, ct));
        return problems;
    }

    /// <summary>Spec §2 rule 8, on every save: each Person once, shares more than 0 with two decimals adding up to exactly 100.00.</summary>
    private async Task<IEnumerable<FieldProblem>> ValidatePayorsAsync(IReadOnlyList<PayorData> payors, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        if (payors.Count == 0)
        {
            problems.Add(new("payors", "required", "An arrangement needs at least one Payor."));
            return problems;
        }

        var ids = payors.Select(p => p.PersonId).Distinct().ToList();
        var people = await persons.GetAsync(ids, ct);
        var addresses = await persons.AddressesAsync(ids, ct);
        for (var i = 0; i < payors.Count; i++)
        {
            var payor = payors[i];
            if (!people.TryGetValue(payor.PersonId, out var person))
            {
                problems.Add(new($"payors[{i}].personId", "not-found", "This Person does not exist."));
            }
            else if (person.MergedIntoId is not null)
            {
                problems.Add(new($"payors[{i}].personId", "merged-person", "This Person was merged into another; choose the kept Person."));
            }
            else if (payor.AddressId is { } addressId && (addresses.GetValueOrDefault(payor.PersonId) ?? []).All(a => a.Id != addressId))
            {
                problems.Add(new($"payors[{i}].addressId", "not-found", "The address must be one of the Payor's addresses."));
            }

            if (payor.Share <= 0 || payor.Share > 100 || decimal.Round(payor.Share, 2) != payor.Share)
            {
                problems.Add(new($"payors[{i}].share", "invalid-share", "The share must be more than 0 and at most 100, with up to two decimals."));
            }

            if (payor.PoNumber is { } po && po.Trim().Length > ArrangementPayor.PoNumberMaxLength)
            {
                problems.Add(new($"payors[{i}].poNumber", "too-long", $"At most {ArrangementPayor.PoNumberMaxLength} characters."));
            }

            if (payors.Take(i).Any(p => p.PersonId == payor.PersonId))
            {
                problems.Add(new($"payors[{i}].personId", "payor-duplicate", "This Person is already a Payor of the arrangement."));
            }
        }

        var total = payors.Sum(p => p.Share);
        if (problems.Count == 0 && total != 100m)
        {
            problems.Add(new("payors", "payor-shares-not-100", $"The Payors' shares add up to {total.ToString("0.00", CultureInfo.InvariantCulture)}%; they must add up to 100%."));
        }

        return problems;
    }

    /// <summary>A Payor sent without an address is billed at its Person's main address (if it has one).</summary>
    private async Task<IReadOnlyList<PayorData>> WithMainAddressesAsync(IReadOnlyList<PayorData> payors, CancellationToken ct)
    {
        payors = payors.Select(p => p with { PoNumber = string.IsNullOrWhiteSpace(p.PoNumber) ? null : p.PoNumber.Trim() }).ToList();
        var missing = payors.Where(p => p.AddressId is null).Select(p => p.PersonId).Distinct().ToList();
        if (missing.Count == 0)
        {
            return payors;
        }

        var addresses = await persons.AddressesAsync(missing, ct);
        return payors.Select(p => p.AddressId is null && (addresses.GetValueOrDefault(p.PersonId) ?? []).FirstOrDefault(a => a.Main) is { } main
            ? p with { AddressId = main.Id }
            : p).ToList();
    }

    /// <summary>What is missing for the arrangement to bill (spec §2 rule 7), as codes the screen explains.</summary>
    internal static IReadOnlyList<string> Missing(BillingArrangement a, FeeType? feeType, DateOnly today)
    {
        var missing = new List<string>();
        if (!a.Coverage.Any(c => c.Covers(today)))
        {
            missing.Add("coverage");
        }

        if (a.Payors.Count == 0 || a.Payors.Sum(p => p.Share) != 100m)
        {
            missing.Add("payors");
        }

        switch (feeType?.Method)
        {
            case null:
                missing.Add("fee-type");
                break;
            case BillingMethod.HourlyOverallCap:
                missing.Add("overall-cap");
                break;
            case BillingMethod.HourlyInvoiceCap:
                missing.Add("invoice-cap");
                break;
            case BillingMethod.FixedInstalments or BillingMethod.MinimumValue:
                missing.Add("fixed-fee");
                break;
            case BillingMethod.Mixed:
                missing.Add("fixed-fee");
                missing.Add("excess-terms");
                break;
        }

        return missing;
    }

    private async Task<IReadOnlyList<ArrangementSummary>> SummariesAsync(IReadOnlyList<BillingArrangement> rows, CancellationToken ct)
    {
        var clientInfo = await clients.GetAsync(rows.Select(r => r.ClientId).Distinct().ToList(), ct);
        var feeTypeIds = rows.Select(r => r.FeeTypeId).OfType<Guid>().Distinct().ToList();
        var feeTypes = await db.FeeTypes.AsNoTracking().Where(t => feeTypeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        var today = clock.Today;
        return rows.Select(a =>
        {
            var feeType = a.FeeTypeId is { } f ? feeTypes.GetValueOrDefault(f) : null;
            var missing = Missing(a, feeType, today);
            var client = clientInfo.GetValueOrDefault(a.ClientId);
            return new ArrangementSummary(
                a.Id, a.Code, a.Name, new ClientRef(a.ClientId, client?.Code ?? "", client?.Name ?? ""), feeType is null ? null : FeeTypeRef.From(feeType),
                a.Currency, a.Active, StatusOf(a, missing), missing, a.Coverage.Where(c => c.Covers(today)).Select(c => c.MatterId).Distinct().Count(),
                a.Version, a.UpdatedAt);
        }).ToList();
    }

    private static ArrangementStatus StatusOf(BillingArrangement a, IReadOnlyList<string> missing) =>
        !a.Active ? ArrangementStatus.Inactive : missing.Count == 0 ? ArrangementStatus.Ready : ArrangementStatus.Incomplete;

    private async Task<ArrangementView> ViewAsync(BillingArrangement a, CancellationToken ct)
    {
        var client = (await clients.GetAsync([a.ClientId], ct)).GetValueOrDefault(a.ClientId);
        var feeType = a.FeeTypeId is { } f ? await db.FeeTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == f, ct) : null;
        var personIds = a.Payors.Select(p => p.PersonId).ToList();
        var people = await persons.GetAsync(personIds, ct);
        var addresses = await persons.AddressesAsync(personIds, ct);
        var found = await matters.GetAsync(a.Coverage.Select(c => c.MatterId).Distinct().ToList(), ct);
        var missing = Missing(a, feeType, clock.Today);
        return new ArrangementView(
            a.Id, a.Version, a.Code, a.Name, new ClientRef(a.ClientId, client?.Code ?? "", client?.Name ?? ""), client?.PersonId,
            feeType is null ? null : FeeTypeRef.From(feeType), a.Currency, a.InvoiceLanguage, a.CoverLetterLanguage, a.Narrative, a.Notes,
            a.Active, a.InactiveReason, StatusOf(a, missing), missing,
            a.Payors.Select(p => new PayorView(
                p.Id, p.PersonId, people.GetValueOrDefault(p.PersonId)?.Name, p.AddressId,
                (addresses.GetValueOrDefault(p.PersonId) ?? []).FirstOrDefault(x => x.Id == p.AddressId)?.Label, p.Share, p.PoNumber,
                addresses.GetValueOrDefault(p.PersonId) ?? [])).ToList(),
            a.Coverage.OrderBy(c => found.GetValueOrDefault(c.MatterId)?.Number.PadLeft(10, '0')).ThenBy(c => c.ItemKind).ThenBy(c => c.FromMonth)
                .Select(c => new CoverageView(c.Id, c.MatterId, found.GetValueOrDefault(c.MatterId)?.Number, found.GetValueOrDefault(c.MatterId)?.Title,
                    c.ItemKind, c.FromMonth, c.ToMonth, c.Covers(clock.Today), found.TryGetValue(c.MatterId, out var m) ? MatterLabel(m, c.MatterId) : null)).ToList(),
            a.LegacyId, a.CreatedBy, a.CreatedAt, a.UpdatedBy, a.UpdatedAt);
    }

    /// <summary>The fields history compares, keyed as the screen translates them, and the Payors.</summary>
    private async Task<(Dictionary<string, string> Fields, List<PayorLine> Payors)> DescribeAsync(BillingArrangement a, CancellationToken ct)
    {
        var feeType = a.FeeTypeId is { } f ? await db.FeeTypes.AsNoTracking().Where(t => t.Id == f).Select(t => t.Code).FirstOrDefaultAsync(ct) : null;
        var names = await persons.GetAsync(a.Payors.Select(p => p.PersonId).ToList(), ct);
        var fields = new Dictionary<string, string>
        {
            ["name"] = a.Name,
            ["feeType"] = feeType ?? "",
            ["currency"] = a.Currency,
            ["invoiceLanguage"] = a.InvoiceLanguage,
            ["coverLetterLanguage"] = a.CoverLetterLanguage ?? "",
            ["narrative"] = a.Narrative ?? "",
            ["notes"] = a.Notes ?? "",
        };
        return (fields, a.Payors.Select(p => new PayorLine(names.GetValueOrDefault(p.PersonId)?.Name ?? p.PersonId.ToString(), p.Share, p.PoNumber)).ToList());
    }

    private static List<System.Text.Json.Nodes.JsonObject> Diff(
        (Dictionary<string, string> Fields, List<PayorLine> Payors) before, (Dictionary<string, string> Fields, List<PayorLine> Payors) after)
    {
        var items = before.Fields.Where(b => after.Fields[b.Key] != b.Value).Select(b => HistoryDetail.Field(b.Key, b.Value, after.Fields[b.Key])).ToList();
        if (!before.Payors.SequenceEqual(after.Payors))
        {
            items.Add(HistoryDetail.Payors(before.Payors, after.Payors));
        }

        return items;
    }
}

/// <param name="Ids">Only these arrangements (a filter's chips, resolved by id; at most 100).</param>
public sealed record ArrangementQuery(
    Guid? ClientId, Guid? FeeTypeId, Guid? MatterId, string? Search, ArrangementStatus? Status, int Page, int PageSize, IReadOnlyList<Guid>? Ids = null);

public sealed record ArrangementCounts(int Ready, int Incomplete, int Inactive, int All);

public sealed record ArrangementPage(IReadOnlyList<ArrangementSummary> Items, int Total, int Page, int PageSize, ArrangementCounts Counts);

public sealed record ClientRef(Guid Id, string Code, string Name);

public sealed record FeeTypeRef(Guid Id, string Code, string Name, string? NameEn, string? NameEs, BillingMethod Method, bool Active)
{
    public static FeeTypeRef From(FeeType t) => new(t.Id, t.Code, t.Name, t.NameEn, t.NameEs, t.Method, t.Active);
}

public sealed record ArrangementSummary(
    Guid Id, string Code, string Name, ClientRef Client, FeeTypeRef? FeeType, string Currency, bool Active, ArrangementStatus Status,
    IReadOnlyList<string> Missing, int Matters, int Version, DateTimeOffset UpdatedAt);

public sealed record PayorView(
    Guid Id, Guid PersonId, string? PersonName, Guid? AddressId, string? AddressLabel, decimal Share, string? PoNumber, IReadOnlyList<PersonAddressSummary> Addresses);

/// <summary>A coverage row; <paramref name="MatterCode"/> is how screens write the Matter (ADR-0049).</summary>
public sealed record CoverageView(Guid Id, Guid MatterId, string? MatterNumber, string? MatterTitle, ItemKind ItemKind, DateOnly FromMonth, DateOnly? ToMonth, bool InForce,
    string? MatterCode = null);

public sealed record ArrangementView(
    Guid Id, int Version, string Code, string Name, ClientRef Client, Guid? ClientPersonId, FeeTypeRef? FeeType, string Currency, string InvoiceLanguage,
    string? CoverLetterLanguage, string? Narrative, string? Notes, bool Active, string? InactiveReason, ArrangementStatus Status, IReadOnlyList<string> Missing,
    IReadOnlyList<PayorView> Payors, IReadOnlyList<CoverageView> Coverage, string? LegacyId, string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy,
    DateTimeOffset UpdatedAt);

public sealed record CoverageInput(Guid MatterId, ItemKind ItemKind, DateOnly FromMonth, DateOnly? ToMonth);

public sealed record MoveCoverage(ItemKind ItemKind, Guid ArrangementId, DateOnly FromMonth, string? Reason);

public sealed record ArrangementRef(Guid Id, string Code, string Name, bool Active);

public sealed record KindCoverage(ItemKind ItemKind, ArrangementRef? Arrangement);

public sealed record MatterCoverageRow(Guid Id, ItemKind ItemKind, ArrangementRef Arrangement, DateOnly FromMonth, DateOnly? ToMonth);

public sealed record MatterCoverageView(
    Guid MatterId, DateOnly Month, IReadOnlyList<KindCoverage> Kinds, IReadOnlyList<MatterCoverageRow> Rows, IReadOnlyList<UncoveredMonth> Uncovered);

/// <summary>An open "not covered" Billing Issue of the Matter: unbilled items of a kind in a month that no arrangement bills.</summary>
public sealed record UncoveredMonth(ItemKind ItemKind, DateOnly Month, int Items);

public sealed record PayorCandidate(Guid Id, string Name, string Kind, string? TaxId, IReadOnlyList<PersonAddressSummary> Addresses);
