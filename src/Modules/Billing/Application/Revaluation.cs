using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// Values Time Entries and keeps their valuations (ADR-0041 §2, §4, §5): in batches of 1,000, rate data loaded once per batch; a new
/// valuation is written only when the inputs' fingerprint changed (the old one goes to history with the cause); Billed and
/// Written-off entries are frozen, never revalued.
/// </summary>
internal sealed class ValuationWriter(
    BillingDbContext db, BillingClock clock, RateContextLoader loader, IProfessionalPeriods periods, ITenantSettings settings, Prebills.PrebillValuesChanged prebills)
{
    /// <summary>Tests only: runs just before the batch is saved (to write a conflicting valuation from "another worker").</summary>
    internal Func<Task>? BeforeSaveForTests { get; set; }

    /// <summary>
    /// Values a batch. Conflict-safe: when another writer (the worker, a Pre-bill's readiness check) inserted or changed one of
    /// these valuations meanwhile, the save fails on the key or the version and the batch is read and valued again, so it never
    /// fails and never writes the same change into the history twice.
    /// </summary>
    public async Task<int> ValueAsync(IReadOnlyList<TimeEntryFact> entries, string cause, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await ValueOnceAsync(entries, cause, ct);
            }
            catch (DbUpdateException e) when (attempt < 5 && (e is DbUpdateConcurrencyException || LegalDesk.Platform.Tenancy.Contracts.DbErrors.IsUniqueViolation(e)))
            {
                db.ChangeTracker.Clear(); // someone else wrote first: read their valuation and value again
                await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), ct);
            }
        }
    }

    private async Task<int> ValueOnceAsync(IReadOnlyList<TimeEntryFact> entries, string cause, CancellationToken ct)
    {
        if (entries.Count == 0)
        {
            return 0;
        }

        var rounding = BillingSettings.Of(await settings.GetAsync(ct));
        var context = await loader.LoadAsync([.. entries.Select(e => e.MatterId).Distinct()], ct);
        var history = await periods.CategoriesAsync([.. entries.Select(e => e.BilledAsProfessionalId).Distinct()], ct);
        var ids = entries.Select(e => e.Id).ToList();
        var stored = await db.Valuations.Where(v => ids.Contains(v.TimeEntryId)).ToDictionaryAsync(v => v.TimeEntryId, ct);
        var now = clock.Now;
        var written = 0;
        var changed = new List<Prebills.ValuationDelta>();
        foreach (var e in entries)
        {
            stored.TryGetValue(e.Id, out var current);
            var unbilled = e.BillingStatus == "Unbilled";
            if (!unbilled && current is not null)
            {
                current.Freeze(now); // billed: the valuation it was billed with stays (ADR-0041 §5)
                continue;
            }

            var category = history.TryGetValue(e.BilledAsProfessionalId, out var ps) ? PeriodCategory.For(ps, e.WorkedOn) : null;
            var result = ValuationEngine.Evaluate(new(e.BilledAsProfessionalId, category, e.MatterId, e.WorkedOn, e.BillableMinutes, e.Billable), context, rounding);
            var state = unbilled ? ValuationState.Current : ValuationState.Frozen;
            if (current is null)
            {
                db.Valuations.Add(TimeEntryValuation.From(e.Id, result, state, cause, now));
                written++;
            }
            else if (current.Fingerprint != result.Fingerprint)
            {
                db.ValuationChanges.Add(TimeEntryValuationChange.Of(current, cause, now));
                var before = current.Value;
                current.Apply(result, state, cause, now);
                changed.Add(new(e.Id, before, current.Value, current.Fingerprint));
                written++;
            }
            else if (current.State != state)
            {
                current.Thaw();
            }
        }

        if (BeforeSaveForTests is { } hook)
        {
            BeforeSaveForTests = null;
            await hook();
        }

        // The valuations and the "values changed" of the Pre-bills in review they reach are saved together (ADR-0041 §5).
        await using (var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null)
        {
            // Lock order, always: claim rows first, then valuations. Up to here this transaction has only read (no valuation row or
            // version is locked: the reads above take no locks and nothing is saved yet), so while it waits on a claim a unit holds,
            // the unit never waits on it: a unit locks its claim, reads valuations (no locks), links Time Entries and writes its own
            // rows, none of which this writer locks. A caller that passes in its own transaction must not have written valuations in it.
            if (changed.Count > 0)
            {
                await LockUnitsAsync(entries, changed, ct);
            }

            await db.SaveChangesAsync(ct);
            if (changed.Count > 0)
            {
                await prebills.FlagAsync(changed, cause, ct);
            }

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }
        }

        db.ChangeTracker.Clear();
        return written;
    }

    /// <summary>
    /// Waits for any Pre-bill unit building an arrangement of these Matters (it holds its claim row until its commit), in arrangement
    /// order: then the "values changed" step below sees its lines; a unit starting later reads these valuations. One lookup of the
    /// arrangements (IN lists of 500) and one locking statement per 500, only when a valuation changed.
    /// </summary>
    private async Task LockUnitsAsync(IReadOnlyList<TimeEntryFact> entries, IReadOnlyList<Prebills.ValuationDelta> changed, CancellationToken ct)
    {
        var ids = changed.Select(c => c.EntryId).ToHashSet();
        var arrangements = new SortedSet<Guid>();
        foreach (var chunk in entries.Where(e => ids.Contains(e.Id)).Select(e => e.MatterId).Distinct().Chunk(500))
        {
            var matterIds = chunk.ToList();
            arrangements.UnionWith(await db.Coverage.AsNoTracking().Where(c => matterIds.Contains(c.MatterId)).Select(c => c.ArrangementId).Distinct().ToListAsync(ct));
        }

        // Only arrangements a batch holds right now (usually none), each locked on its own in id order, so two writers never deadlock.
        var claimed = new SortedSet<Guid>();
        foreach (var chunk in arrangements.Chunk(500))
        {
            var list = chunk.ToList();
            claimed.UnionWith(await db.PrebillArrangementClaims.AsNoTracking().Where(c => list.Contains(c.ArrangementId)).Select(c => c.ArrangementId).ToListAsync(ct));
        }

        foreach (var arrangementId in claimed)
        {
            await db.PrebillArrangementClaims.Where(c => c.ArrangementId == arrangementId)
                .ExecuteUpdateAsync(u => u.SetProperty(c => c.ClaimedAt, c => c.ClaimedAt), ct);
        }
    }
}

/// <summary>
/// The outbox handler of valuation changes (ADR-0041 §4): expands the scope to Matters and Professionals, reads the affected entries
/// through <see cref="ITimeEntryFacts"/> in keyset batches of 1,000 (Unbilled only, except when the scope names entries, whose
/// billing status may have just changed), and values them. Progress is saved after each batch.
/// </summary>
internal sealed class ValuationOutboxHandler(BillingDbContext db, ITimeEntryFacts facts, IMatterDirectory matters, ValuationWriter writer, BillingClock clock) : IOutboxHandler
{
    public string Kind => ValuationScope.Kind;

    public async Task<bool> HandleAsync(OutboxMessage message, Func<Task> saveProgress, DateTimeOffset deadline, CancellationToken ct)
    {
        var scope = ValuationScope.FromJson(message.Scope);
        var cause = $"outbox:{message.Id:N}";
        // Each filter has a stable key, so the cursor survives a change in how the scope expands (a Client's new Matter, say): an
        // unknown key on resume restarts from the beginning, which is safe (valuations are rewritten only when they change).
        var filters = new List<(string Key, TimeEntryFilter Filter)>();
        if (scope.Entries is { Count: > 0 } entries)
        {
            filters.Add(("entries", new(EntryIds: entries, UnbilledOnly: false)));
        }

        if (scope.Professionals is { Count: > 0 } professionals)
        {
            filters.Add(("professionals", new(ProfessionalIds: professionals)));
        }

        var matterIds = await MattersAsync(scope, ct);
        filters.AddRange(matterIds.Chunk(500).Select(chunk => ($"matters:{chunk[0]:N}", new TimeEntryFilter(MatterIds: chunk))));
        if (scope.All)
        {
            filters.Add(("all", new()));
        }

        var (key, after) = Parse(message.Cursor);
        var start = key is null ? 0 : Math.Max(0, filters.FindIndex(f => f.Key == key));
        if (key is not null && filters.All(f => f.Key != key))
        {
            after = null;
        }

        for (var i = start; i < filters.Count; i++)
        {
            if (i > start && clock.Now >= deadline)
            {
                message.Progress($"{filters[i].Key}|{Guid.Empty:N}"); // the next filter, from its start
                await saveProgress();
                return false;
            }

            while (true)
            {
                var page = await facts.FilteredPageAsync(filters[i].Filter, after, 1000, ct);
                if (page.Count == 0)
                {
                    break;
                }

                await writer.ValueAsync(page, cause, ct);
                after = page[^1].Id;
                message.Progress($"{filters[i].Key}|{after:N}");
                await saveProgress();
                if (page.Count < 1000)
                {
                    break;
                }

                if (clock.Now >= deadline)
                {
                    return false; // the run's time is up: resumed from the cursor by the next run
                }
            }

            after = null;
        }

        return true;
    }

    /// <summary>
    /// The Matters a scope names: its Matters and the Matters whose terms use its tables, each with its descendants (they inherit
    /// rules and tariff terms, ADR-0039 §2), and the Clients' Matters.
    /// </summary>
    private async Task<List<Guid>> MattersAsync(ValuationScope scope, CancellationToken ct)
    {
        var result = new HashSet<Guid>();
        if (scope.Clients is { Count: > 0 } clients)
        {
            result.UnionWith(await matters.IdsOfClientsAsync(clients, ct));
        }

        var named = new HashSet<Guid>(scope.Matters ?? []);
        if (scope.Tables is { Count: > 0 } tables)
        {
            var ids = tables.ToList();
            named.UnionWith(await db.MatterRateTerms.AsNoTracking().Where(t => ids.Contains(t.RateTableId)).Select(t => t.MatterId).Distinct().ToListAsync(ct));
        }

        if (named.Count > 0)
        {
            // Read the named Matters' Clients' Matters once, then walk down.
            var found = await matters.GetAsync(named, ct);
            var family = await matters.GetAsync(await matters.IdsOfClientsAsync([.. found.Values.Select(m => m.ClientId).Distinct()], ct), ct);
            var children = family.Values.Where(m => m.ParentMatterId is not null).ToLookup(m => m.ParentMatterId!.Value, m => m.Id);
            var below = new HashSet<Guid>(named);
            var queue = new Queue<Guid>(named);
            while (queue.TryDequeue(out var id))
            {
                foreach (var child in children[id].Where(below.Add))
                {
                    queue.Enqueue(child);
                }
            }

            result.UnionWith(below);
        }

        return [.. result.Order()];
    }

    private static (string? Key, Guid? After) Parse(string? cursor) =>
        cursor?.Split('|') is [var key, var id] && Guid.TryParse(id, out var after) ? (key, after) : (null, null);
}

/// <summary>Publishes valuation changes for Billing's own rate inputs, in the same transaction as the change (ADR-0041 §3).</summary>
internal static class RateChangesOutbox
{
    public static void Publish(BillingDbContext db, DateTimeOffset now)
    {
        var tables = new HashSet<Guid>();
        var clients = new HashSet<Guid>();
        var matterIds = new HashSet<Guid>();
        foreach (var entry in db.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            switch (entry.Entity)
            {
                case RateTable t:
                    tables.Add(t.Id);
                    break;
                case RateTableVersion v:
                    tables.Add(v.RateTableId);
                    break;
                case MatterRateTerms terms:
                    matterIds.Add(terms.MatterId);
                    break;
                case RateRule rule:
                    // A moved rule changes values in both scopes: the one it left and the one it went to.
                    Add(rule.ScopeKind, rule.ScopeId);
                    if (entry.State == EntityState.Modified)
                    {
                        Add(entry.OriginalValues.GetValue<RateScope>(nameof(RateRule.ScopeKind)), entry.OriginalValues.GetValue<Guid>(nameof(RateRule.ScopeId)));
                    }

                    break;
            }
        }

        void Add(RateScope kind, Guid id)
        {
            switch (kind)
            {
                case RateScope.RateTable:
                    tables.Add(id);
                    break;
                case RateScope.Client:
                    clients.Add(id);
                    break;
                default:
                    matterIds.Add(id);
                    break;
            }
        }

        foreach (var scope in ValuationScope.Chunked(tables, ids => new(Tables: ids))
                     .Concat(ValuationScope.Chunked(clients, ids => new(Clients: ids)))
                     .Concat(ValuationScope.Chunked(matterIds, ids => new(Matters: ids))))
        {
            db.Outbox.Add(OutboxMessage.Create(ValuationScope.Kind, scope.ToJson(), now));
        }
    }
}

/// <summary>
/// What values every entry at once (ADR-0041 §3, §7): <see cref="SettingsAsync"/> publishes "every Unbilled entry" the first time it
/// sees a new engine version or a change of the Tenant's rounding mode (the periodic job runs it every minute and a Pre-bill runs
/// it before reading values); <see cref="NightlyAsync"/> once a day publishes the same (the reconciliation: every Unbilled entry's
/// fingerprint recomputed, missing valuations written, stale ones rewritten) and checks that no valuation change has waited more
/// than an hour and that no billed entry's valuation changed after it was frozen. Each run is kept for the report; a run that
/// finds a problem is logged as an error (the Operations alert).
/// </summary>
internal sealed partial class ValuationChecks(
    BillingDbContext db, BillingClock clock, ITenantSettings settings, IOutboxClaims outbox, Microsoft.Extensions.Logging.ILogger<ValuationChecks> logger)
{
    internal const string RoundingKey = "valuation-rounding";

    /// <summary>
    /// True when it published a revaluation of every entry (a new engine version or rounding mode). The counters and the message are
    /// saved in one transaction under one lock row, so two workers (or a worker and a Pre-bill) never both miss or both publish it.
    /// </summary>
    public async Task<bool> SettingsAsync(CancellationToken ct)
    {
        var rounding = BillingSettings.Of(await settings.GetAsync(ct));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.NextAsync("valuation-settings-lock", ct); // serializes the checks of one Tenant until commit
        var reasons = new List<string>();
        if (await db.NextAsync($"valuation-engine:{ValuationEngine.Version}", ct) == 1)
        {
            reasons.Add("engine");
        }

        if (await RoundingChangedAsync(rounding, ct))
        {
            reasons.Add("rounding");
        }

        if (reasons.Count > 0)
        {
            await PublishAsync(string.Join(',', reasons), ct);
        }

        await transaction.CommitAsync(ct);
        db.ChangeTracker.Clear();
        return reasons.Count > 0;
    }

    /// <summary>The daily reconciliation; once per Tenant day (the day's counter and the message in one transaction).</summary>
    public async Task<ValuationCheckRun?> NightlyAsync(CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.NextAsync($"valuation-check:{clock.Today:yyyy-MM-dd}", ct) != 1)
        {
            return null; // rolled back on dispose: nothing changed
        }

        var run = await PublishAsync("nightly", ct);
        await transaction.CommitAsync(ct);
        db.ChangeTracker.Clear();
        var old = await db.ValuationChecks.OrderByDescending(c => c.CheckedAt).Skip(90).Select(c => c.Id).Take(1000).ToListAsync(ct);
        if (old.Count > 0)
        {
            await db.ValuationChecks.Where(c => old.Contains(c.Id)).ExecuteDeleteAsync(ct); // the last 90 runs are kept
        }

        return run;
    }

    private async Task<ValuationCheckRun> PublishAsync(string reason, CancellationToken ct)
    {
        var now = clock.Now;
        var stale = await outbox.PendingOlderThanAsync(ValuationScope.Kind, now.AddHours(-1), ct);
        var billedChanged = await (
            from change in db.ValuationChanges
            join v in db.Valuations on change.TimeEntryId equals v.TimeEntryId
            where v.State == ValuationState.Frozen && v.FrozenAt != null && change.SupersededAt > v.FrozenAt
            select change.TimeEntryId).Distinct().CountAsync(ct);
        var run = ValuationCheckRun.Of(reason, stale, billedChanged, now);
        db.ValuationChecks.Add(run);
        db.Outbox.Add(OutboxMessage.Create(ValuationScope.Kind, new ValuationScope(All: true).ToJson(), now));
        await db.SaveChangesAsync(ct);
        if (!run.Clean)
        {
            LogProblem(stale, billedChanged);
        }

        return run;
    }

    /// <summary>
    /// Whether the mode differs from the last one seen (one counter row, updated in place under the caller's lock; inserted the first
    /// time). Going back to an earlier mode is a change too; the first sight counts as a change only if it isn't the default.
    /// </summary>
    private async Task<bool> RoundingChangedAsync(ValuationRounding rounding, CancellationToken ct)
    {
        var mode = (long)rounding;
        var last = await db.Counters.AsNoTracking().Where(c => c.Key == RoundingKey).Select(c => (long?)c.Value).FirstOrDefaultAsync(ct);
        if (last == mode)
        {
            return false;
        }

        if (last is null)
        {
            db.Counters.Add(new BillingCounter { Key = RoundingKey, Value = mode });
            await db.SaveChangesAsync(ct);
        }
        else
        {
            await db.Counters.Where(c => c.Key == RoundingKey).ExecuteUpdateAsync(u => u.SetProperty(c => c.Value, mode), ct);
        }

        return last is not null || rounding != default;
    }

    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Error,
        Message = "Valuation check found {Stale} valuation changes pending for more than an hour and {BilledChanged} billed entries whose valuation changed after billing")]
    private partial void LogProblem(int stale, int billedChanged);
}

/// <summary>The periodic job of <see cref="ValuationChecks"/>: every minute the settings check, once a day the reconciliation.</summary>
internal sealed class ValuationCheckJob(ValuationChecks checks) : LegalDesk.Platform.Jobs.Contracts.IPeriodicJob
{
    public string Name => "valuation-check";

    public TimeSpan Interval => TimeSpan.FromMinutes(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await checks.SettingsAsync(cancellationToken);
        await checks.NightlyAsync(cancellationToken);
    }
}

/// <summary>A Time Entry's valuation for its details: current with trace, history, and whether a pending change touches it.</summary>
internal sealed class ValuationQueries(
    BillingDbContext db, ITimeEntryFacts facts, ITimeEntryVisibility visibility, IMatterDirectory matters, IOutboxStatus outbox)
{
    public async Task<object?> ForEntryAsync(Guid entryId, string login, IReadOnlyList<string> roles, IReadOnlySet<string> permissions, CancellationToken ct)
    {
        if (await visibility.MaySeeAsync(entryId, login, roles, permissions, ct) is not true)
        {
            return null;
        }

        var current = await db.Valuations.AsNoTracking().FirstOrDefaultAsync(v => v.TimeEntryId == entryId, ct);
        var history = await db.ValuationChanges.AsNoTracking().Where(c => c.TimeEntryId == entryId).OrderByDescending(c => c.SupersededAt).Take(100).ToListAsync(ct);
        return new
        {
            timeEntryId = entryId,
            updating = await UpdatingAsync(entryId, ct),
            current = current is null ? null : new
            {
                current.Rate,
                current.Currency,
                current.Minutes,
                current.Value,
                current.CategoryId,
                current.InvoiceCategoryId,
                current.State,
                current.EngineVersion,
                current.Problem,
                current.ValuedAt,
                current.Cause,
                Trace = System.Text.Json.JsonDocument.Parse(current.Trace).RootElement,
            },
            history = history.Select(h => new { h.Rate, h.Currency, h.Minutes, h.Value, h.ValuedAt, h.Cause, h.SupersededAt, h.NewCause }),
        };
    }

    /// <summary>Whether a pending valuation change (among the oldest 500) touches this entry: its own, its Matter, Client, table or billed-as Professional.</summary>
    private async Task<bool> UpdatingAsync(Guid entryId, CancellationToken ct)
    {
        var pending = await outbox.PendingMessagesAsync(ValuationScope.Kind, 500, ct);
        if (pending.Count == 0)
        {
            return false;
        }

        if ((await facts.FilteredPageAsync(new(EntryIds: [entryId], UnbilledOnly: false), null, 1, ct)).FirstOrDefault() is not { } entry)
        {
            return false;
        }

        var client = (await matters.GetAsync([entry.MatterId], ct)).GetValueOrDefault(entry.MatterId)?.ClientId;
        var lineage = await ValuationReadiness.WithAncestorsAsync(matters, [entry.MatterId], ct);
        var family = lineage.ToList(); // its Matter's tables and those of the ancestors whose terms it inherits
        var tables = await db.MatterRateTerms.AsNoTracking().Where(t => family.Contains(t.MatterId)).Select(t => t.RateTableId).Distinct().ToListAsync(ct);
        return pending.Select(m => ValuationScope.FromJson(m.Scope)).Any(s =>
            s.All
            || s.Entries?.Contains(entryId) == true
            || s.Matters?.Any(lineage.Contains) == true // its Matter or an ancestor, whose change reaches it
            || s.Professionals?.Contains(entry.BilledAsProfessionalId) == true
            || client is { } c && s.Clients?.Contains(c) == true
            || s.Tables?.Any(tables.Contains) == true);
    }
}

/// <summary>Billing's <see cref="IValuationReadiness"/> (ADR-0041 §6; the contract says what it does).</summary>
internal sealed class ValuationReadiness(
    BillingDbContext db, IOutboxClaims outbox, IMatterDirectory matters, ITimeEntryFacts facts, ValuationWriter writer, ValuationChecks checks,
    BillingClock clock, TimeProvider time) : IValuationReadiness
{
    internal const string IssueCode = "valuation-pending";

    public async Task<ValuationReadinessResult> EnsureCurrentAsync(
        IReadOnlyCollection<Guid> matterIds, TimeSpan timeout, string user, CancellationToken ct, bool raiseIssues = true)
    {
        if (matterIds.Count == 0)
        {
            return new(true, 0, 0);
        }

        await checks.SettingsAsync(ct); // a new engine or rounding mode is published before the snapshot, and so covered below

        // 1. Snapshot: the pending changes that touch these Matters, read by keyset (never all at once). Later ones are not
        //    awaited: what they change was committed after this Pre-bill started.
        var touching = await TouchingAsync(matterIds, ct);
        if (touching.Count == 0)
        {
            if (raiseIssues)
            {
                await ResolveAsync(matterIds, user, ct);
            }

            return new(true, 0, 0);
        }

        // 2. Claim them all or none: when another worker holds one, give back what was claimed and try again every 200-300 ms, up to
        //    the timeout. Keeping some claims while waiting for others deadlocks two Pre-bill units of one batch that touch the same
        //    changes (each holding what the other waits for).
        var claimed = new List<OutboxClaim>();
        try
        {
            var until = time.GetUtcNow() + timeout;
            while (true)
            {
                var held = new List<Guid>();
                foreach (var (id, _, _) in touching)
                {
                    if (await outbox.TryClaimAsync(id, TimeSpan.FromMinutes(10), ct) is { } claim)
                    {
                        claimed.Add(claim);
                    }
                    else
                    {
                        held.Add(id);
                    }
                }

                if (held.Count > 0)
                {
                    held = [.. await outbox.HeldAsync(held, ct)]; // processed meanwhile: nothing to wait for
                }

                if (held.Count == 0)
                {
                    break;
                }

                await outbox.ReleaseAsync(claimed, ct);
                claimed.Clear();
                if (time.GetUtcNow() >= until)
                {
                    if (raiseIssues)
                    {
                        await RaiseAsync(matterIds, user, ct);
                    }

                    return new(false, 0, held.Count);
                }

                await Task.Delay(TimeSpan.FromMilliseconds(200 + Random.Shared.Next(100)), time, ct); // jitter: two units don't retry in step
            }

            // 3. Revalue what the claimed changes touch, from what is committed now: every Unbilled entry of these Matters when a
            //    change reaches them as a whole (every entry, a Matter or an ancestor, a Client, a rate table); otherwise only the
            //    entries of the Professionals and the entries the changes name.
            var mine = matterIds.Distinct().Order().ToList();
            var matterSet = mine.ToHashSet();
            var whole = touching.Any(t => t.Whole);
            var filters = new List<TimeEntryFilter>();
            if (whole)
            {
                filters.AddRange(mine.Chunk(500).Select(chunk => new TimeEntryFilter(MatterIds: chunk)));
            }
            else
            {
                var professionals = touching.SelectMany(t => t.Scope.Professionals ?? []).Distinct().Order().ToList();
                foreach (var chunk in professionals.Chunk(500))
                {
                    filters.AddRange(mine.Chunk(500).Select(m => new TimeEntryFilter(MatterIds: m, ProfessionalIds: chunk)));
                }

                var entries = touching.SelectMany(t => t.Scope.Entries ?? []).Distinct().Order().ToList();
                filters.AddRange(entries.Chunk(500).Select(chunk => new TimeEntryFilter(EntryIds: chunk, UnbilledOnly: false)));
            }

            var revalued = 0;
            foreach (var filter in filters)
            {
                Guid? after = null;
                while (true)
                {
                    var page = await facts.FilteredPageAsync(filter, after, 1000, ct);
                    if (page.Count == 0)
                    {
                        break;
                    }

                    var own = filter.EntryIds is null ? page : [.. page.Where(e => matterSet.Contains(e.MatterId))];
                    revalued += await writer.ValueAsync(own, "pre-bill", ct);
                    claimed = [.. await outbox.RenewAsync(claimed, TimeSpan.FromMinutes(10), ct)]; // still working: keep the claims
                    after = page[^1].Id;
                    if (page.Count < 1000)
                    {
                        break;
                    }
                }
            }

            if (raiseIssues)
            {
                await ResolveAsync(matterIds, user, ct);
            }

            return new(true, revalued, 0);
        }
        finally
        {
            await outbox.ReleaseAsync(claimed, ct); // the worker still applies them to other Matters
        }
    }

    /// <summary>
    /// The pending changes that touch these Matters, with whether they reach them whole. A change naming Professionals touches them
    /// only when one of those Professionals has Unbilled time on these Matters (one lookup per Professional, not per message).
    /// </summary>
    private async Task<List<(Guid Id, ValuationScope Scope, bool Whole)>> TouchingAsync(IReadOnlyCollection<Guid> matterIds, CancellationToken ct)
    {
        var lineage = await WithAncestorsAsync(matters, matterIds, ct); // a change on a parent reaches its children
        var mine = matterIds.ToHashSet();
        var clients = (await matters.GetAsync(matterIds, ct)).Values.Select(m => m.ClientId).ToHashSet();
        var tables = new HashSet<Guid>(); // the tables of the Matters and of the ancestors whose tariff terms they inherit
        foreach (var chunk in lineage.Chunk(500))
        {
            var ids = chunk.ToList();
            tables.UnionWith(await db.MatterRateTerms.AsNoTracking().Where(t => ids.Contains(t.MatterId)).Select(t => t.RateTableId).Distinct().ToListAsync(ct));
        }

        var result = new List<(Guid Id, ValuationScope Scope, bool Whole)>();
        var byProfessionals = new List<(Guid Id, ValuationScope Scope)>();
        (DateTimeOffset, Guid)? after = null;
        while (true)
        {
            var page = await outbox.PendingPageAsync(ValuationScope.Kind, after, 500, ct);
            foreach (var m in page)
            {
                var s = ValuationScope.FromJson(m.Scope);
                if (s.All || s.Matters?.Any(lineage.Contains) == true || s.Clients?.Any(clients.Contains) == true || s.Tables?.Any(tables.Contains) == true)
                {
                    result.Add((m.Id, s, true));
                }
                else if (s.Entries is { Count: > 0 } && (s.EntryMatters is null || s.EntryMatters.Any(mine.Contains)))
                {
                    result.Add((m.Id, s, false));
                }
                else if (s.Professionals is { Count: > 0 })
                {
                    byProfessionals.Add((m.Id, s));
                }
            }

            if (page.Count < 500)
            {
                break;
            }

            after = (page[^1].CreatedAt, page[^1].Id);
        }

        if (byProfessionals.Count > 0)
        {
            var working = new HashSet<Guid>();
            var mineList = mine.Order().ToList();
            foreach (var professional in byProfessionals.SelectMany(m => m.Scope.Professionals!).Distinct())
            {
                foreach (var chunk in mineList.Chunk(500))
                {
                    if ((await facts.FilteredPageAsync(new(MatterIds: chunk, ProfessionalIds: [professional]), null, 1, ct)).Count > 0)
                    {
                        working.Add(professional);
                        break;
                    }
                }
            }

            result.AddRange(byProfessionals.Where(m => m.Scope.Professionals!.Any(working.Contains))
                .Select(m => (m.Id, m.Scope with { Professionals = [.. m.Scope.Professionals!.Where(working.Contains)] }, false)));
        }

        return result;
    }

    private async Task RaiseAsync(IReadOnlyCollection<Guid> matterIds, string user, CancellationToken ct)
    {
        var now = clock.Now;
        var month = Months.Start(clock.Today);
        var found = await matters.GetAsync(matterIds, ct);
        var open = new Dictionary<Guid, BillingIssue>();
        foreach (var chunk in matterIds.Distinct().Chunk(500))
        {
            var ids = chunk.ToList();
            foreach (var issue in await db.Issues.Where(i => i.Code == IssueCode && ids.Contains(i.MatterId) && i.ItemKind == ItemKind.Fees && i.Month == month).ToListAsync(ct))
            {
                open[issue.MatterId] = issue;
            }
        }

        foreach (var id in matterIds.Distinct())
        {
            var client = found.GetValueOrDefault(id)?.ClientId;
            if (open.TryGetValue(id, out var issue))
            {
                issue.StillOpen(0, now, client, now);
            }
            else
            {
                db.Issues.Add(BillingIssue.Open(IssueCode, id, client, ItemKind.Fees, month, user, now, clock.Today));
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task ResolveAsync(IReadOnlyCollection<Guid> matterIds, string user, CancellationToken ct)
    {
        var open = new List<BillingIssue>();
        foreach (var chunk in matterIds.Distinct().Chunk(500))
        {
            var ids = chunk.ToList();
            open.AddRange(await db.Issues.Where(i => i.Code == IssueCode && ids.Contains(i.MatterId) && i.State == BillingIssueState.Open).ToListAsync(ct));
        }

        foreach (var issue in open)
        {
            issue.Resolve(user, clock.Now);
        }

        if (open.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>These Matters and every ancestor (one lookup per level).</summary>
    internal static async Task<HashSet<Guid>> WithAncestorsAsync(IMatterDirectory matters, IReadOnlyCollection<Guid> matterIds, CancellationToken ct)
    {
        var result = matterIds.ToHashSet();
        var level = matterIds.ToList();
        for (var depth = 0; level.Count > 0 && depth < 20; depth++)
        {
            level = [.. (await matters.GetAsync(level, ct)).Values.Select(m => m.ParentMatterId).OfType<Guid>().Where(result.Add)];
        }

        return result;
    }
}
