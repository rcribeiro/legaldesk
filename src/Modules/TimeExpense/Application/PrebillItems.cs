using System.Data.Common;
using System.Linq.Expressions;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Time Entries for Pre-bill units (docs/specs/prebill-emission.md §3.7). Each call works on a context of its own enlisted in the
/// caller's connection and transaction, so Billing's unit commits the Pre-bill and the entries' flag together (ADR-0047 §3, §7).
/// Reads and writes are set-based: pages by keyset over <c>(matter_id, worked_on, id)</c>, served by the <c>(matter_id, worked_on)</c>
/// index, Matters OR-ed 100 at a time; links and unlinks in IN lists of 500 (Oracle's limit is 1,000).
/// </summary>
internal sealed class PrebillItems(
    TimeExpenseDbContext db, LegalDesk.Platform.Configuration.Contracts.ITenantSettings settings, LegalDesk.Modules.Legal.Contracts.IPersonDirectory persons)
    : IPrebillItems
{
    public const int MattersPerQuery = 100;
    public const int MaxPageSize = 5_000;

    /// <summary>The set-based statements of a whole unit (a million entries at the target) run in the worker, under the job's timeout.</summary>
    public static readonly TimeSpan StagedStatementTimeout = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyList<PrebillTimeItem>> PageTimeAsync(
        IReadOnlyList<MatterDays> ranges, PrebillTimeCursor? after, int pageSize, DbTransaction? transaction, CancellationToken ct,
        IReadOnlyList<MatterDays>? deferred = null, DateOnly deferredBy = default)
    {
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var page = new List<PrebillTimeItem>(Math.Min(pageSize, 500));
        if (ranges.Count == 0 && deferred is not { Count: > 0 })
        {
            return page;
        }

        await using var context = await EnlistAsync(transaction, ct);
        // One entry per Matter (a Matter may have several ranges), in the caller's order, 100 Matters per query. Matters are compared
        // in the database's own order inside a query, so the keyset holds within the chunk the cursor is in.
        var matters = ranges.Select(r => (Range: r, Deferred: false)).Concat((deferred ?? []).Select(r => (Range: r, Deferred: true)))
            .GroupBy(r => r.Range.MatterId).Select(g => g.ToList()).ToList();
        var start = 0;
        if (after is not null)
        {
            var index = matters.FindIndex(g => g[0].Range.MatterId == after.MatterId);
            start = index < 0 ? matters.Count : index / MattersPerQuery * MattersPerQuery;
        }

        for (var chunkStart = start; chunkStart < matters.Count && page.Count < pageSize; chunkStart += MattersPerQuery)
        {
            var chunk = matters.Skip(chunkStart).Take(MattersPerQuery).SelectMany(g => g).ToList();
            var query = Selectable(context).Where(InRanges(chunk, deferredBy));
            if (after is { } c && chunkStart == start)
            {
                query = query.Where(e => e.MatterId.CompareTo(c.MatterId) > 0
                    || (e.MatterId == c.MatterId && (e.WorkedOn > c.WorkedOn || (e.WorkedOn == c.WorkedOn && e.Id.CompareTo(c.Id) > 0))));
            }

            var rows = await query.OrderBy(e => e.MatterId).ThenBy(e => e.WorkedOn).ThenBy(e => e.Id)
                .Take(pageSize - page.Count)
                .Select(e => new { e.Id, e.MatterId, e.WorkedOn, e.WorkedMinutes, e.BillableMinutesSet, e.ProfessionalId, e.BilledAsProfessionalId, e.ApprovalStatus, e.Version, e.BillingReviewStatus, e.DeferredUntil, e.ActivityTypeId, e.ProductiveMinutesSet })
                .ToListAsync(ct);
            page.AddRange(rows.Select(r => new PrebillTimeItem(
                r.Id, r.MatterId, r.WorkedOn, r.BillableMinutesSet ?? r.WorkedMinutes, r.ProfessionalId, r.BilledAsProfessionalId, r.ApprovalStatus.ToString(), r.Version, r.BillingReviewStatus.ToString(), r.DeferredUntil,
                r.WorkedMinutes, r.ActivityTypeId, r.ProductiveMinutesSet ?? r.WorkedMinutes)));
        }

        return page;
    }

    public async Task LinkAsync(IReadOnlyList<PrebillItemVersion> items, DbTransaction transaction, CancellationToken ct)
    {
        await using var context = await EnlistAsync(transaction, ct);
        foreach (var chunk in items.Chunk(QueryableIn.ChunkSize))
        {
            var ids = chunk.Select(i => i.Id).ToList();
            // The update takes each row's lock; only entries still free are taken. Then the versions show whether anything was
            // edited after the unit read it (the update itself added one).
            var linked = await context.TimeEntries
                .Where(e => ids.Contains(e.Id) && !e.OnPreBill && e.BillingStatus == BillingStatus.Unbilled && !e.FixedFeeReviewed)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.OnPreBill, true).SetProperty(e => e.Version, e => e.Version + 1), ct);
            if (linked != chunk.Length)
            {
                throw new PrebillItemsChangedException(chunk.Length, linked);
            }

            var versions = await context.TimeEntries.AsNoTracking().Where(e => ids.Contains(e.Id)).Select(e => new { e.Id, e.Version }).ToDictionaryAsync(e => e.Id, e => e.Version, ct);
            var unchanged = chunk.Count(i => versions.TryGetValue(i.Id, out var v) && v == i.Version + 1);
            if (unchanged != chunk.Length)
            {
                throw new PrebillItemsChangedException(chunk.Length, unchanged);
            }
        }
    }

    public async Task<IReadOnlyDictionary<Guid, PrebillTimeText>> TextsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var texts = new Dictionary<Guid, PrebillTimeText>(ids.Count);
        foreach (var chunk in ids.Distinct().Chunk(500))
        {
            foreach (var r in await db.TimeEntries.AsNoTracking().Where(e => chunk.Contains(e.Id))
                .Join(db.ActivityTypes, e => e.ActivityTypeId, a => a.Id, (e, a) => new
                {
                    e.Id,
                    e.Narrative,
                    Activity = a.Name,
                    a.ZeroesBillableTime,
                    e.MatterId,
                    e.ProfessionalId,
                    e.BilledAsProfessionalId,
                    e.WorkedOn,
                    e.ActivityTypeId,
                    e.WorkedMinutes,
                    e.BillableMinutesSet,
                    e.ProductiveMinutesSet,
                    e.Billable,
                    e.ApprovalStatus,
                    e.BillingReviewStatus,
                    e.Version,
                })
                .ToListAsync(ct))
            {
                texts[r.Id] = new PrebillTimeText(r.Narrative, r.Activity, new PrebillEntryFacts(
                    r.MatterId, r.ProfessionalId, r.BilledAsProfessionalId, r.WorkedOn, r.ActivityTypeId, r.WorkedMinutes, r.BillableMinutesSet, r.ProductiveMinutesSet,
                    r.Billable, r.Narrative, r.ApprovalStatus.ToString(), r.BillingReviewStatus.ToString(), r.Version), r.ZeroesBillableTime);
            }
        }

        return texts;
    }

    private const int NarrativeHalf = NarrativeTest.MaxIds / 2;

    public async Task<IReadOnlySet<Guid>> NarrativeMatchesAsync(IReadOnlyCollection<Guid> ids, NarrativeTest test, CancellationToken ct)
    {
        if (ids.Count > NarrativeTest.MaxIds)
        {
            throw new ArgumentOutOfRangeException(nameof(ids), ids.Count, $"At most {NarrativeTest.MaxIds} ids a call.");
        }

        if (ids.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var key = LegalDesk.Platform.Tenancy.Contracts.Lists.ListText.SearchKey(test.Text);
        Expression<Func<TimeEntry, bool>> matches = test.Operator switch
        {
            "contains" when key is not null => e => e.NarrativeSearch != null && e.NarrativeSearch.Contains(key),
            "notContains" when key is not null => e => e.NarrativeSearch == null || !e.NarrativeSearch.Contains(key),
            "empty" => e => e.NarrativeSearch == null,
            "notEmpty" => e => e.NarrativeSearch != null,
            _ => throw new ArgumentException($"'{test.Operator}' with '{test.Text}' is no Narrative test.", nameof(test)),
        };

        // One statement with the ids bound as parameters, never literals, so every chunk of every walk runs the same SQL text (no new
        // EF compilation, no hard parse on Oracle): two captured lists of exactly 500 (Oracle's IN takes at most 1,000 values), padded
        // with the empty id, which no entry has, so their size never changes the text either.
        var all = ids.Distinct().ToList();
        var first = Padded(all.Take(NarrativeHalf));
        var second = Padded(all.Skip(NarrativeHalf));
        var found = await db.TimeEntries.AsNoTracking().Where(e => first.Contains(e.Id) || second.Contains(e.Id)).Where(matches).Select(e => e.Id).ToListAsync(ct);
        return found.ToHashSet();

        static List<Guid> Padded(IEnumerable<Guid> part)
        {
            var list = part.ToList();
            list.AddRange(Enumerable.Repeat(Guid.Empty, NarrativeHalf - list.Count));
            return list;
        }
    }

    public async Task UnlinkAsync(IReadOnlyCollection<Guid> ids, DbTransaction transaction, CancellationToken ct)
    {
        await using var context = await EnlistAsync(transaction, ct);
        foreach (var chunk in ids.Distinct().Chunk(QueryableIn.ChunkSize))
        {
            var list = chunk.ToList();
            await context.TimeEntries.Where(e => list.Contains(e.Id) && e.OnPreBill)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.OnPreBill, false).SetProperty(e => e.Version, e => e.Version + 1), ct);
        }
    }

    public async Task<int> StageAsync(IReadOnlyList<MatterDays> ranges, IReadOnlyList<MatterDays> deferred, DateOnly deferredBy, DbTransaction transaction, CancellationToken ct)
    {
        await using var context = await EnlistAsync(transaction, ct);
        TimeExpenseDbContext c = context;
        c.Database.SetCommandTimeout(StagedStatementTimeout);
        await ItemStage.BeginAsync(c, ct);
        var staged = 0;
        var oracle = c.IsOracle();
        string N(string name) => oracle ? name.ToUpperInvariant() : name;

        object Day(DateOnly day) => ItemStage.Day(c, day); // text on Oracle, as the platform stores a day there
        foreach (var chunk in ranges.GroupBy(r => r.MatterId).Select(g => g.ToList()).Chunk(MattersPerQuery))
        {
            var all = chunk.SelectMany(g => g).ToList();

            // 1. The ranges, by the (matter_id, worked_on) index: billable, Unbilled, free, not locked, any deferral ended by the range's end.
            var parameters = new List<object>();
            string P(object value)
            {
                parameters.Add(value);
                return $"{{{parameters.Count - 1}}}";
            }

            var terms = all.Select(r => $"({N("e.matter_id")} = {P(r.MatterId)} AND {N("e.worked_on")} <= {P(Day(r.To))}"
                + (r.From is { } from ? $" AND {N("e.worked_on")} >= {P(Day(from))}" : "")
                + $" AND ({N("e.deferred_until")} IS NULL OR {N("e.deferred_until")} <= {P(Day(r.To))}))");
            var selectable = Selectable(N, P);
            var sql = $"INSERT INTO {N("item_stage")} ({N(ItemStage.Columns)}) {Select(c, N)} WHERE ({string.Join(" OR ", terms)}) AND {selectable}";
            staged += await c.Database.ExecuteSqlRawAsync(sql, parameters, ct); // identifiers only; every value is a parameter
        }

        // 2. The deferred entries before the ranges whose deferral ended by the batch's end (prebill-review §3.6), within the months this
        //    arrangement covers (the caller's deferred ranges), by the (matter_id, deferred_until) index; one already staged is left out
        //    (the stage's key would refuse it: a bug, never a double bill).
        foreach (var chunk in deferred.GroupBy(r => r.MatterId).Select(g => g.ToList()).Chunk(MattersPerQuery))
        {
            var (sql, parameters) = DeferredInsert(c, [.. chunk.SelectMany(g => g)], deferredBy);
            staged += await c.Database.ExecuteSqlRawAsync(sql, parameters, ct); // identifiers only; every value is a parameter
        }

        await ItemStage.AnalyzeAsync(c, ct);
        return staged;
    }

    public async Task LinkStagedAsync(int expected, DbTransaction transaction, CancellationToken ct)
    {
        await using var context = await EnlistAsync(transaction, ct);
        TimeExpenseDbContext c = context;
        c.Database.SetCommandTimeout(StagedStatementTimeout);
        string N(string name) => c.IsOracle() ? name.ToUpperInvariant() : name;
        // Only entries still free and at the staged version: each row's lock is taken by the update (spec §4 step 6).
        var sql = $"UPDATE {N("time_entry")} SET {N("on_pre_bill")} = {{0}}, {N("version")} = {N("version")} + 1 WHERE {N("id")} IN "
            + $"(SELECT {N("s.id")} FROM {N("item_stage")} s WHERE {N("s.item_version")} = {N("time_entry.version")}) "
            + $"AND {N("on_pre_bill")} = {{1}} AND {N("billing_status")} = {{2}} AND {N("reviewed")} = {{3}}";
        // Each placeholder once: Oracle binds by position.
        var linked = await c.Database.ExecuteSqlRawAsync(sql, [true, false, nameof(BillingStatus.Unbilled), false], ct);
        if (linked != expected)
        {
            throw new PrebillItemsChangedException(expected, linked);
        }
    }

    /// <summary>
    /// The deferred pickup's <c>INSERT … SELECT</c> for up to 100 Matters' ranges (StageAsync step 2), with its parameters in order.
    /// The Matters are one IN list on the deferred index's first key, so the index is read by an in-list iterator; each range's days
    /// filter the few deferred rows it returns. On Oracle that key is IX_TIME_ENTRY_DEFERRED's own expression (function-based: a query
    /// that filters by anything else never uses it); a test explains this very statement on Oracle and asserts it reads the index.
    /// </summary>
    internal static (string Sql, List<object> Parameters) DeferredInsert(TimeExpenseDbContext c, IReadOnlyList<MatterDays> ranges, DateOnly deferredBy)
    {
        var oracle = c.IsOracle();
        string N(string name) => oracle ? name.ToUpperInvariant() : name;
        object Day(DateOnly day) => ItemStage.Day(c, day);
        var parameters = new List<object>();
        string P(object value)
        {
            parameters.Add(value);
            return $"{{{parameters.Count - 1}}}";
        }

        var deferredMatter = oracle ? TimeExpenseDbContext.OracleDeferredMatter("E.") : "e.matter_id";
        var matters = string.Join(", ", ranges.Select(r => r.MatterId).Distinct().Select(m => P(m)));
        var by = P(Day(deferredBy));
        var terms = ranges.Select(r => $"({N("e.matter_id")} = {P(r.MatterId)} AND {N("e.worked_on")} <= {P(Day(r.To))}"
            + (r.From is { } from ? $" AND {N("e.worked_on")} >= {P(Day(from))}" : "") + ")");
        var selectable = Selectable(N, P);
        var sql = $"INSERT INTO {N("item_stage")} ({N(ItemStage.Columns)}) {Select(c, N)} WHERE {deferredMatter} IN ({matters}) AND {N("e.deferred_until")} <= {by}"
            + $" AND ({string.Join(" OR ", terms)}) AND {selectable} AND NOT EXISTS (SELECT 1 FROM {N("item_stage")} s WHERE {N("s.id")} = {N("e.id")})";
        return (sql, parameters);
    }

    /// <summary>The staged columns, from <c>time_entry e</c>.</summary>
    private static string Select(TimeExpenseDbContext c, Func<string, string> n) =>
        $"SELECT {n("e.id")}, {n("e.version")}, {n("e.matter_id")}, {n("e.worked_on")}, {ItemStage.MonthOf(c, n("e.worked_on"))}, {n("e.professional_id")}, {n("e.billed_as_professional_id")}, "
        + $"COALESCE({n("e.billable_minutes")}, {n("e.duration_minutes")}), {n("e.approval_status")}, {n("e.billing_review_status")}, "
        + $"CASE WHEN {n("e.deferred_until")} IS NULL THEN {(c.IsOracle() ? "0" : "false")} ELSE {(c.IsOracle() ? "1" : "true")} END, {n("e.duration_minutes")}, {n("e.activity_type_id")}, COALESCE({n("e.productive_minutes")}, {n("e.duration_minutes")}) FROM {n("time_entry")} e";

    /// <summary>The same predicate as <see cref="Selectable(TimeExpenseDbContext)"/>, in SQL with parameters.</summary>
    private static string Selectable(Func<string, string> n, Func<object, string> p) =>
        $"{n("e.billable")} = {p(true)} AND {n("e.billing_status")} = {p(nameof(BillingStatus.Unbilled))} AND {n("e.on_pre_bill")} = {p(false)} AND {n("e.reviewed")} = {p(false)}";

    public async Task<int> MarkReviewedAsync(IReadOnlyCollection<Guid> ids, string source, string user, DateTimeOffset now, DbTransaction transaction, CancellationToken ct)
    {
        await using var context = await EnlistAsync(transaction, ct);
        var marked = 0;
        foreach (var chunk in ids.Distinct().Order().Chunk(QueryableIn.ChunkSize))
        {
            var list = chunk.ToList();
            var pending = context.TimeEntries.Where(e => list.Contains(e.Id) && e.OnPreBill && e.BillingReviewStatus == BillingReviewStatus.Pending
                && e.ApprovalStatus != ApprovalStatus.Rejected);
            // Which ones, then the update with the same filter: the caller holds the section's lock, and every path that changes an
            // entry on a Pre-bill takes that lock first (§3.8.8), so the two statements see the same rows.
            var rows = await pending.AsNoTracking().OrderBy(e => e.Id).Select(e => new { e.Id, e.ApprovalStatus }).ToListAsync(ct);
            if (rows.Count == 0)
            {
                continue;
            }

            await pending.ExecuteUpdateAsync(s => s
                .SetProperty(e => e.BillingReviewStatus, BillingReviewStatus.Reviewed)
                .SetProperty(e => e.BillingReviewedBy, user)
                .SetProperty(e => e.BillingReviewedAt, now)
                .SetProperty(e => e.UpdatedBy, user)
                .SetProperty(e => e.UpdatedAt, now)
                .SetProperty(e => e.Version, e => e.Version + 1), ct);
            var changes = new[] { new FieldChange("billingReviewStatus", nameof(BillingReviewStatus.Pending), nameof(BillingReviewStatus.Reviewed)), new FieldChange("source", null, source) };
            context.Context.TimeEntryApprovalChanges.AddRange(rows.Select(r => TimeEntryApprovalChange.OfBilling(r.Id, "mark-reviewed", r.ApprovalStatus, changes, null, user, now)));
            await context.Context.SaveChangesAsync(ct);
            context.Context.ChangeTracker.Clear();
            marked += rows.Count;
        }

        return marked;
    }

    public async Task<IReadOnlyList<PrebillEditResult>> ReviewEditAsync(PrebillEdit edit, DbTransaction transaction, CancellationToken ct)
    {
        var increment = (await TimeEntryPolicy.ReadAsync(settings, ct)).IncrementMinutes;
        var justifyCuts = (await settings.GetAsync(ct)).Boolean(TimeExpenseSettings.JustifyBillableCuts);
        await using var context = await EnlistAsync(transaction, ct);
        return await PrebillEntryEdits.ApplyAsync(context.Context, edit, increment, justifyCuts, ct);
    }

    public async Task<IReadOnlyList<PrebillEntryBilling>> BillingStatesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ids.Count, 1_000);
        var states = new List<PrebillEntryBilling>(ids.Count);
        foreach (var chunk in ids.Distinct().Chunk(QueryableIn.ChunkSize))
        {
            var rows = await db.TimeEntries.AsNoTracking().Where(e => chunk.Contains(e.Id))
                .Select(e => new { e.Id, e.BillingStatus, e.InvoiceRef }).ToListAsync(ct);
            states.AddRange(rows.Select(e => new PrebillEntryBilling(e.Id, e.BillingStatus.ToString(), e.InvoiceRef)));
        }

        return states;
    }

    public async Task<IReadOnlyDictionary<Guid, PrebillTotalEditFacts>> TotalEditFactsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var facts = new Dictionary<Guid, PrebillTotalEditFacts>(ids.Count);
        foreach (var chunk in ids.Distinct().Chunk(QueryableIn.ChunkSize))
        {
            foreach (var r in await db.TimeEntries.AsNoTracking().Where(e => chunk.Contains(e.Id))
                .Join(db.ActivityTypes, e => e.ActivityTypeId, a => a.Id, (e, a) => new
                {
                    e.Id,
                    e.ProfessionalId,
                    e.BillingReviewStatus,
                    e.WorkedMinutes,
                    e.BillableMinutesSet,
                    e.Version,
                    a.ProtectedFromTotalEdit,
                    a.ZeroesBillableTime,
                })
                .ToListAsync(ct))
            {
                facts[r.Id] = new PrebillTotalEditFacts(r.Id, r.ProfessionalId, r.BillingReviewStatus.ToString(), r.WorkedMinutes, r.BillableMinutesSet ?? r.WorkedMinutes,
                    r.Version, r.ProtectedFromTotalEdit, r.ZeroesBillableTime);
            }
        }

        return facts;
    }

    public async Task<int> BillingIncrementAsync(CancellationToken ct) => (await TimeEntryPolicy.ReadAsync(settings, ct)).IncrementMinutes;

    public async Task<IReadOnlyList<PrebillActEntry>> ActEntriesAsync(long prebillNumber, string requestKey, CancellationToken ct)
    {
        // The key is per User (it holds the login) but an Idempotency-Key is unique only per Pre-bill: the rows of this Pre-bill's act
        // are those whose "prebill" change names its number (§3.8.7).
        var rows = (await db.TimeEntryApprovalChanges.AsNoTracking()
            .Where(c => c.RequestKey == requestKey && c.Kind == ReviewKind.Prebill)
            .Select(c => new { c.Id, c.TimeEntryId, c.Changes, c.ChangedAt })
            .ToListAsync(ct)).Where(r => PrebillOf(r.Changes) == prebillNumber).ToList();
        if (rows.Count == 0)
        {
            return [];
        }

        // A later history row of the same entry (any kind, any act but this one) means a later act changed it: the undo is refused (§3.8.7).
        var since = rows.Min(r => r.ChangedAt);
        var own = rows.Select(r => r.Id).ToHashSet();
        var later = new HashSet<Guid>();
        foreach (var chunk in rows.Select(r => r.TimeEntryId).Distinct().Chunk(QueryableIn.ChunkSize))
        {
            var acted = rows.Where(r => chunk.Contains(r.TimeEntryId)).ToDictionary(r => r.TimeEntryId, r => r.ChangedAt);
            foreach (var c in await db.TimeEntryApprovalChanges.AsNoTracking()
                .Where(c => chunk.Contains(c.TimeEntryId) && c.ChangedAt >= since)
                .Select(c => new { c.Id, c.TimeEntryId, c.ChangedAt }).ToListAsync(ct))
            {
                if (!own.Contains(c.Id) && c.ChangedAt >= acted[c.TimeEntryId])
                {
                    later.Add(c.TimeEntryId);
                }
            }
        }

        return [.. rows.Select(r =>
        {
            var (before, after) = MinutesChange(r.Changes);
            return new PrebillActEntry(r.TimeEntryId, before, after, later.Contains(r.TimeEntryId));
        })];
    }

    public async Task<PrebillEntryHistory> HistoryAsync(Guid entryId, PrebillHistoryCursor? after, int pageSize, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, PrebillEntryHistory.MaxPage);
        var query = db.TimeEntryApprovalChanges.AsNoTracking().Where(c => c.TimeEntryId == entryId);
        if (after is { } a)
        {
            query = query.Where(c => c.ChangedAt < a.At || (c.ChangedAt == a.At && c.Id.CompareTo(a.Id) < 0));
        }

        var rows = await query.OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id).Take(pageSize + 1)
            .Select(c => new { c.Id, c.Kind, c.Action, c.Status, c.Reasons, c.Text, c.ChangedBy, c.ChangedAt, c.Changes })
            .ToListAsync(ct);
        var more = rows.Count > pageSize;
        var page = rows.Take(pageSize).Select(r =>
            new PrebillEntryHistoryRow(r.Id, r.Kind.ToString(), r.Action, r.Status.ToString(), r.Reasons, r.Text, r.ChangedBy, r.ChangedAt, r.Changes)).ToList();

        // The Activity Types the page names (before or after a change of type): their names, one query only when there is one.
        var typeIds = page.SelectMany(r => IdsOf(r.Changes, PrebillRestoreFields.ActivityType)).Distinct().ToList();
        var names = typeIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.ActivityTypes.AsNoTracking().Where(t => typeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        // Who the page names, in one query: the billed-as Professionals of its changes and the Professionals of the Users who made
        // them (by sign-in name); then their Persons' names (Legal), one query, only for those without a display name.
        var professionalIds = page.SelectMany(r => IdsOf(r.Changes, PrebillRestoreFields.BilledAs)).Distinct().ToList();
        var logins = page.Select(r => Professional.NormalizeLogin(r.ChangedBy)).OfType<string>().Distinct().ToList();
        var found = await db.Professionals.AsNoTracking()
            .Where(p => professionalIds.Contains(p.Id) || (p.Login != null && logins.Contains(p.Login)))
            .Select(p => new { p.Id, p.Login, p.Initials, p.DisplayName, p.PersonId }).ToListAsync(ct);
        var unnamed = found.Where(p => p.DisplayName == null).Select(p => p.PersonId).Distinct().ToList();
        var people = unnamed.Count == 0 ? new Dictionary<Guid, LegalDesk.Modules.Legal.Contracts.PersonSummary>() : await persons.GetAsync(unnamed, ct);
        string NameOf(Guid personId, string? displayName, string initials) => displayName ?? people.GetValueOrDefault(personId)?.Name ?? initials;
        var professionalNames = found.Where(p => professionalIds.Contains(p.Id))
            .ToDictionary(p => p.Id, p => $"{p.Initials} · {NameOf(p.PersonId, p.DisplayName, p.Initials)}");
        var userNames = found.Where(p => p.Login != null && logins.Contains(p.Login))
            .GroupBy(p => p.Login!).ToDictionary(g => g.Key, g => NameOf(g.First().PersonId, g.First().DisplayName, g.First().Initials), StringComparer.Ordinal);
        return new PrebillEntryHistory(page, more, names, professionalNames, userNames);
    }

    /// <summary>The ids a history row's change of <paramref name="field"/> names, before and after.</summary>
    private static IEnumerable<Guid> IdsOf(string? changes, string field)
    {
        if (changes is null)
        {
            yield break;
        }

        using var json = System.Text.Json.JsonDocument.Parse(changes);
        var found = new List<Guid>(2);
        foreach (var change in json.RootElement.EnumerateArray())
        {
            if (change.TryGetProperty("field", out var f) && f.GetString() == field)
            {
                foreach (var side in new[] { "before", "after" })
                {
                    if (change.TryGetProperty(side, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String && v.TryGetGuid(out var id))
                    {
                        found.Add(id);
                    }
                }
            }
        }

        foreach (var id in found)
        {
            yield return id;
        }
    }

    /// <summary>The Pre-bill number a <see cref="ReviewKind.Prebill"/> history row names (its <c>prebill</c> change); null when none.</summary>
    private static long? PrebillOf(string? changes)
    {
        if (changes is null)
        {
            return null;
        }

        using var json = System.Text.Json.JsonDocument.Parse(changes);
        foreach (var change in json.RootElement.EnumerateArray())
        {
            if (change.GetProperty("field").GetString() == "prebill" && change.GetProperty("after") is { ValueKind: System.Text.Json.JsonValueKind.Number } after)
            {
                return after.GetInt64();
            }
        }

        return null;
    }

    /// <summary>The <c>billableMinutes</c> change of a history row's changes (<c>[{field, before, after}]</c>).</summary>
    private static (int? Before, int? After) MinutesChange(string? changes)
    {
        if (changes is null)
        {
            return (null, null);
        }

        using var json = System.Text.Json.JsonDocument.Parse(changes);
        foreach (var change in json.RootElement.EnumerateArray())
        {
            if (change.GetProperty("field").GetString() == "billableMinutes")
            {
                static int? Of(System.Text.Json.JsonElement e) => e.ValueKind == System.Text.Json.JsonValueKind.Number ? e.GetInt32() : null;
                return (Of(change.GetProperty("before")), Of(change.GetProperty("after")));
            }
        }

        return (null, null);
    }

    /// <summary>Billable, Unbilled, not on a Pre-bill and not locked by the fixed-fee review (spec §3.4 step 3).</summary>
    private static IQueryable<TimeEntry> Selectable(TimeExpenseDbContext context) =>
        context.TimeEntries.AsNoTracking().Where(e => e.Billable && e.BillingStatus == BillingStatus.Unbilled && !e.OnPreBill && !e.FixedFeeReviewed);

    /// <summary>
    /// (matter = m1 AND worked_on BETWEEN f1 AND t1) OR (matter = m2 ...), one term per range; a deferred range's term takes only
    /// deferred entries whose deferral ended by <paramref name="deferredBy"/> (as <see cref="StageAsync"/>'s second insert).
    /// </summary>
    private static Expression<Func<TimeEntry, bool>> InRanges(IReadOnlyList<(MatterDays Range, bool Deferred)> ranges, DateOnly deferredBy)
    {
        var e = Expression.Parameter(typeof(TimeEntry), "e");
        var matter = Expression.Property(e, nameof(TimeEntry.MatterId));
        var day = Expression.Property(e, nameof(TimeEntry.WorkedOn));
        Expression? body = null;
        foreach (var (range, deferredOnly) in ranges)
        {
            // An entry deferred to a later Pre-bill waits until its deferral ends (prebill-review §3.6), as StageAsync does.
            var deferred = Expression.Property(e, nameof(TimeEntry.DeferredUntil));
            var noDeferral = Expression.Equal(deferred, Expression.Constant(null, typeof(DateOnly?)));
            Expression test = Expression.AndAlso(
                Expression.AndAlso(
                    Expression.Equal(matter, Parameter(range.MatterId)),
                    Expression.LessThanOrEqual(day, Parameter(range.To))),
                deferredOnly
                    ? Expression.AndAlso(Expression.Not(noDeferral), Expression.LessThanOrEqual(deferred, Expression.Convert(Parameter(deferredBy), typeof(DateOnly?))))
                    : Expression.OrElse(noDeferral, Expression.LessThanOrEqual(deferred, Expression.Convert(Parameter(range.To), typeof(DateOnly?)))));
            if (range.From is { } from)
            {
                test = Expression.AndAlso(test, Expression.GreaterThanOrEqual(day, Parameter(from)));
            }

            body = body is null ? test : Expression.OrElse(body, test);
        }

        return Expression.Lambda<Func<TimeEntry, bool>>(body ?? Expression.Constant(false), e);
    }

    /// <summary>A value as a query parameter (a closure member), never inlined as a literal.</summary>
    private static MemberExpression Parameter<T>(T value) =>
        Expression.Property(Expression.Constant(new Holder<T>(value)), nameof(Holder<T>.Value));

    private sealed record Holder<T>(T Value);

    /// <summary>
    /// A context of this module on the caller's connection and transaction (a fresh one: the scoped context may already hold a
    /// connection of its own). Without a transaction, the scoped context itself.
    /// </summary>
    private async Task<Enlisted> EnlistAsync(DbTransaction? transaction, CancellationToken ct)
    {
        if (transaction?.Connection is not { } connection)
        {
            return new Enlisted(db, owned: false);
        }

        var options = db.GetService<IDbContextOptions>();
        var context = (TimeExpenseDbContext)Activator.CreateInstance(db.GetType(), options)!;
        context.Database.SetDbConnection(connection, contextOwnsConnection: false);
        await context.Database.UseTransactionAsync(transaction, ct);
        return new Enlisted(context, owned: true);
    }

    private sealed class Enlisted(TimeExpenseDbContext context, bool owned) : IAsyncDisposable
    {
        public DbSet<TimeEntry> TimeEntries => context.TimeEntries;

        public static implicit operator TimeExpenseDbContext(Enlisted enlisted) => enlisted.Context;

        public TimeExpenseDbContext Context => context;

        public async ValueTask DisposeAsync()
        {
            if (owned)
            {
                await context.Database.UseTransactionAsync(null);
                await context.DisposeAsync();
            }
        }
    }
}
