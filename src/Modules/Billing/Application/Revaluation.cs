using System.Globalization;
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
        var filters = new List<TimeEntryFilter>();
        if (scope.Entries is { Count: > 0 } entries)
        {
            filters.Add(new(EntryIds: entries, UnbilledOnly: false));
        }

        if (scope.Professionals is { Count: > 0 } professionals)
        {
            filters.Add(new(ProfessionalIds: professionals));
        }

        var matterIds = await MattersAsync(scope, ct);
        filters.AddRange(matterIds.Chunk(500).Select(chunk => new TimeEntryFilter(MatterIds: chunk)));
        if (scope.All)
        {
            filters.Add(new());
        }

        // Cursor "filter index:last entry id": a restarted worker resumes where it stopped.
        var (start, after) = Parse(message.Cursor);
        for (var i = start; i < filters.Count; i++)
        {
            while (true)
            {
                var page = await facts.FilteredPageAsync(filters[i], after, 1000, ct);
                if (page.Count == 0)
                {
                    break;
                }

                await writer.ValueAsync(page, cause, ct);
                after = page[^1].Id;
                message.Progress(string.Create(CultureInfo.InvariantCulture, $"{i}:{after:N}"));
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
            // A Matter's rules reach its child Matters that inherit (ADR-0039 §2): its Client's Matters below it.
            var found = await matters.GetAsync(named, ct);
            result.UnionWith(named);
            foreach (var clientId in found.Values.Select(m => m.ClientId).Distinct())
            {
                var family = await matters.GetAsync(await matters.IdsOfClientAsync(clientId, ct), ct);
                var below = new HashSet<Guid>(named);
                bool grew;
                do
                {
                    grew = false;
                    foreach (var m in family.Values.Where(m => m.ParentMatterId is { } p && below.Contains(p) && !below.Contains(m.Id)))
                    {
                        below.Add(m.Id);
                        grew = true;
                    }
                }
                while (grew);
                result.UnionWith(below);
            }
        }

        return [.. result.Order()];
    }

    private static (int Filter, Guid? After) Parse(string? cursor)
    {
        if (cursor?.Split(':') is [var f, var id] && int.TryParse(f, CultureInfo.InvariantCulture, out var index) && Guid.TryParse(id, out var after))
        {
            return (index, after);
        }

        return (0, null);
    }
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
                case RateRule rule when rule.ScopeKind == RateScope.RateTable:
                    tables.Add(rule.ScopeId);
                    break;
                case RateRule rule when rule.ScopeKind == RateScope.Client:
                    clients.Add(rule.ScopeId);
                    break;
                case RateRule rule:
                    matterIds.Add(rule.ScopeId);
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
