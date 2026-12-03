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
internal sealed partial class PrebillService(
    BillingDbContext db, IClientDirectory clients, IMatterDirectory matters, IPersonDirectory persons, IPrebillItems items, IProfessionalDirectory professionals,
    BillingClock clock)
{
    /// <summary>The Tenant's Pre-bill numbers (<c>billing_counter</c>).</summary>
    public const string NumberKey = "prebill";

    /// <summary>The Permission that shows amounts (rates-and-valuation §3; access-by-permission §3.3).</summary>
    public const string ViewAmounts = LegalDesk.Platform.Identity.Contracts.Permissions.BillingViewAmounts;

    /// <summary>The Payors the summary shows (prebill-review §3.14).</summary>
    public const int TopPayors = 10;

    /// <summary>The list's tab <i>Minhas revisões</i> (prebill-review §3.14).</summary>
    public const string MineToReview = "mine-to-review";

    /// <summary>The list's tab <i>Revisadas</i>: both roll-up states.</summary>
    public const string ReviewedTab = "reviewed";

    /// <summary>
    /// Sees every Pre-bill: <c>prebills.view</c>, or a review Permission ("view follows edit", access-by-permission §3.5). Others see
    /// only the Pre-bills where they are, or were, a Section Reviewer (prebill-review §3.2 "Visibility").
    /// </summary>
    public static bool MaySeeAll(Actor actor) =>
        actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.PrebillsView) || actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.PrebillsReviewEdit)
        || actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.PrebillsDelegate) || actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.PrebillsRecall);

    /// <summary>Whether the User may read this Pre-bill (<see cref="MaySeeAll"/>, or a reviewer of one of its sections): 2 queries at most.</summary>
    public async Task<bool> MaySeeAsync(Guid prebillId, Actor actor, CancellationToken ct)
    {
        if (MaySeeAll(actor))
        {
            return true;
        }

        var me = await professionals.OfLoginAsync(actor.Login, ct);
        return me is { } m && await db.PrebillReviewers.AnyAsync(r => r.ProfessionalId == m && r.PrebillId == prebillId, ct);
    }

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
        // "Minhas revisões" (prebill-review §3.2): Pre-bills with a section of mine not concluded, by the (reviewer, state) index.
        var me = await professionals.OfLoginAsync(actor.Login, ct);
        var mine = me is { } m
            ? filtered.Where(p => db.PrebillMatters.Any(s => s.PrebillId == p.Id && s.ReviewerProfessionalId == m
                && (s.State == PrebillSectionState.Pending || s.State == PrebillSectionState.InReview || s.State == PrebillSectionState.Returned)))
            : filtered.Where(p => false);
        if (!MaySeeAll(actor))
        {
            filtered = mine; // a Section Reviewer without prebills.view sees only the Pre-bills they review
        }

        PrebillCounts? counts = null;
        if (after is null)
        {
            var byState = await filtered.GroupBy(p => p.State).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            counts = new PrebillCounts(
                byState.Where(s => s.Key == PrebillState.InReview).Sum(s => s.Count),
                byState.Where(s => s.Key == PrebillState.Canceled).Sum(s => s.Count),
                byState.Sum(s => s.Count),
                byState.Where(s => s.Key == PrebillState.Reviewed || s.Key == PrebillState.ReviewedWithRestrictions).Sum(s => s.Count),
                me is null ? 0 : await mine.CountAsync(ct));
        }

        var query = q.Tab == MineToReview ? mine
            : q.Tab == ReviewedTab ? filtered.Where(p => p.State == PrebillState.Reviewed || p.State == PrebillState.ReviewedWithRestrictions)
            : q.State is { } state ? filtered.Where(p => p.State == state) : filtered;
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

    /// <summary>
    /// The Pre-bill's summary (docs/specs/prebill-review.md §3.14): header, totals, the top Payors by net and the snapshot without its
    /// per-Payor and per-Matter arrays. Never Payors × Matters: sections, Payors and lines have their own paged endpoints, so the
    /// summary's size does not grow with the Pre-bill (§4: ≤ 50 KB).
    /// </summary>
    /// <param name="sections">
    /// Deprecated, for the page of milestone 2 until the summary-first page ships (§8 step 4): also the first 500 sections with their
    /// discount lines and their Payor amounts, computed on read (§3.8.9). Never asked by default.
    /// </param>
    public async Task<PrebillView?> GetAsync(Guid id, Actor actor, CancellationToken ct, bool sections = false)
    {
        // The header with its arrangement's name in one query (the arrangement is a required foreign key).
        var read = await (from p in db.Prebills.AsNoTracking()
                          join a in db.Arrangements.AsNoTracking() on p.ArrangementId equals a.Id
                          where p.Id == id
                          select new { Prebill = p, Arrangement = new ArrangementRef(a.Id, a.Code, a.Name, a.Active) }).FirstOrDefaultAsync(ct);
        if (read is null)
        {
            return null;
        }

        var (prebill, arrangement) = (read.Prebill, read.Arrangement);
        var amounts = actor.Can(ViewAmounts);
        // By net only for a User who sees amounts: the order alone would tell the others which Payor owes most.
        var totals = db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == id);
        var top = await (amounts ? totals.OrderByDescending(t => t.Net).ThenBy(t => t.PayorPosition) : totals.OrderBy(t => t.PayorPosition))
            .Take(TopPayors).ToListAsync(ct);
        var names = await PersonNamesAsync(top.Where(t => t.PersonId is not null).Select(t => t.PersonId!.Value), ct);
        var clientNames = await clients.GetAsync([prebill.ClientId], ct);
        var issues = prebill.BatchId is { } batchId
            ? await db.Issues.AsNoTracking().Where(i => i.BatchId == batchId && i.ArrangementId == prebill.ArrangementId).Select(i => i.Id).ToListAsync(ct)
            : [];
        var snapshot = SnapshotFor(prebill.Snapshot, amounts);
        var payorCount = snapshot?["payors"] is JsonArray all ? all.Count : top.Count;
        if (snapshot is JsonObject o && !sections)
        {
            // Hundreds of Payors with their contacts, hundreds of covered Matters: read on the Payors tab, one Payor at a time.
            o.Remove("payors");
            o.Remove("coverage");
        }

        (List<PrebillSectionView> Sections, bool Truncated, List<PrebillPayorAmountView> PayorAmounts)? legacy = sections ? await LegacySectionsAsync(id, amounts, ct) : null;
        // Sections per state, without a reviewer and mine still open (the summary's cards, §3.15): one grouped query on (prebill_id, state).
        var me = await professionals.OfLoginAsync(actor.Login, ct);
        var byState = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id)
            .GroupBy(s => new { s.State, None = s.ReviewerProfessionalId == null, Mine = me != null && s.ReviewerProfessionalId == me })
            .Select(g => new { g.Key.State, g.Key.None, g.Key.Mine, Count = g.Count() }).ToListAsync(ct);
        static bool Open(PrebillSectionState st) => st is PrebillSectionState.Pending or PrebillSectionState.InReview or PrebillSectionState.Returned;
        var sectionStates = new PrebillSectionCounts(
            byState.Where(x => x.State == PrebillSectionState.Pending).Sum(x => x.Count),
            byState.Where(x => x.State == PrebillSectionState.InReview).Sum(x => x.Count),
            byState.Where(x => x.State == PrebillSectionState.Returned).Sum(x => x.Count),
            byState.Where(x => x.State == PrebillSectionState.Concluded).Sum(x => x.Count),
            byState.Where(x => x.State == PrebillSectionState.ConcludedWithRestrictions).Sum(x => x.Count),
            byState.Where(x => x.None).Sum(x => x.Count),
            byState.Where(x => x.Mine && Open(x.State)).Sum(x => x.Count),
            byState.Where(x => x.Mine).Sum(x => x.Count));
        return new PrebillView(
            prebill.Id, prebill.Number, prebill.State, Client(prebill.ClientId, clientNames), arrangement, prebill.FeesFrom, prebill.FeesTo, prebill.ItemKinds.Split(','),
            prebill.Currency, prebill.BillingAttorneyId, prebill.BillingOfficeId,
            amounts ? new PrebillTotals(prebill.FeesGross, prebill.Discounts, prebill.FeesNet, prebill.Expenses, prebill.Total) : null,
            prebill.MatterCount, prebill.LineCount, prebill.Minutes, payorCount, prebill.ValuesChanged, amounts ? prebill.ValuesChangedBy : null,
            snapshot, prebill.EngineVersion, top.Select(t => PayorView(t, names, amounts)).ToList(),
            legacy?.Sections, legacy?.Truncated ?? false, legacy?.PayorAmounts,
            issues, prebill.BatchId, prebill.GeneratedBy, prebill.GeneratedAt, prebill.CanceledBy, prebill.CanceledAt, prebill.CancelReason, prebill.Version, sectionStates);
    }

    /// <summary>
    /// One section's (or every section's) lines in their default order, by keyset on (section position, line ordinal), at most 200 a
    /// page. A section is named by its position (prebill-review §4), so the page is one range of the unique index
    /// (prebill_id, matter_position, line_ordinal); a Matter id is looked up to its position first. 4 queries at most whatever the
    /// Pre-bill's size.
    /// </summary>
    /// <param name="at">
    /// A scrollbar jump in the lines grid (§3.15): the page from the first line whose ordinal is above <paramref name="at"/>, one seek
    /// in the index whatever the section's size (never OFFSET, ADR-0048); approximate where lines were removed, and its <c>next</c>
    /// continues by keyset. Only with a section and without <paramref name="after"/>.
    /// </param>
    public async Task<Outcome<PrebillLinePage>> LinesAsync(Guid id, Guid? matterId, int? matterPosition, PrebillLineKind? kind, string? after, int pageSize, Actor actor, CancellationToken ct, int? at = null)
    {
        if (at is not null && (at < 0 || !string.IsNullOrEmpty(after) || (matterId is null && matterPosition is null)))
        {
            return Outcome<PrebillLinePage>.Invalid("at", "invalid-at", "A place in the list needs a section and no page link.");
        }

        pageSize = Math.Clamp(pageSize, 1, 200);
        var cursor = LineCursor.Parse(after);
        if (cursor is null && !string.IsNullOrEmpty(after))
        {
            return InvalidCursor<PrebillLinePage>();
        }

        if (matterPosition is null && matterId is { } matter)
        {
            matterPosition = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id && s.MatterId == matter).Select(s => (int?)s.Position).FirstOrDefaultAsync(ct);
            if (matterPosition is null)
            {
                return await db.Prebills.AnyAsync(p => p.Id == id, ct) ? Outcome<PrebillLinePage>.Ok(new PrebillLinePage([], null, pageSize)) : Outcome<PrebillLinePage>.Missing();
            }
        }

        var query = db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id);
        if (matterPosition is { } position)
        {
            query = query.Where(l => l.MatterPosition == position);
        }

        if (kind is { } k)
        {
            query = query.Where(l => l.Kind == k);
        }

        if (cursor is { } c)
        {
            query = matterPosition is null
                ? query.Where(l => l.MatterPosition > c.Position || (l.MatterPosition == c.Position && l.LineOrdinal > c.Ordinal))
                : query.Where(l => l.LineOrdinal > c.Ordinal);
        }
        else if (at is { } from)
        {
            query = query.Where(l => l.LineOrdinal > from);
        }

        var rows = await query.OrderBy(l => l.MatterPosition).ThenBy(l => l.LineOrdinal).Take(pageSize + 1)
            .Select(l => new
            {
                l.Id,
                l.Kind,
                l.SourceId,
                l.MatterId,
                l.MatterPosition,
                l.LineOrdinal,
                l.Day,
                l.BilledAsId,
                l.CategoryId,
                l.InvoiceCategoryId,
                l.Minutes,
                l.Rate,
                l.RateCurrency,
                l.Value,
                l.Factor,
                l.ReviewState,
                l.Instalment,
            })
            .ToListAsync(ct);
        if (rows.Count == 0 && matterId is null && !await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return Outcome<PrebillLinePage>.Missing();
        }

        var page = rows.Take(pageSize).ToList();
        var amounts = actor.Can(ViewAmounts);
        var next = rows.Count > pageSize ? new LineCursor(page[^1].MatterPosition, page[^1].LineOrdinal).ToString() : null;
        // The entries' Narrative and Activity Type (read from the entry, locked while on the Pre-bill: ADR-0055 §2) and the billed-as
        // Professionals' names: one query each for the page (≤ 200 lines), never one per line.
        var sources = page.Where(l => l.Kind != PrebillLineKind.Instalment).Select(l => l.SourceId).ToList();
        var texts = sources.Count == 0 ? new Dictionary<Guid, PrebillTimeText>() : await items.TextsAsync(sources, ct);
        var billedAs = page.Where(l => l.BilledAsId is not null).Select(l => l.BilledAsId!.Value).Distinct().ToList();
        var names = billedAs.Count == 0 ? new Dictionary<Guid, ProfessionalSummary>() : await professionals.GetAsync(billedAs, clock.Today, ct);
        return Outcome<PrebillLinePage>.Ok(new PrebillLinePage(page.Select(l => new PrebillLineView(
            l.Id, l.Kind, l.SourceId, l.MatterId, l.MatterPosition, l.Day, l.BilledAsId,
            l.BilledAsId is { } who && names.GetValueOrDefault(who) is { } p ? $"{p.Initials} · {p.Name}" : null,
            texts.GetValueOrDefault(l.SourceId)?.Narrative, texts.GetValueOrDefault(l.SourceId)?.ActivityType,
            l.CategoryId, l.InvoiceCategoryId, l.Minutes,
            amounts ? l.Rate : null, l.RateCurrency, amounts ? l.Value : null, l.Factor, l.ReviewState, InstalmentFor(l.Instalment, amounts))).ToList(), next, pageSize));
    }

    /// <summary>
    /// The Pre-bill's events, newest first, by keyset on (at, id), 50 a page (prebill-review §3.14: review adds one per act). Without
    /// <c>billing.view-amounts</c> each detail keeps only <see cref="EventDetailWithoutAmounts"/>.
    /// </summary>
    public async Task<Outcome<PrebillEventPage>> HistoryAsync(Guid id, string? after, int pageSize, Actor actor, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        var cursor = Cursor.Parse(after);
        if (cursor is null && !string.IsNullOrEmpty(after))
        {
            return InvalidCursor<PrebillEventPage>();
        }

        var query = db.PrebillEvents.AsNoTracking().Where(e => e.PrebillId == id);
        if (cursor is { } c)
        {
            query = query.Where(e => e.At < c.At || (e.At == c.At && e.Id.CompareTo(c.Id) < 0));
        }

        var rows = await query.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).Take(pageSize + 1)
            .Select(e => new { e.Id, View = new PrebillEventView(e.Kind, e.At, e.By, e.Version, e.Reason, e.Detail) }).ToListAsync(ct);
        if (rows.Count == 0 && !await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return Outcome<PrebillEventPage>.Missing();
        }

        var page = rows.Take(pageSize).ToList();
        var amounts = actor.Can(ViewAmounts);
        var next = rows.Count > pageSize ? new Cursor(page[^1].View.At, page[^1].Id).ToString() : null;
        return Outcome<PrebillEventPage>.Ok(new PrebillEventPage(page.Select(e => amounts ? e.View : e.View with { Detail = Gate(e.View.Detail, EventDetailWithoutAmounts) }).ToList(), next, pageSize));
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
        "batch", "matters", "lines", "minutes", "released", "instalments", "before", "after", "matterId", "position", "marked", "from", "to", "how",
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
            var arrangementId = await db.Prebills.AsNoTracking().Where(p => p.Id == id).Select(p => (Guid?)p.ArrangementId).FirstOrDefaultAsync(ct);
            if (arrangementId is null)
            {
                return Outcome<PrebillView>.Missing();
            }

            // The lock order of every Pre-bill write path (prebill-review §3.8.8): the arrangement (1), the header (2), every section in
            // position order (3), then the entries (4), the Cap Ledger (7). Holding the sections, no review edit commits after the state
            // changed, and the background re-spread re-reads the state under the arrangement's lock before it re-reserves the cap.
            await PrebillLocks.ArrangementAsync(db, arrangementId.Value, ct);
            await PrebillLocks.GuardAsync(() => db.Prebills.Where(p => p.Id == id).ExecuteUpdateAsync(u => u.SetProperty(p => p.Version, p => p.Version), ct));
            var prebill = await db.Prebills.FirstAsync(p => p.Id == id, ct);
            if (prebill.Version != version || !PrebillStates.IsOpen(prebill.State))
            {
                return Outcome<PrebillView>.Conflict();
            }

            await PrebillLocks.SectionsAsync(db, id, await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id).Select(s => s.Position).ToListAsync(ct), ct);
            var now = clock.Now;
            var stateBefore = prebill.State;
            prebill.Cancel(reason, actor.Login, now);
            var entries = await db.PrebillLines.AsNoTracking()
                .Where(l => l.PrebillId == id && (l.Kind == PrebillLineKind.Time || l.Kind == PrebillLineKind.TimeInFixedFee))
                .Select(l => l.SourceId).ToListAsync(ct);
            await items.UnlinkAsync(entries, transaction.GetDbTransaction(), ct);

            // What it moved of its arrangement's caps is given back (billing-methods-m3.md §3.4-3.5), read under the arrangement's lock:
            // reversing Cap Ledger rows and the running sums, by the ledger's index on prebill_id.
            var moved = await db.CapLedger.AsNoTracking().Where(e => e.PrebillId == id).ToListAsync(ct);
            await CapLedgerWrites.ApplyAsync(db, prebill.ArrangementId, CapLedgerWrites.Reversal(id, moved, actor.Login, now), ct);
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
                JsonSerializer.Serialize(new { before = stateBefore.ToString(), after = nameof(PrebillState.Canceled), released = entries.Count, instalments = instalments.Count })));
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

    /// <summary>The last line of a page: its section's position and its ordinal there.</summary>
    private readonly record struct LineCursor(int Position, int Ordinal)
    {
        public override string ToString() => OpaqueCursor.Encode($"{Position.ToString(CultureInfo.InvariantCulture)}_{Ordinal.ToString(CultureInfo.InvariantCulture)}");

        public static LineCursor? Parse(string? text) =>
            text is null ? null
            : OpaqueCursor.Decode(text)?.Split('_') is [var p, var o] && int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var position)
                && int.TryParse(o, NumberStyles.None, CultureInfo.InvariantCulture, out var ordinal)
                ? new LineCursor(position, ordinal)
                : null;
    }
}

public sealed record PrebillQuery(PrebillState? State, Guid? ClientId, Guid? ArrangementId, Guid? BatchId, Guid? BillingAttorneyId, DateOnly? FeesTo, string? After, int PageSize, string? Tab = null);

/// <summary>Counts per tab: <paramref name="Reviewed"/> both roll-up states; <paramref name="MineToReview"/> the <i>Minhas revisões</i> tab.</summary>
public sealed record PrebillCounts(int InReview, int Canceled, int All, int Reviewed = 0, int MineToReview = 0);

/// <summary>
/// The sections of a Pre-bill per state (prebill-review §3.15 cards): <paramref name="WithoutReviewer"/> <i>Sem revisor</i>,
/// <paramref name="MineOpen"/> the User's sections not concluded, <paramref name="Mine"/> all of the User's.
/// </summary>
public sealed record PrebillSectionCounts(int Pending, int InReview, int Returned, int Concluded, int ConcludedWithRestrictions, int WithoutReviewer, int MineOpen, int Mine);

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

/// <summary>
/// The summary (prebill-review §3.14). <paramref name="Payors"/> counts the snapshot's Payors; <paramref name="TopPayors"/> are the
/// first 10 by net (by position without amounts). The snapshot comes without <c>payors</c> and <c>coverage</c>.
/// <paramref name="Sections"/>, <paramref name="SectionsTruncated"/> and <paramref name="PayorAmounts"/> are deprecated: null unless
/// asked with <c>include=sections</c>; the paged section and Payor endpoints replace them, and plan step 4 removes them.
/// </summary>
public sealed record PrebillView(
    Guid Id, long Number, PrebillState State, PrebillClient? Client, ArrangementRef? Arrangement, DateOnly? FeesFrom, DateOnly FeesTo, IReadOnlyList<string> ItemKinds,
    string Currency, Guid? BillingAttorneyId, Guid? BillingOfficeId, PrebillTotals? Totals, int Matters, int Lines, int Minutes, int Payors, bool ValuesChanged,
    decimal? ValuesChangedBy, JsonNode? Snapshot, string EngineVersion, IReadOnlyList<PrebillPayorView> TopPayors,
    IReadOnlyList<PrebillSectionView>? Sections, bool SectionsTruncated, IReadOnlyList<PrebillPayorAmountView>? PayorAmounts,
    IReadOnlyList<Guid> BillingIssueIds, Guid? BatchId, string GeneratedBy, DateTimeOffset GeneratedAt, string? CanceledBy, DateTimeOffset? CanceledAt,
    string? CancelReason, int Version, PrebillSectionCounts? SectionStates = null);

public sealed record PrebillLineView(
    Guid Id, PrebillLineKind Kind, Guid SourceId, Guid MatterId, int MatterPosition, DateOnly Day, Guid? BilledAsId, string? BilledAs, string? Narrative, string? ActivityType,
    Guid? CategoryId, Guid? InvoiceCategoryId, int? Minutes,
    decimal? Rate, string? RateCurrency, decimal? Value, decimal Factor, string? ReviewState, string? Instalment);

public sealed record PrebillLinePage(IReadOnlyList<PrebillLineView> Items, string? Next, int PageSize);

public sealed record PrebillEventView(PrebillEventKind Kind, DateTimeOffset At, string By, int Version, string? Reason, string? Detail);

public sealed record PrebillEventPage(IReadOnlyList<PrebillEventView> Items, string? Next, int PageSize);
