using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Pre-bills as read and canceled through the API (docs/specs/prebill-emission.md §3.2, §3.11). Reads are no-tracking projections
/// paged by keyset; a Pre-bill is a firm-wide billing record, so <c>prebills.view</c> sees every one (§3.12). Without
/// <c>billing.view-amounts</c> every money field is null (§3.11).
/// </summary>
internal sealed class PrebillService(
    BillingDbContext db, IClientDirectory clients, IMatterDirectory matters, IPrebillItems items, IProfessionalDirectory professionals, BillingClock clock)
{
    /// <summary>The Tenant's Pre-bill numbers (<c>billing_counter</c>).</summary>
    public const string NumberKey = "prebill";

    /// <summary>The Permission that shows amounts (rates-and-valuation §3; access-by-permission §3.3).</summary>
    public const string ViewAmounts = LegalDesk.Platform.Identity.Contracts.Permissions.BillingViewAmounts;

    public const int MaxSections = 500;

    public async Task<PrebillPage> ListAsync(PrebillQuery q, Actor actor, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 25, 100);
        var filtered = db.Prebills.AsNoTracking();
        if (q.ClientId is { } clientId)
        {
            filtered = filtered.Where(p => p.ClientId == clientId);
        }

        if (q.ArrangementId is { } arrangementId)
        {
            filtered = filtered.Where(p => p.ArrangementId == arrangementId);
        }

        if (q.BatchId is { } batchId)
        {
            filtered = filtered.Where(p => p.BatchId == batchId);
        }

        if (q.BillingAttorneyId is { } attorneyId)
        {
            filtered = filtered.Where(p => p.BillingAttorneyId == attorneyId);
        }

        if (q.FeesTo is { } feesTo)
        {
            filtered = filtered.Where(p => p.FeesTo == feesTo);
        }

        var after = Cursor.Parse(q.After);
        PrebillCounts? counts = null;
        if (after is null)
        {
            var byState = await filtered.GroupBy(p => p.State).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            counts = new PrebillCounts(
                byState.Where(s => s.Key == PrebillState.InReview).Sum(s => s.Count),
                byState.Where(s => s.Key == PrebillState.Canceled).Sum(s => s.Count),
                byState.Sum(s => s.Count));
        }

        var query = q.State is { } state ? filtered.Where(p => p.State == state) : filtered;
        if (after is { } c)
        {
            query = query.Where(p => p.GeneratedAt <= c.At && (p.GeneratedAt < c.At || (p.GeneratedAt == c.At && p.Id.CompareTo(c.Id) < 0)));
        }

        var rows = await query.OrderByDescending(p => p.GeneratedAt).ThenByDescending(p => p.Id).Take(pageSize + 1)
            .Select(p => new
            {
                p.Id,
                p.Number,
                p.ArrangementId,
                p.ClientId,
                p.State,
                p.FeesFrom,
                p.FeesTo,
                p.Currency,
                p.MatterCount,
                p.LineCount,
                p.Minutes,
                p.FeesNet,
                p.Total,
                p.BatchId,
                p.GeneratedAt,
                p.GeneratedBy,
                p.Version,
            })
            .ToListAsync(ct);
        var page = rows.Take(pageSize).ToList();
        var amounts = actor.Can(ViewAmounts);
        var clientNames = await clients.GetAsync(page.Select(p => p.ClientId).Distinct().ToList(), ct);
        var arrangementIds = page.Select(p => p.ArrangementId).Distinct().ToList();
        var arrangements = await db.Arrangements.AsNoTracking().Where(a => arrangementIds.Contains(a.Id))
            .Select(a => new ArrangementRef(a.Id, a.Code, a.Name, a.Active)).ToDictionaryAsync(a => a.Id, ct);
        var list = page.Select(p => new PrebillRow(
            p.Id, p.Number, p.State, Client(p.ClientId, clientNames), arrangements.GetValueOrDefault(p.ArrangementId), p.FeesFrom, p.FeesTo, p.Currency,
            p.MatterCount, p.LineCount, p.Minutes, amounts ? p.FeesNet : null, amounts ? p.Total : null, p.BatchId, p.GeneratedAt, p.GeneratedBy, p.Version)).ToList();
        var next = rows.Count > pageSize ? new Cursor(page[^1].GeneratedAt, page[^1].Id).ToString() : null;
        return new PrebillPage(list, next, pageSize, counts);
    }

    public async Task<PrebillView?> GetAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var prebill = await db.Prebills.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        if (prebill is null)
        {
            return null;
        }

        var amounts = actor.Can(ViewAmounts);
        // At most 500 sections on the page (spec §4); a larger Pre-bill says so and its lines are read by Matter.
        var sections = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id).OrderBy(s => s.Position).Take(MaxSections + 1).ToListAsync(ct);
        var truncated = sections.Count > MaxSections;
        if (truncated)
        {
            sections.RemoveAt(MaxSections);
        }

        var shown = sections.Select(s => s.MatterId).ToList();
        var discounts = (await db.PrebillDiscounts.AsNoTracking().Where(d => d.PrebillId == id && shown.Contains(d.MatterId)).ToListAsync(ct))
            .ToLookup(d => d.MatterId);
        var payors = await db.PrebillPayorAmounts.AsNoTracking().Where(p => p.PrebillId == id && shown.Contains(p.MatterId)).OrderBy(p => p.PayorPosition).ToListAsync(ct);
        var payorPositions = payors.GroupBy(p => p.PayorId).ToDictionary(g => g.Key, g => g.First().PayorPosition);
        var info = await matters.GetAsync(sections.Select(s => s.MatterId).ToList(), ct);
        var clientNames = await clients.GetAsync([prebill.ClientId], ct);
        var arrangement = await db.Arrangements.AsNoTracking().Where(a => a.Id == prebill.ArrangementId)
            .Select(a => new ArrangementRef(a.Id, a.Code, a.Name, a.Active)).FirstOrDefaultAsync(ct);
        var issues = prebill.BatchId is { } batchId
            ? await db.Issues.AsNoTracking().Where(i => i.BatchId == batchId && i.ArrangementId == prebill.ArrangementId).Select(i => i.Id).ToListAsync(ct)
            : [];
        return new PrebillView(
            prebill.Id, prebill.Number, prebill.State, Client(prebill.ClientId, clientNames), arrangement, prebill.FeesFrom, prebill.FeesTo, prebill.ItemKinds.Split(','),
            prebill.Currency, prebill.BillingAttorneyId, prebill.BillingOfficeId,
            amounts ? new PrebillTotals(prebill.FeesGross, prebill.Discounts, prebill.FeesNet, prebill.Expenses, prebill.Total) : null,
            prebill.MatterCount, prebill.LineCount, prebill.Minutes, prebill.ValuesChanged, amounts ? prebill.ValuesChangedBy : null,
            SnapshotFor(prebill.Snapshot, amounts), prebill.EngineVersion,
            sections.Select(s =>
            {
                var m = info.GetValueOrDefault(s.MatterId);
                return new PrebillSectionView(
                    s.MatterId, m?.Code ?? "", m?.Title ?? "", s.Position, s.Lines, s.Minutes,
                    amounts ? s.FeesGross : null, amounts ? s.Discounts : null, amounts ? s.FeesNet : null,
                    discounts[s.MatterId].OrderBy(d => d.Position).ThenBy(d => d.Month).ThenBy(d => d.PayorId is { } p ? payorPositions.GetValueOrDefault(p) : 0).Select(d => new PrebillDiscountView(
                        d.PayorId, d.Source, d.Label, d.Percent, amounts ? d.Base : null, amounts ? d.Amount : null, d.Itemised, d.Position, d.Month)).ToList());
            }).ToList(),
            truncated,
            payors.Select(p => new PrebillPayorAmountView(p.PayorId, p.PayorPosition, p.MatterId, p.ItemKind, amounts ? p.Gross : null, amounts ? p.Discounts : null, amounts ? p.Net : null)).ToList(),
            issues, prebill.BatchId, prebill.GeneratedBy, prebill.GeneratedAt, prebill.CanceledBy, prebill.CanceledAt, prebill.CancelReason, prebill.Version);
    }

    /// <summary>One section's (or every section's) lines in order, by keyset on (section position, day, id), at most 200 a page.</summary>
    public async Task<PrebillLinePage?> LinesAsync(Guid id, Guid? matterId, PrebillLineKind? kind, string? after, int pageSize, Actor actor, CancellationToken ct)
    {
        if (!await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return null;
        }

        pageSize = Math.Clamp(pageSize, 1, 200);
        var query = db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id);
        if (matterId is { } matter)
        {
            query = query.Where(l => l.MatterId == matter);
        }

        if (kind is { } k)
        {
            query = query.Where(l => l.Kind == k);
        }

        if (LineCursor.Parse(after) is { } c)
        {
            query = query.Where(l => l.MatterPosition > c.Position
                || (l.MatterPosition == c.Position && (l.Day > c.Day || (l.Day == c.Day && l.Id.CompareTo(c.Id) > 0))));
        }

        var rows = await query.OrderBy(l => l.MatterPosition).ThenBy(l => l.Day).ThenBy(l => l.Id).Take(pageSize + 1).ToListAsync(ct);
        var page = rows.Take(pageSize).ToList();
        var amounts = actor.Can(ViewAmounts);
        var next = rows.Count > pageSize ? new LineCursor(page[^1].MatterPosition, page[^1].Day, page[^1].Id).ToString() : null;
        // The entries' Narrative and Activity Type (read from the entry, locked while on the Pre-bill: ADR-0055 §2) and the billed-as
        // Professionals' names: one query each for the page (≤ 200 lines), never one per line.
        var texts = await items.TextsAsync(page.Where(l => l.Kind != PrebillLineKind.Instalment).Select(l => l.SourceId).ToList(), ct);
        var billedAs = page.Where(l => l.BilledAsId is not null).Select(l => l.BilledAsId!.Value).Distinct().ToList();
        var names = billedAs.Count == 0 ? new Dictionary<Guid, ProfessionalSummary>() : await professionals.GetAsync(billedAs, clock.Today, ct);
        return new PrebillLinePage(page.Select(l => new PrebillLineView(
            l.Id, l.Kind, l.SourceId, l.MatterId, l.Day, l.BilledAsId,
            l.BilledAsId is { } who && names.GetValueOrDefault(who) is { } p ? $"{p.Initials} · {p.Name}" : null,
            texts.GetValueOrDefault(l.SourceId)?.Narrative, texts.GetValueOrDefault(l.SourceId)?.ActivityType,
            l.CategoryId, l.InvoiceCategoryId, l.Minutes,
            amounts ? l.Rate : null, l.RateCurrency, amounts ? l.Value : null, l.Factor, l.ReviewState, InstalmentFor(l.Instalment, amounts))).ToList(), next, pageSize);
    }

    /// <summary>The Pre-bill's events; without <c>billing.view-amounts</c> each detail keeps only <see cref="EventDetailWithoutAmounts"/>.</summary>
    public async Task<IReadOnlyList<PrebillEventView>?> HistoryAsync(Guid id, Actor actor, CancellationToken ct)
    {
        if (!await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return null;
        }

        var amounts = actor.Can(ViewAmounts);
        var events = await db.PrebillEvents.AsNoTracking().Where(e => e.PrebillId == id).OrderBy(e => e.At).ThenBy(e => e.Id)
            .Select(e => new PrebillEventView(e.Kind, e.At, e.By, e.Version, e.Reason, e.Detail)).ToListAsync(ct);
        return amounts ? events : events.Select(e => e with { Detail = Gate(e.Detail, EventDetailWithoutAmounts) }).ToList();
    }

    /// <summary>
    /// An instalment line's fields shown without amounts (spec §3.11): its number, reference period and description; the base and
    /// corrected values are amounts. An allow-list, so a field added later is hidden until it is named here.
    /// </summary>
    public static readonly IReadOnlySet<string> InstalmentWithoutAmounts = new HashSet<string>(StringComparer.Ordinal)
    {
        "number", "reference", "description", "Description", "period", "variant", "discountPercent", "allowanceHours", "allowanceKind", "late",
    };

    /// <summary>
    /// Event detail fields shown without amounts: counts, the batch number, and <c>before</c>/<c>after</c> only when they name a
    /// state (a cancel's "InReview" → "Canceled"); a number there is an amount (the "values changed" difference) and is hidden.
    /// </summary>
    public static readonly IReadOnlySet<string> EventDetailWithoutAmounts = new HashSet<string>(StringComparer.Ordinal)
    {
        "batch", "matters", "lines", "minutes", "released", "instalments", "before", "after",
    };

    /// <summary>
    /// An instalment line's JSON in camelCase (lines written before 2026-12-01 carried <c>CorrectedValue</c> and <c>Description</c>;
    /// <see cref="PrebillSnapshot.CamelCase"/>), gated without amounts.
    /// </summary>
    internal static string? InstalmentFor(string? json, bool amounts)
    {
        var camel = CamelCaseText(json);
        return amounts ? camel : Gate(camel, InstalmentWithoutAmounts);
    }

    private static string? CamelCaseText(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return json;
        }

        try
        {
            return PrebillSnapshot.CamelCase(JsonNode.Parse(json))?.ToJsonString() ?? json;
        }
        catch (JsonException)
        {
            return json;
        }
    }

    /// <summary>A flat JSON object keeping only the allowed keys, and among them no number under before/after. Unreadable → null.</summary>
    internal static string? Gate(string? json, IReadOnlySet<string> allowed)
    {
        if (string.IsNullOrEmpty(json))
        {
            return json;
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }

        if (node is not JsonObject o)
        {
            return null;
        }

        var kept = new JsonObject(o.Where(p => allowed.Contains(p.Key) && !(p.Key is "before" or "after" && p.Value is JsonValue v && v.GetValueKind() == JsonValueKind.Number))
            .Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone())));
        return kept.ToJsonString();
    }

    /// <summary>
    /// <i>Em revisão</i> → <i>Cancelada</i> with a reason, in one transaction (spec §3.2): the lines stay for history, the Time Entries
    /// are released through Time &amp; Expense (500 per statement), Billing Issues are not touched. A stale version or a Pre-bill no
    /// longer in review is a conflict.
    /// </summary>
    public async Task<Outcome<PrebillView>> CancelAsync(Guid id, int version, string? reason, Actor actor, CancellationToken ct)
    {
        reason = reason?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            return Outcome<PrebillView>.Invalid("reason", "required", "Say why the Pre-bill is canceled.");
        }

        if (reason.Length > Prebill.ReasonMaxLength)
        {
            return Outcome<PrebillView>.Invalid("reason", "too-long", $"At most {Prebill.ReasonMaxLength} characters.");
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var prebill = await db.Prebills.FirstOrDefaultAsync(p => p.Id == id, ct);
            if (prebill is null)
            {
                return Outcome<PrebillView>.Missing();
            }

            if (prebill.Version != version || prebill.State != PrebillState.InReview)
            {
                return Outcome<PrebillView>.Conflict();
            }

            var now = clock.Now;
            prebill.Cancel(reason, actor.Login, now);

            // What it moved of its arrangement's caps is given back first (billing-methods-m3.md §3.4-3.5), taking the arrangement's row
            // before the entries' as a unit does: reversing Cap Ledger rows and the running sums, by the ledger's index on prebill_id.
            var moved = await db.CapLedger.AsNoTracking().Where(e => e.PrebillId == id).ToListAsync(ct);
            await CapLedgerWrites.ApplyAsync(db, prebill.ArrangementId, CapLedgerWrites.Reversal(id, moved, actor.Login, now), ct);
            var entries = await db.PrebillLines.AsNoTracking()
                .Where(l => l.PrebillId == id && (l.Kind == PrebillLineKind.Time || l.Kind == PrebillLineKind.TimeInFixedFee))
                .Select(l => l.SourceId).ToListAsync(ct);
            await items.UnlinkAsync(entries, transaction.GetDbTransaction(), ct);
            // Its Fixed-fee Instalments go back to pending (spec §3.2), 500 per query.
            var instalments = await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && l.Kind == PrebillLineKind.Instalment)
                .Select(l => l.SourceId).ToListAsync(ct);
            foreach (var chunk in instalments.Chunk(500))
            {
                var ids = chunk.ToList();
                foreach (var instalment in await db.Instalments.Where(i => ids.Contains(i.Id)).ToListAsync(ct))
                {
                    instalment.Release(actor.Login, now);
                }
            }

            // Its Minimum Periods open again (billing-methods-m3.md §3.3): the next Pre-bill bills them (a few per Pre-bill, by index).
            foreach (var period in await db.BillingPeriods.Where(p => p.PrebillId == id && p.State == BillingPeriodState.OnPrebill).ToListAsync(ct))
            {
                period.Reopen(now);
            }
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Outcome<PrebillView>.Conflict();
            }

            db.PrebillEvents.Add(PrebillEvent.Record(prebill.Id, PrebillEventKind.Canceled, actor.Login, now, prebill.Version, reason,
                JsonSerializer.Serialize(new { before = nameof(PrebillState.InReview), after = nameof(PrebillState.Canceled), released = entries.Count, instalments = instalments.Count })));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        return Outcome<PrebillView>.Ok((await GetAsync(id, actor, ct))!);
    }

    private static PrebillClient? Client(Guid id, IReadOnlyDictionary<Guid, ClientSummary> names) =>
        names.GetValueOrDefault(id) is { } c ? new PrebillClient(c.Id, c.Code, c.Name) : new PrebillClient(id, "", "");

    /// <summary>
    /// The snapshot as stored; without <c>billing.view-amounts</c>, only the fields of <see cref="ShownWithoutAmounts"/> (an
    /// allow-list: a field the list doesn't name, money or not, is never shown to a User who may not see amounts).
    /// </summary>
    private static JsonNode? SnapshotFor(string snapshot, bool amounts)
    {
        var node = PrebillSnapshot.CamelCase(JsonNode.Parse(string.IsNullOrEmpty(snapshot) ? "{}" : snapshot));
        return amounts || node is null ? node : Allowed(node);
    }

    /// <summary>
    /// The snapshot fields shown without amounts (spec §3.3): who and what, never how much. Percentages (shares, discount rates) are
    /// terms, not amounts. Emission (plan step 7) adds here each new non-money field of the snapshot it writes.
    /// </summary>
    public static readonly IReadOnlySet<string> ShownWithoutAmounts = new HashSet<string>(StringComparer.Ordinal)
    {
        "arrangementId", "arrangementVersion", "code", "name", "feeType", "feeTypeId", "method", "currency", "invoiceLanguage", "coverLetterLanguage",
        "billingOfficeId", "billingAttorneyId", "paymentMethod", "bankAccountId", "invoiceTemplate", "presentation", "draftRequired",
        "payors", "payorId", "personId", "position", "share", "addressId", "poNumber", "invoiceContacts", "contactId", "primary", "origin", "overrides",
        "discounts", "discountId", "kind", "label", "percent", "order", "itemised", "base", "source",
        "coverage", "matterId", "itemKind", "fromMonth", "toMonth", "currencyCode", "language", "discount", "matterIds",
    };

    private static JsonNode? Allowed(JsonNode node) => node switch
    {
        JsonObject o => new JsonObject(o.Where(p => ShownWithoutAmounts.Contains(p.Key) && !IsAmount(p.Key, p.Value))
            .Select(p => KeyValuePair.Create(p.Key, p.Value is null ? null : Allowed(p.Value)))),
        JsonArray a => new JsonArray(a.Select(x => x is null ? null : Allowed(x)).ToArray()),
        _ => node.DeepClone(),
    };

    /// <summary>"base" names a discount's base kind ("gross", "after-previous"), never a number: a number there is an amount.</summary>
    private static bool IsAmount(string key, JsonNode? value) => key == "base" && value is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number;

    private readonly record struct Cursor(DateTimeOffset At, Guid Id)
    {
        public override string ToString() => $"{At.UtcTicks.ToString(CultureInfo.InvariantCulture)}_{Id:N}";

        public static Cursor? Parse(string? text) =>
            text?.Split('_') is [var ticks, var id] && long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out var t) && Guid.TryParseExact(id, "N", out var g)
                ? new Cursor(new DateTimeOffset(t, TimeSpan.Zero), g)
                : null;
    }

    private readonly record struct LineCursor(int Position, DateOnly Day, Guid Id)
    {
        public override string ToString() => $"{Position.ToString(CultureInfo.InvariantCulture)}_{Day:yyyyMMdd}_{Id:N}";

        public static LineCursor? Parse(string? text) =>
            text?.Split('_') is [var p, var d, var id] && int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var position)
                && DateOnly.TryParseExact(d, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && Guid.TryParseExact(id, "N", out var g)
                ? new LineCursor(position, day, g)
                : null;
    }
}

public sealed record PrebillQuery(PrebillState? State, Guid? ClientId, Guid? ArrangementId, Guid? BatchId, Guid? BillingAttorneyId, DateOnly? FeesTo, string? After, int PageSize);

public sealed record PrebillCounts(int InReview, int Canceled, int All);

public sealed record PrebillClient(Guid Id, string Code, string Name);

public sealed record PrebillRow(
    Guid Id, long Number, PrebillState State, PrebillClient? Client, ArrangementRef? Arrangement, DateOnly? FeesFrom, DateOnly FeesTo, string Currency,
    int Matters, int Lines, int Minutes, decimal? FeesNet, decimal? Total, Guid? BatchId, DateTimeOffset GeneratedAt, string GeneratedBy, int Version);

public sealed record PrebillPage(IReadOnlyList<PrebillRow> Items, string? Next, int PageSize, PrebillCounts? Counts);

public sealed record PrebillTotals(decimal FeesGross, decimal Discounts, decimal FeesNet, decimal Expenses, decimal Total);

/// <param name="Month">The month whose fees the line discounts (first day), when the Pre-bill is split by month; null otherwise.</param>
public sealed record PrebillDiscountView(Guid? PayorId, string Source, string Label, decimal? Percent, decimal? Base, decimal? Amount, bool Itemised, int Position, DateOnly? Month);

public sealed record PrebillSectionView(
    Guid MatterId, string MatterCode, string MatterTitle, int Position, int Lines, int Minutes, decimal? FeesGross, decimal? Discounts, decimal? FeesNet,
    IReadOnlyList<PrebillDiscountView> DiscountLines);

public sealed record PrebillPayorAmountView(Guid PayorId, int PayorPosition, Guid MatterId, string ItemKind, decimal? Gross, decimal? Discounts, decimal? Net);

public sealed record PrebillView(
    Guid Id, long Number, PrebillState State, PrebillClient? Client, ArrangementRef? Arrangement, DateOnly? FeesFrom, DateOnly FeesTo, IReadOnlyList<string> ItemKinds,
    string Currency, Guid? BillingAttorneyId, Guid? BillingOfficeId, PrebillTotals? Totals, int Matters, int Lines, int Minutes, bool ValuesChanged,
    decimal? ValuesChangedBy, JsonNode? Snapshot, string EngineVersion, IReadOnlyList<PrebillSectionView> Sections, bool SectionsTruncated,
    IReadOnlyList<PrebillPayorAmountView> PayorAmounts,
    IReadOnlyList<Guid> BillingIssueIds, Guid? BatchId, string GeneratedBy, DateTimeOffset GeneratedAt, string? CanceledBy, DateTimeOffset? CanceledAt,
    string? CancelReason, int Version);

public sealed record PrebillLineView(
    Guid Id, PrebillLineKind Kind, Guid SourceId, Guid MatterId, DateOnly Day, Guid? BilledAsId, string? BilledAs, string? Narrative, string? ActivityType,
    Guid? CategoryId, Guid? InvoiceCategoryId, int? Minutes,
    decimal? Rate, string? RateCurrency, decimal? Value, decimal Factor, string? ReviewState, string? Instalment);

public sealed record PrebillLinePage(IReadOnlyList<PrebillLineView> Items, string? Next, int PageSize);

public sealed record PrebillEventView(PrebillEventKind Kind, DateTimeOffset At, string By, int Version, string? Reason, string? Detail);
