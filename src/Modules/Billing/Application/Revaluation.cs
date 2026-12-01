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
internal sealed class ValuationWriter(BillingDbContext db, BillingClock clock, RateContextLoader loader, IProfessionalPeriods periods, ITenantSettings settings)
{
    public async Task<int> ValueAsync(IReadOnlyList<TimeEntryFact> entries, string cause, CancellationToken ct)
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
        foreach (var e in entries)
        {
            stored.TryGetValue(e.Id, out var current);
            var unbilled = e.BillingStatus == "Unbilled";
            if (!unbilled && current is not null)
            {
                current.Freeze(); // billed: the valuation it was billed with stays (ADR-0041 §5)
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
                current.Apply(result, state, cause, now);
                written++;
            }
            else if (current.State != state)
            {
                current.Thaw();
            }
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return written;
    }
}

/// <summary>
/// The outbox handler of valuation changes (ADR-0041 §4): expands the scope to Matters and Professionals, reads the affected entries
/// through <see cref="ITimeEntryFacts"/> in keyset batches of 1,000 (Unbilled only, except when the scope names entries, whose
/// billing status may have just changed), and values them. Progress is saved after each batch.
/// </summary>
internal sealed class ValuationOutboxHandler(BillingDbContext db, ITimeEntryFacts facts, IMatterDirectory matters, ValuationWriter writer) : IOutboxHandler
{
    public string Kind => ValuationScope.Kind;

    public async Task HandleAsync(OutboxMessage message, Func<Task> saveProgress, CancellationToken ct)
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
            }

            after = null;
        }
    }

    /// <summary>The Matters a scope names: its Matters with their descendants, the Clients' Matters, and those whose terms use the tables.</summary>
    private async Task<List<Guid>> MattersAsync(ValuationScope scope, CancellationToken ct)
    {
        var result = new HashSet<Guid>();
        if (scope.Clients is { Count: > 0 } clients)
        {
            result.UnionWith(await matters.IdsOfClientsAsync(clients, ct));
        }

        if (scope.Tables is { Count: > 0 } tables)
        {
            var ids = tables.ToList();
            result.UnionWith(await db.MatterRateTerms.AsNoTracking().Where(t => ids.Contains(t.RateTableId)).Select(t => t.MatterId).Distinct().ToListAsync(ct));
        }

        if (scope.Matters is { Count: > 0 } named)
        {
            // A Matter's rules reach its descendants that inherit (ADR-0039 §2): read the named Matters' Clients' Matters once, then walk down.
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
/// Revalues every Unbilled entry when what values them all changes, and checks them nightly (ADR-0041 §3, §7): a deployment with a
/// new engine version, a change of the Tenant's rounding mode, and once a day the reconciliation (every Unbilled entry's fingerprint
/// recomputed; only stale valuations are rewritten). Each publishes one "every entry" message; the handler works in bounded,
/// resumable batches in the worker.
/// </summary>
internal sealed class ValuationCheck(BillingDbContext db, BillingClock clock, ITenantSettings settings) : LegalDesk.Platform.Jobs.Contracts.IPeriodicJob
{
    public string Name => "valuation-check";

    public TimeSpan Interval => TimeSpan.FromMinutes(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var rounding = BillingSettings.Of(await settings.GetAsync(cancellationToken));
        var reasons = new List<string>();
        // A counter key is created on its first use: the first time a key is seen, its value is 1.
        if (await FirstAsync($"valuation-engine:{ValuationEngine.Version}", cancellationToken))
        {
            reasons.Add("engine");
        }

        if (await FirstAsync($"valuation-rounding:{rounding}:{await RoundingChangesAsync(rounding, cancellationToken)}", cancellationToken))
        {
            reasons.Add("rounding");
        }

        if (await FirstAsync($"valuation-check:{clock.Today:yyyy-MM-dd}", cancellationToken))
        {
            reasons.Add("nightly");
        }

        if (reasons.Count > 0)
        {
            db.Outbox.Add(OutboxMessage.Create(ValuationScope.Kind, new ValuationScope(All: true).ToJson(), clock.Now));
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<bool> FirstAsync(string key, CancellationToken ct) => await db.NextAsync(key, ct) == 1;

    /// <summary>How many times the mode switched, so going back to an earlier mode counts as a new change.</summary>
    private async Task<long> RoundingChangesAsync(ValuationRounding rounding, CancellationToken ct)
    {
        var last = await db.Counters.AsNoTracking().Where(c => c.Key == "valuation-rounding-last").Select(c => c.Value).FirstOrDefaultAsync(ct);
        var mode = (long)rounding + 1;
        if (last % 10 != mode)
        {
            var next = (last / 10 + 1) * 10 + mode;
            await db.Counters.Where(c => c.Key == "valuation-rounding-last").ExecuteDeleteAsync(ct);
            db.Counters.Add(new BillingCounter { Key = "valuation-rounding-last", Value = next });
            await db.SaveChangesAsync(ct);
            return next / 10;
        }

        return last / 10;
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
        var lineage = await ValuationDrain.WithAncestorsAsync(matters, [entry.MatterId], ct);
        var tables = await db.MatterRateTerms.AsNoTracking().Where(t => t.MatterId == entry.MatterId).Select(t => t.RateTableId).Distinct().ToListAsync(ct);
        return pending.Select(m => ValuationScope.FromJson(m.Scope)).Any(s =>
            s.All
            || s.Entries?.Contains(entryId) == true
            || s.Matters?.Any(lineage.Contains) == true // its Matter or an ancestor, whose change reaches it
            || s.Professionals?.Contains(entry.BilledAsProfessionalId) == true
            || client is { } c && s.Clients?.Contains(c) == true
            || s.Tables?.Any(tables.Contains) == true);
    }
}

/// <summary>
/// Before a Pre-bill (ADR-0041 §6): handles the pending valuation changes that may touch these Matters, waiting for ones another
/// worker holds or that wait for a retry, up to <paramref name="timeout"/>. False when some are still pending: the caller raises a
/// Billing Issue (<c>valuation-pending</c>) and never builds the Pre-bill from stale values. Changes naming entries or
/// Professionals count as touching (conservative).
/// </summary>
internal sealed class ValuationDrain(IOutboxDrain drain, IMatterDirectory matters, BillingDbContext db)
{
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

    public async Task<bool> ForMattersAsync(IReadOnlyCollection<Guid> matterIds, TimeSpan timeout, CancellationToken ct)
    {
        var mine = await WithAncestorsAsync(matters, matterIds, ct); // a change on a parent reaches its children
        var clients = (await matters.GetAsync(matterIds, ct)).Values.Select(m => m.ClientId).ToHashSet();
        var ids = matterIds.ToList();
        var tables = (await db.MatterRateTerms.AsNoTracking().Where(t => ids.Contains(t.MatterId)).Select(t => t.RateTableId).Distinct().ToListAsync(ct)).ToHashSet();
        return await drain.DrainAsync(ValuationScope.Kind, m =>
        {
            var s = ValuationScope.FromJson(m.Scope);
            return s.All || s.Entries is { Count: > 0 } || s.Professionals is { Count: > 0 }
                || s.Clients?.Any(clients.Contains) == true || s.Tables?.Any(tables.Contains) == true || s.Matters?.Any(mine.Contains) == true;
        }, timeout, ct);
    }
}
