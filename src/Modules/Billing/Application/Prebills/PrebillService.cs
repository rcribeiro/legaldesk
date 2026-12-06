using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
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
    ICategoryDirectory categories, BillingClock clock, IPrebillItemProgress itemProgress,
    LegalDesk.Platform.Tenancy.Contracts.Caching.BoundedCache<PrebillLineSummaries> summaries, LegalDesk.Platform.Tenancy.Contracts.ITenantContext tenant,
    LegalDesk.Platform.Tenancy.Contracts.ITenantScopeFactory scopes, PrebillLineFilterOptions filterOptions)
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

    /// <summary>The list's tab <i>Encaminhadas</i> (invoices.md §3.4.5): both forwarded states, where the bulk <i>Emitir</i> works.</summary>
    public const string ForwardedTab = "forwarded";

    /// <summary>The list's tab <i>Minuta emitida</i>.</summary>
    public const string DraftIssuedTab = "draft-issued";

    /// <summary>The list's tab <i>Faturadas</i>.</summary>
    public const string InvoicedTab = "invoiced";

    /// <summary>
    /// The Pre-bills list's filter and sort fields (the <c>f</c> and <c>sort</c> parameters, docs/ux/list-parity.md): the number (equals,
    /// a range; sorted either way) and the generation time (the default order, newest first). Each order pages by its own keyset over its
    /// own index: <c>prebill_number</c> (unique) or (state, generated_at, id); the other filters stay the list's own parameters.
    /// </summary>
    public static readonly ListFields<Prebill> Fields = new ListFields<Prebill>()
        .Number("number", p => p.Number)
        .Instant("generatedAt", p => p.GeneratedAt)
        .ThenBy(p => p.Id)
        .SortByDefault("-generatedAt");

    /// <summary>
    /// The list's <c>sort</c> and <c>f</c>, as <see cref="Fields"/> reads them, and one more rule: the generation time sorts newest first
    /// only (the list pages by that keyset), so <c>sort=generatedAt</c> is refused rather than ignored.
    /// </summary>
    public static bool TryParseList(string? sort, IEnumerable<string>? f, out ListCriteria<Prebill> criteria, out IReadOnlyList<ListProblem> problems)
    {
        if (!Fields.TryParse(sort, f, out criteria, out problems))
        {
            return false;
        }

        if (criteria.Sort is [{ Field.Name: "generatedAt", Descending: false }, ..])
        {
            problems = [new ListProblem("sort", "unknown-sort-field", "The prebills list sorts by generation time newest first only (sort=-generatedAt).")];
            return false;
        }

        return true;
    }

    /// <summary>Whether the list is sorted by number (ascending or not), rather than newest first.</summary>
    internal static bool? ByNumber(ListCriteria<Prebill>? criteria) =>
        criteria?.Sort is [{ Field.Name: "number", Descending: var descending }, ..] ? descending : null;

    /// <summary>The Pre-bills a tab other than <i>Minhas revisões</i> shows, or null for that tab or none.</summary>
    internal static IQueryable<Prebill> InTab(IQueryable<Prebill> query, string? tab) => tab switch
    {
        ReviewedTab => query.Where(p => p.State == PrebillState.Reviewed || p.State == PrebillState.ReviewedWithRestrictions),
        ForwardedTab => query.Where(p => p.State == PrebillState.ForwardedDraft || p.State == PrebillState.ForwardedInvoice),
        DraftIssuedTab => query.Where(p => p.State == PrebillState.DraftIssued),
        InvoicedTab => query.Where(p => p.State == PrebillState.Invoiced),
        _ => query,
    };

    /// <summary>
    /// Sees every Pre-bill: <c>prebills.view</c>, or a review Permission ("view follows edit", access-by-permission §3.5). Others see
    /// only the Pre-bills where they are, or were, a Section Reviewer (prebill-review §3.2 "Visibility").
    /// </summary>
    public static bool MaySeeAll(Actor actor) =>
        actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.PrebillsView) || actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.PrebillsReviewEdit)
        || actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.PrebillsDelegate) || actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.PrebillsRecall);

    /// <summary>
    /// Whether the User may read this Pre-bill (<see cref="MaySeeAll"/>, or a reviewer of one of its sections whose Active Profile grants
    /// <c>prebills.review-own</c>, owner decision 2026-12-04): 2 queries at most.
    /// </summary>
    public async Task<bool> MaySeeAsync(Guid prebillId, Actor actor, CancellationToken ct)
    {
        if (MaySeeAll(actor))
        {
            return true;
        }

        if (!PrebillReviewerRights.ActsAsReviewer(actor))
        {
            return false;
        }

        var me = await professionals.OfLoginAsync(actor.Login, ct);
        return me is { } m && await db.PrebillReviewers.AnyAsync(r => r.ProfessionalId == m && r.PrebillId == prebillId, ct);
    }

    /// <summary>The Pre-bills matching the list's filters (Client, arrangement, batch, billing attorney, fees to), before visibility and tab.</summary>
    internal IQueryable<Prebill> Filtered(PrebillQuery q)
    {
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

        return q.Criteria is { } criteria ? criteria.Filter(filtered) : filtered;
    }

    /// <summary>
    /// The Pre-bills the User sees with these filters (<see cref="MaySeeAll"/>, or those they review), with the <i>Minhas revisões</i>
    /// query and the User's Professional when they may review.
    /// </summary>
    internal async Task<(IQueryable<Prebill> Visible, IQueryable<Prebill> Mine, Guid? Me)> VisibleAsync(PrebillQuery q, Actor actor, CancellationToken ct)
    {
        var filtered = Filtered(q);
        // "Minhas revisões" (prebill-review §3.2): the open Pre-bills where the User reviews, or reviewed, a section (in its flow, its
        // reviewer, or delegated away), by the (professional_id, prebill_id) index; a section concluded stays there until forwarded.
        // Only a User whose Active Profile lets them review has "Minhas revisões" (owner decision 2026-12-04).
        var me = PrebillReviewerRights.ActsAsReviewer(actor) ? await professionals.OfLoginAsync(actor.Login, ct) : null;
        var mine = me is { } m
            ? filtered.Where(p => PrebillStates.Open.Contains(p.State) && db.PrebillReviewers.Any(r => r.ProfessionalId == m && r.PrebillId == p.Id))
            : filtered.Where(p => false);
        return (MaySeeAll(actor) ? filtered : mine, mine, me); // a Section Reviewer without prebills.view sees only the Pre-bills they review
    }

    public async Task<PrebillPage> ListAsync(PrebillQuery q, Actor actor, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 25, 100);
        var (filtered, mine, me) = await VisibleAsync(q, actor, ct);
        var after = Cursor.Parse(q.After);
        PrebillCounts? counts = null;
        if (string.IsNullOrEmpty(q.After))
        {
            var byState = await filtered.GroupBy(p => p.State).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            counts = new PrebillCounts(
                byState.Where(s => s.Key == PrebillState.InReview).Sum(s => s.Count),
                byState.Where(s => s.Key == PrebillState.Canceled).Sum(s => s.Count),
                byState.Sum(s => s.Count),
                byState.Where(s => s.Key == PrebillState.Reviewed || s.Key == PrebillState.ReviewedWithRestrictions).Sum(s => s.Count),
                me is null ? 0 : await mine.CountAsync(ct))
            {
                Forwarded = byState.Where(s => s.Key == PrebillState.ForwardedDraft || s.Key == PrebillState.ForwardedInvoice).Sum(s => s.Count),
                ForwardedDraft = byState.Where(s => s.Key == PrebillState.ForwardedDraft).Sum(s => s.Count),
                ForwardedInvoice = byState.Where(s => s.Key == PrebillState.ForwardedInvoice).Sum(s => s.Count),
                DraftIssued = byState.Where(s => s.Key == PrebillState.DraftIssued).Sum(s => s.Count),
                Invoiced = byState.Where(s => s.Key == PrebillState.Invoiced).Sum(s => s.Count),
            };
        }

        var query = q.Tab == MineToReview ? mine
            : q.Tab is ReviewedTab or ForwardedTab or DraftIssuedTab or InvoicedTab ? InTab(filtered, q.Tab)
            : q.State is { } state ? filtered.Where(p => p.State == state) : filtered;
        // Newest first by (generated_at, id), or by number (unique, its own index) when the User sorted by it.
        var byNumber = ByNumber(q.Criteria);
        IQueryable<Prebill> ordered;
        if (byNumber is { } descending)
        {
            var from = NumberCursor(q.After);
            ordered = descending
                ? (from is { } n ? query.Where(p => p.Number < n) : query).OrderByDescending(p => p.Number)
                : (from is { } m ? query.Where(p => p.Number > m) : query).OrderBy(p => p.Number);
        }
        else
        {
            if (after is { } c)
            {
                query = query.Where(p => p.GeneratedAt <= c.At && (p.GeneratedAt < c.At || (p.GeneratedAt == c.At && p.Id.CompareTo(c.Id) < 0)));
            }

            ordered = query.OrderByDescending(p => p.GeneratedAt).ThenByDescending(p => p.Id);
        }

        var rows = await ordered.Take(pageSize + 1)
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
        // Minhas revisões: how many sections of each Pre-bill on the page are the User's to review now ("Revisar meus N casos ›",
        // prebill-review-ux-v2 §5.1), one grouped count over the page's ≤ 100 Pre-bills.
        Dictionary<Guid, int>? mineOpen = null;
        if (q.Tab == MineToReview && me is { } reviewer && page.Count > 0)
        {
            var ids = page.Select(p => p.Id).ToList();
            mineOpen = await db.PrebillMatters.AsNoTracking()
                .Where(s => ids.Contains(s.PrebillId) && s.ReviewerProfessionalId == reviewer
                    && (s.State == PrebillSectionState.Pending || s.State == PrebillSectionState.InReview || s.State == PrebillSectionState.Returned))
                .GroupBy(s => s.PrebillId).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        }

        // The page's Pre-bills with an issue still waiting or running (invoices.md §3.4.5): "Na fila desde 16:11" or "Emitindo", so the
        // list never says an issue runs while nobody picked it up. Only forwarded or issuing rows can have one; one query by the unit's
        // prebill_id index over ≤ 100 ids.
        var waiting = page.Where(p => p.State is PrebillState.ForwardedDraft or PrebillState.ForwardedInvoice or PrebillState.DraftIssued or PrebillState.Issuing)
            .Select(p => p.Id).ToList();
        var pending = waiting.Count == 0 ? [] : await (
                from u in db.IssueRequestUnits.AsNoTracking()
                join r in db.IssueRequests.AsNoTracking() on u.RequestId equals r.Id
                where waiting.Contains(u.PrebillId) && u.Outcome == IssueUnitOutcome.Pending
                    && (r.State == IssueRequestState.Queued || r.State == IssueRequestState.Running)
                select new { u.PrebillId, r.State, r.CreatedAt }).ToListAsync(ct);
        var issues = pending.GroupBy(x => x.PrebillId).ToDictionary(
            g => g.Key,
            g => g.Any(x => x.State == IssueRequestState.Running)
                ? new PendingIssue(IssueRequestState.Running, g.Min(x => x.CreatedAt))
                : new PendingIssue(IssueRequestState.Queued, g.Min(x => x.CreatedAt)));
        var list = page.Select(p => new PrebillRow(
            p.Id, p.Number, p.State, Client(p.ClientId, clientNames), arrangements.GetValueOrDefault(p.ArrangementId), p.FeesFrom, p.FeesTo, p.Currency,
            p.MatterCount, p.LineCount, p.Minutes, amounts ? p.FeesNet : null, amounts ? p.Total : null, p.BatchId, p.GeneratedAt, p.GeneratedBy, p.Version,
            mineOpen is null ? null : mineOpen.GetValueOrDefault(p.Id))
        { Issue = issues.GetValueOrDefault(p.Id) }).ToList();
        var next = rows.Count <= pageSize ? null
            : byNumber is null ? new Cursor(page[^1].GeneratedAt, page[^1].Id).ToString()
            : NumberCursorPrefix + page[^1].Number.ToString(CultureInfo.InvariantCulture);
        return new PrebillPage(list, next, pageSize, counts);
    }

    /// <summary>
    /// The Pre-bill's summary (docs/specs/prebill-review.md §3.14): header, totals, the top Payors by net and the snapshot without its
    /// per-Payor and per-Matter arrays. Never Payors × Matters: sections, Payors and lines have their own paged endpoints, so the
    /// summary's size does not grow with the Pre-bill (§4: ≤ 50 KB).
    /// </summary>
    /// <param name="reviewer">The User's Professional, as their screen knows it: the summary counts that Professional's sections (§3.15 "Meus casos").</param>
    public async Task<PrebillView?> GetAsync(Guid id, Actor actor, CancellationToken ct, Guid? reviewer = null)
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
        if (snapshot is JsonObject o)
        {
            // Hundreds of Payors with their contacts, hundreds of covered Matters: read on the Payors tab, one Payor at a time.
            o.Remove("payors");
            o.Remove("coverage");
        }

        // Sections per state, without a reviewer and mine still open (the summary's cards, §3.15): one grouped query on (prebill_id, state).
        var me = reviewer;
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
            issues, prebill.BatchId, prebill.GeneratedBy, prebill.GeneratedAt, prebill.CanceledBy, prebill.CanceledAt, prebill.CancelReason, prebill.Version, sectionStates)
        {
            ItemStatus = await ItemStatusAsync(prebill, ct),
            LineFacts = prebill.LineFacts,
            SectionNames = prebill.SectionNames,
        };
    }

    /// <summary>
    /// The item-status generation and how far Time &amp; Expense got with it (invoices.md §3.4.1): the progress is read (one query by key
    /// in Time &amp; Expense) only while a generation is being applied.
    /// </summary>
    private async Task<PrebillItemStatusView> ItemStatusAsync(Prebill prebill, CancellationToken ct)
    {
        int? progress = null;
        if (prebill.ItemsMarking)
        {
            var applied = await itemProgress.GetAsync(prebill.Id, ct);
            progress = applied is { } a && a.Generation == prebill.ItemStatusGeneration && a.Total > 0 ? (int)Math.Min(99L, a.Applied * 100L / a.Total) : 0;
        }

        return new PrebillItemStatusView(prebill.ItemStatusGeneration, prebill.ItemStatusDone, progress);
    }

    /// <summary>
    /// One section's (or every section's) lines in their default order, by keyset on (section position, line ordinal), at most 200 a
    /// page. A section is named by its position (prebill-review §4), so the page is one range of the unique index
    /// (prebill_id, matter_position, line_ordinal); a Matter id is looked up to its position first. 4 queries at most whatever the
    /// Pre-bill's size.
    /// </summary>
    /// <param name="at">
    /// A scrollbar jump in the lines grid (§3.15): the page from the first line whose ordinal is above <paramref name="at"/>, one seek
    /// in the index whatever the section's size (never OFFSET, ADR-0048); exact, since a section's ordinals run 1..n (respread closes
    /// the gaps it makes, <see cref="LineOrdinals"/>), and its <c>next</c> continues by keyset. Only with a section and without
    /// <paramref name="after"/>.
    /// </param>
    /// <param name="fromPosition">
    /// Every section's lines from the first line of section <paramref name="fromPosition"/> on, across sections (prebill-review-ux-v2
    /// §11: Todos os casos reads many small sections in one page); the same seek. Only without a section, <paramref name="after"/> or
    /// <paramref name="at"/>.
    /// </param>
    /// <param name="before">
    /// A filtered or sorted read from the end (ux-v2 §11 "Última página"): the lines before this cursor, a backward page's
    /// <c>previous</c>. Only with a view, never with <paramref name="after"/> or <paramref name="last"/>.
    /// </param>
    /// <param name="last">A filtered or sorted read's last lines (1 to 200): the list's last page, read from its end.</param>
    public async Task<Outcome<PrebillLinePage>> LinesAsync(Guid id, Guid? matterId, int? matterPosition, PrebillLineKind? kind, string? after, int pageSize, Actor actor, CancellationToken ct, int? at = null, int? fromPosition = null, LineQuery? view = null, string? before = null, int? last = null)
    {
        if (view is { Active: true } && (matterId is null && matterPosition is null || at is not null || fromPosition is not null || kind is not null))
        {
            return Outcome<PrebillLinePage>.Invalid("f", "filter-needs-section", "A filtered or sorted read names one section, with no place, kind or first section.");
        }

        var backward = before is not null || last is not null;
        if (backward && (view is not { Active: true } || view.Narrative is not null || !string.IsNullOrEmpty(after) || (before is not null && last is not null) || last is < 1 or > 200))
        {
            return Outcome<PrebillLinePage>.Invalid(last is null ? "before" : "last", "invalid-backward-read",
                "Reading from the end needs a filter or sort without Descrição, and either last (1 to 200) or before, never after.");
        }

        if (at is not null && (at < 0 || !string.IsNullOrEmpty(after) || (matterId is null && matterPosition is null)))
        {
            return Outcome<PrebillLinePage>.Invalid("at", "invalid-at", "A place in the list needs a section and no page link.");
        }

        if (fromPosition is not null && (fromPosition < 1 || at is not null || !string.IsNullOrEmpty(after) || matterId is not null || matterPosition is not null))
        {
            return Outcome<PrebillLinePage>.Invalid("fromPosition", "invalid-from-position", "Reading from a section needs no section, page link or place.");
        }

        pageSize = Math.Clamp(pageSize, 1, 200);
        // A view's cursor is its own (a sorted page's keys): read by the filtered path below.
        var cursor = view is { Active: true } ? null : LineCursor.Parse(after);
        if (cursor is null && !string.IsNullOrEmpty(after) && view is not { Active: true })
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

        if (view is { Active: true })
        {
            view = await ResolvePlacesAsync(view, ct);
            return backward
                ? await BackwardLinesAsync(id, matterPosition!.Value, view, before, last ?? pageSize, actor, ct)
                : view.Narrative is not null
                    ? await NarrativeLinesAsync(id, matterPosition!.Value, view, after, pageSize, actor, ct)
                    : await FilteredLinesAsync(id, matterPosition!.Value, view, after, pageSize, actor, ct);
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
        else if (fromPosition is { } first)
        {
            query = query.Where(l => l.MatterPosition >= first);
        }

        var rows = await Project(query.OrderBy(l => l.MatterPosition).ThenBy(l => l.LineOrdinal).Take(pageSize + 1)).ToListAsync(ct);
        if (rows.Count == 0 && matterId is null && !await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return Outcome<PrebillLinePage>.Missing();
        }

        var page = rows.Take(pageSize).ToList();
        var next = rows.Count > pageSize ? new LineCursor(page[^1].MatterPosition, page[^1].LineOrdinal).ToString() : null;
        return Outcome<PrebillLinePage>.Ok(new PrebillLinePage(await ViewsAsync(page, actor, ct), next, pageSize));
    }

    /// <summary>These lines of a Pre-bill as the lines page shows them (≤ 500, after a review edit), in section and line order.</summary>
    public async Task<IReadOnlyList<PrebillLineView>> LinesByIdAsync(Guid id, IReadOnlyCollection<Guid> lineIds, Actor actor, CancellationToken ct)
    {
        var rows = new List<LineRow>(lineIds.Count);
        foreach (var chunk in lineIds.Distinct().Chunk(500))
        {
            var list = chunk.ToList();
            rows.AddRange(await Project(db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && list.Contains(l.Id))).ToListAsync(ct));
        }

        return await ViewsAsync([.. rows.OrderBy(r => r.MatterPosition).ThenBy(r => r.LineOrdinal)], actor, ct);
    }

    private static IQueryable<LineRow> Project(IQueryable<PrebillLine> query) => query.Select(LineColumns);

    /// <summary>The columns of a line the page reads (<see cref="Project"/>), as an expression a keyset page can carry.</summary>
    private static readonly System.Linq.Expressions.Expression<Func<PrebillLine, LineRow>> LineColumns = l => new LineRow(
        l.Id, l.Kind, l.SourceId, l.MatterId, l.MatterPosition, l.LineOrdinal, l.Day, l.BilledAsId, l.CategoryId, l.InvoiceCategoryId, l.Minutes, l.Rate, l.RateCurrency,
        l.Value, l.Factor, l.ReviewState, l.Instalment, l.State, l.Edited, l.OriginalMinutes, l.OriginalValue, l.ChangedFields, l.OriginalBillable, l.OriginalBilledAsId,
        l.OriginalDay, l.OriginalActivityTypeId, l.OriginalProductiveMinutes);

    /// <summary>
    /// The page's views: the entries' Narrative, Activity Type, times, review states and version (read from the entry, which changes
    /// only through this Pre-bill while on it: ADR-0057 §1) and the billed-as Professionals' names, one query each for the page, never one
    /// per line.
    /// </summary>
    private async Task<IReadOnlyList<PrebillLineView>> ViewsAsync(IReadOnlyList<LineRow> page, Actor actor, CancellationToken ct)
    {
        var amounts = actor.Can(ViewAmounts);
        var sources = page.Where(l => l.Kind != PrebillLineKind.Instalment).Select(l => l.SourceId).ToList();
        var texts = sources.Count == 0 ? new Dictionary<Guid, PrebillTimeText>() : await items.TextsAsync(sources, ct);
        // The billed-as and the worked-by Professionals named in one call (the grid's "por …" when they differ, ux-v2 §3), and an edited
        // line's original billed-as ("era …", ux-v2 §8).
        var billedAs = page.Where(l => l.BilledAsId is not null).Select(l => l.BilledAsId!.Value)
            .Concat(page.Where(l => l.Edited && l.OriginalBilledAsId is not null && l.OriginalBilledAsId != l.BilledAsId).Select(l => l.OriginalBilledAsId!.Value))
            .Concat(texts.Values.Where(t => t.Facts is not null).Select(t => t.Facts!.ProfessionalId)).Distinct().ToList();
        var names = billedAs.Count == 0 ? new Dictionary<Guid, ProfessionalSummary>() : await professionals.GetAsync(billedAs, clock.Today, ct);
        return [.. page.Select(l =>
        {
            var text = texts.GetValueOrDefault(l.SourceId);
            var facts = text?.Facts;
            return new PrebillLineView(
                l.Id, l.Kind, l.SourceId, l.MatterId, l.MatterPosition, l.Day, l.BilledAsId,
                l.BilledAsId is { } who && names.GetValueOrDefault(who) is { } p ? $"{p.Initials} · {p.Name}" : null,
                text?.Narrative, text?.ActivityType,
                l.CategoryId, l.InvoiceCategoryId, l.Minutes,
                amounts ? l.Rate : null, l.RateCurrency, amounts ? l.Value : null, l.Factor, facts?.ReviewState ?? l.ReviewState, InstalmentFor(l.Instalment, amounts))
            {
                State = l.State,
                Edited = l.Edited,
                ChangedFields = Changes(l, amounts),
                OriginalMinutes = l.Edited ? l.OriginalMinutes : null,
                OriginalValue = amounts && l.Edited ? l.OriginalValue : null,
                OriginalBillable = l.Edited ? l.OriginalBillable : null,
                OriginalBilledAsId = l.Edited ? l.OriginalBilledAsId : null,
                OriginalBilledAs = l.Edited && l.OriginalBilledAsId is { } was && names.GetValueOrDefault(was) is { } o ? $"{o.Initials} · {o.Name}" : null,
                OriginalDay = l.Edited ? l.OriginalDay : null,
                OriginalActivityTypeId = l.Edited ? l.OriginalActivityTypeId : null,
                OriginalProductiveMinutes = l.Edited ? l.OriginalProductiveMinutes : null,
                WorkedMinutes = facts?.WorkedMinutes,
                ProductiveMinutes = facts?.ProductiveMinutes,
                Billable = facts?.Billable,
                ActivityTypeId = facts?.ActivityTypeId,
                ProfessionalId = facts?.ProfessionalId,
                WorkedBy = facts?.ProfessionalId is { } worker && names.GetValueOrDefault(worker) is { } w ? $"{w.Initials} · {w.Name}" : null,
                EntryVersion = facts?.Version,
                ActivityZeroesTime = text?.ActivityZeroesTime ?? false,
            };
        })];
    }

    /// <summary>
    /// The fields an edited line changed (ux-v2 §8: stored, compared in its last edit) and, with amounts, whether its value differs from
    /// the original value (revaluations after an edit included); nothing on a line that isn't edited.
    /// </summary>
    private static int Changes(LineRow l, bool amounts) =>
        !l.Edited ? 0 : (int)(l.ChangedFields | (amounts && l.OriginalValue is { } v && Money.Round(v) != Money.Round(l.Value) ? PrebillLineChanges.Value : PrebillLineChanges.None));

    private sealed record LineRow(
        Guid Id, PrebillLineKind Kind, Guid SourceId, Guid MatterId, int MatterPosition, int LineOrdinal, DateOnly Day, Guid? BilledAsId, Guid? CategoryId,
        Guid? InvoiceCategoryId, int? Minutes, decimal? Rate, string? RateCurrency, decimal Value, decimal Factor, string? ReviewState, string? Instalment,
        PrebillLineState State, bool Edited, int? OriginalMinutes, decimal? OriginalValue, PrebillLineChanges ChangedFields, bool? OriginalBillable,
        Guid? OriginalBilledAsId, DateOnly? OriginalDay, Guid? OriginalActivityTypeId, int? OriginalProductiveMinutes);

    /// <summary>Whether an instalment line's text says this Pre-bill corrected it, and the corrected value the instalment held before.</summary>
    private static (decimal? Before, bool Wrote)? CorrectionWritten(string? detail)
    {
        // Only a line emission wrote as an object carries a trace; any other text (older or hand-written detail) restores nothing.
        if (string.IsNullOrEmpty(detail) || !detail.TrimStart().StartsWith('{'))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(detail) is JsonObject node && node["correction"] is not null
                ? (node["correctedValue"] is JsonValue v && v.TryGetValue<decimal>(out var before) ? before : null, true)
                : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The Exchange Rates the Pre-bill used (billing-methods-m3b.md §3.4, §3.9 "Câmbio da pré-fatura"): one row per pair, a handful; none
    /// in one currency. Rates are not amounts (§3.9): every User who sees the Pre-bill sees them. One query (a second only when none).
    /// </summary>
    public async Task<IReadOnlyList<PrebillExchangeRateView>?> ExchangeRatesAsync(Guid id, CancellationToken ct)
    {
        var rows = await db.PrebillExchangeRates.AsNoTracking().Where(r => r.PrebillId == id).OrderBy(r => r.FromCurrency).ThenBy(r => r.ToCurrency)
            .Select(r => new PrebillExchangeRateView(r.FromCurrency, r.ToCurrency, r.Rate, r.ReferenceDate, r.RateDate, r.Source, r.Bulletin, r.Inverted, r.LookbackDays))
            .ToListAsync(ct);
        return rows.Count == 0 && !await db.Prebills.AnyAsync(p => p.Id == id, ct) ? null : rows;
    }

    /// <summary>
    /// The Pre-bill's events, newest first, by keyset on (at, id), 50 a page (prebill-review §3.14: review adds one per act). Without
    /// <c>billing.view-amounts</c> each detail keeps only <see cref="EventDetailWithoutAmounts"/>.
    /// </summary>
    public async Task<Outcome<PrebillEventPage>> HistoryAsync(
        Guid id, string? after, int pageSize, Actor actor, CancellationToken ct, ListCriteria<PrebillEvent>? criteria = null)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        if (criteria is not null)
        {
            return await ArrangedHistoryAsync(id, criteria, after, pageSize, actor, ct);
        }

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
            .Select(e => new { e.Id, View = new PrebillEventView(e.Kind, e.At, e.By, e.Version, e.Reason, e.Detail, e.Id) }).ToListAsync(ct);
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
    /// The Histórico tab's sort and filter (ux-v2 §6 "Other grids", step 8c): the event, who and when, in the database over the
    /// Pre-bill's events (its range of the <c>(prebill_id, at, id)</c> index; a few thousand at most), keyset in any order (ADR-0048).
    /// When sorts but doesn't filter (the list grammar has no instant conditions).
    /// </summary>
    public static readonly ListFields<PrebillEvent> HistoryFields = new ListFields<PrebillEvent>()
        .Enum("kind", e => e.Kind)
        .Text("by", e => e.By)
        .Instant("at", e => e.At)
        .ThenBy(e => e.Id);

    /// <summary>A filtered or sorted read of the history (newest first when only filtered): one query, two when the page is empty.</summary>
    private async Task<Outcome<PrebillEventPage>> ArrangedHistoryAsync(Guid id, ListCriteria<PrebillEvent> criteria, string? after, int pageSize, Actor actor, CancellationToken ct)
    {
        if (criteria.CursorProblems(after).Count > 0)
        {
            return InvalidCursor<PrebillEventPage>();
        }

        var query = criteria.Filter(db.PrebillEvents.AsNoTracking().Where(e => e.PrebillId == id));
        var page = await criteria.PageAsync(query, db.Database, e => new PrebillEventView(e.Kind, e.At, e.By, e.Version, e.Reason, e.Detail, e.Id), after, pageSize, ct);
        if (page.Items.Count == 0 && after is null && !await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return Outcome<PrebillEventPage>.Missing();
        }

        var amounts = actor.Can(ViewAmounts);
        return Outcome<PrebillEventPage>.Ok(new PrebillEventPage(
            page.Items.Select(e => amounts ? e : e with { Detail = Gate(e.Detail, EventDetailWithoutAmounts) }).ToList(), page.Next, pageSize));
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
        "action", "refused",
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
            if (prebill.Version != version || !PrebillStates.IsCancellable(prebill.State))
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
                .Select(l => new { l.SourceId, l.Instalment }).ToListAsync(ct);
            // One this Pre-bill corrected (its line carries the trace, billing-methods-m3b.md §3.3) gets back the corrected value it held
            // before, a migrated one included; the others keep theirs.
            var written = instalments.ToDictionary(l => l.SourceId, l => CorrectionWritten(l.Instalment));
            foreach (var chunk in written.Keys.Chunk(500))
            {
                var ids = chunk.ToList();
                foreach (var instalment in await db.Instalments.Where(i => ids.Contains(i.Id)).ToListAsync(ct))
                {
                    instalment.Release(actor.Login, now, written[instalment.Id]);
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

    /// <summary>A page cursor of the list sorted by number: the last number shown.</summary>
    private const string NumberCursorPrefix = "n";

    /// <summary>The number a by-number cursor holds; null for none (or a cursor of the other order, which then starts from the top).</summary>
    private static long? NumberCursor(string? text) =>
        text is { Length: > 1 } && text.StartsWith(NumberCursorPrefix, StringComparison.Ordinal)
            && long.TryParse(text.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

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

/// <param name="Criteria">The list's <c>f</c> and <c>sort</c> (<see cref="PrebillService.Fields"/>): the number filter and the order; null: none, newest first.</param>
public sealed record PrebillQuery(
    PrebillState? State, Guid? ClientId, Guid? ArrangementId, Guid? BatchId, Guid? BillingAttorneyId, DateOnly? FeesTo, string? After, int PageSize, string? Tab = null,
    ListCriteria<Prebill>? Criteria = null);

/// <summary>Counts per tab: <paramref name="Reviewed"/> both roll-up states; <paramref name="MineToReview"/> the <i>Minhas revisões</i> tab.</summary>
public sealed record PrebillCounts(int InReview, int Canceled, int All, int Reviewed = 0, int MineToReview = 0)
{
    /// <summary>The <i>Encaminhadas</i> tab: both forwarded states; with each one's count, for the bulk issue's document (invoices.md §3.4.5).</summary>
    public int Forwarded { get; init; }

    public int ForwardedDraft { get; init; }

    public int ForwardedInvoice { get; init; }

    public int DraftIssued { get; init; }

    public int Invoiced { get; init; }
}

/// <summary>
/// The sections of a Pre-bill per state (prebill-review §3.15 cards): <paramref name="WithoutReviewer"/> <i>Sem revisor</i>,
/// <paramref name="MineOpen"/> the User's sections not concluded, <paramref name="Mine"/> all of the User's.
/// </summary>
public sealed record PrebillSectionCounts(int Pending, int InReview, int Returned, int Concluded, int ConcludedWithRestrictions, int WithoutReviewer, int MineOpen, int Mine);

public sealed record PrebillClient(Guid Id, string Code, string Name);

/// <param name="MineOpen">On the Minhas revisões tab only: the sections the User reviews now (not concluded); null elsewhere.</param>
public sealed record PrebillRow(
    Guid Id, long Number, PrebillState State, PrebillClient? Client, ArrangementRef? Arrangement, DateOnly? FeesFrom, DateOnly FeesTo, string Currency,
    int Matters, int Lines, int Minutes, decimal? FeesNet, decimal? Total, Guid? BatchId, DateTimeOffset GeneratedAt, string GeneratedBy, int Version,
    int? MineOpen = null)
{
    /// <summary>An issue of this Pre-bill still queued (since when) or running; null when none waits.</summary>
    public PendingIssue? Issue { get; init; }
}

/// <summary>An issue that hasn't ended: <see cref="IssueRequestState.Queued"/> (no worker took it yet) or running, queued at <paramref name="QueuedAt"/>.</summary>
public sealed record PendingIssue(IssueRequestState State, DateTimeOffset QueuedAt);

public sealed record PrebillPage(IReadOnlyList<PrebillRow> Items, string? Next, int PageSize, PrebillCounts? Counts);

public sealed record PrebillTotals(decimal FeesGross, decimal Discounts, decimal FeesNet, decimal Expenses, decimal Total);

/// <param name="Month">The month whose fees the line discounts (first day), when the Pre-bill is split by month; null otherwise.</param>
public sealed record PrebillDiscountView(Guid? PayorId, string Source, string Label, decimal? Percent, decimal? Base, decimal? Amount, bool Itemised, int Position, DateOnly? Month);

/// <summary>
/// The summary (prebill-review §3.14). <paramref name="Payors"/> counts the snapshot's Payors; <paramref name="TopPayors"/> are the
/// first 10 by net (by position without amounts). The snapshot comes without <c>payors</c> and <c>coverage</c>.
/// </summary>
public sealed record PrebillView(
    Guid Id, long Number, PrebillState State, PrebillClient? Client, ArrangementRef? Arrangement, DateOnly? FeesFrom, DateOnly FeesTo, IReadOnlyList<string> ItemKinds,
    string Currency, Guid? BillingAttorneyId, Guid? BillingOfficeId, PrebillTotals? Totals, int Matters, int Lines, int Minutes, int Payors, bool ValuesChanged,
    decimal? ValuesChangedBy, JsonNode? Snapshot, string EngineVersion, IReadOnlyList<PrebillPayorView> TopPayors,
    IReadOnlyList<Guid> BillingIssueIds, Guid? BatchId, string GeneratedBy, DateTimeOffset GeneratedAt, string? CanceledBy, DateTimeOffset? CanceledAt,
    string? CancelReason, int Version, PrebillSectionCounts? SectionStates = null)
{
    /// <summary>The item-status generation (invoices.md §3.4.1): the screens wait while <c>done</c> is below <c>generation</c>.</summary>
    public PrebillItemStatusView? ItemStatus { get; init; }

    /// <summary>Its lines carry the entry's facts the filter reads (step 8b2a); false on older Pre-bills, whose filter doesn't offer them.</summary>
    public bool LineFacts { get; init; }

    /// <summary>Its sections carry the names the navigator sorts by on the server (step 8b2c); false on older Pre-bills.</summary>
    public bool SectionNames { get; init; }
}

/// <summary>
/// A Pre-bill's item-status generation <paramref name="Generation"/>, the last one applied <paramref name="Done"/>, and while they differ
/// the share of its time lines already applied, 0 to 99 (<paramref name="Progress"/>; null when none is being applied).
/// </summary>
public sealed record PrebillItemStatusView(int Generation, int Done, int? Progress);

public sealed record PrebillLineView(
    Guid Id, PrebillLineKind Kind, Guid SourceId, Guid MatterId, int MatterPosition, DateOnly Day, Guid? BilledAsId, string? BilledAs, string? Narrative, string? ActivityType,
    Guid? CategoryId, Guid? InvoiceCategoryId, int? Minutes,
    decimal? Rate, string? RateCurrency, decimal? Value, decimal Factor, string? ReviewState, string? Instalment)
{
    /// <summary>In the totals or out of them (non-billable on this Pre-bill, struck through).</summary>
    public PrebillLineState State { get; init; }

    /// <summary>Changed by a reviewer since it joined: <see cref="OriginalMinutes"/> and <see cref="OriginalValue"/> are its originals.</summary>
    public bool Edited { get; init; }

    /// <summary>The Billable Time stored on the entry when the line joined (null: it followed the Worked Time); only when edited.</summary>
    public int? OriginalMinutes { get; init; }

    /// <summary>The line's value when it joined; only when edited and with <c>billing.view-amounts</c>.</summary>
    public decimal? OriginalValue { get; init; }

    /// <summary>
    /// The fields that differ from the originals now, a bitmask of <see cref="PrebillLineChanges"/> (ux-v2 §8): Billable Time 1, Productive
    /// Time 2, billable 4, billed-as 8, day 16, Activity Type 32, Narrative 64, and the value 128 (with amounts). Left out on a line that isn't edited (page bytes, §11).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ChangedFields { get; init; }

    /// <summary>The originals of an edited line (null otherwise), for the "era …" hints: billable, billed-as (and its name), day, Activity Type, stored Productive Time. Left out when null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? OriginalBillable { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? OriginalBilledAsId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OriginalBilledAs { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? OriginalDay { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? OriginalActivityTypeId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? OriginalProductiveMinutes { get; init; }

    public int? WorkedMinutes { get; init; }
    public int? ProductiveMinutes { get; init; }
    public bool? Billable { get; init; }
    public Guid? ActivityTypeId { get; init; }

    /// <summary>Who did the work (the billed-as Professional may differ).</summary>
    public Guid? ProfessionalId { get; init; }

    /// <summary>Who did the work, "initials · name" (the grid shows "por …" when it isn't the billed-as Professional).</summary>
    public string? WorkedBy { get; init; }

    /// <summary>The entry's version, sent back with an edit when the User wants it checked.</summary>
    public int? EntryVersion { get; init; }

    /// <summary>The entry's Activity Type bills no time: time edits are refused (<c>activity-zeroes-time</c>).</summary>
    public bool ActivityZeroesTime { get; init; }
}

public sealed record PrebillLinePage(IReadOnlyList<PrebillLineView> Items, string? Next, int PageSize)
{
    /// <summary>Descrição stopped at its budget before the page was full (ux-v2 §11): <see cref="Next"/> goes on filling it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Partial { get; init; }

    /// <summary>A page read from the end (<c>last</c> or <c>before</c>): the cursor of the page before it, null at the start.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Previous { get; init; }
}

public sealed record PrebillEventView(PrebillEventKind Kind, DateTimeOffset At, string By, int Version, string? Reason, string? Detail, Guid Id);

public sealed record PrebillEventPage(IReadOnlyList<PrebillEventView> Items, string? Next, int PageSize);
