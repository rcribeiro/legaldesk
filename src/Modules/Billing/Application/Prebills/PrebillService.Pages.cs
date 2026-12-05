using System.Globalization;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The Pre-bill's paged reads (docs/specs/prebill-review.md §3.14, §4): sections, one section with its Payors, Payors, one Payor
/// with its Matters, and the per-Professional summary. Every page is a keyset over an index, a bounded number of queries whatever the
/// Pre-bill's size, and never Payors × Matters: a Matter's split over its Payors is computed on read for the rows asked, by
/// <see cref="PrebillMath.SplitSection"/> from the section's amounts, its discount lines and <c>prebill_payor_total</c> (≤ 500 rows).
/// </summary>
internal sealed partial class PrebillService
{
    /// <summary>The page sizes of the sections, a section's Payors, the Payors and a Payor's Matters (§4 "Pagination").</summary>
    public const int SectionsPage = 50;

    public const int PayorsPage = 50;

    /// <summary>
    /// The sections, sorted by position (Matter code order), net or hours, both directions, by keyset on (key, position): the Pre-bill's
    /// range of (prebill_id, position), at most a few hundred rows, sorted by the database (prebill-review §4). Sorting by net needs
    /// <c>billing.view-amounts</c>: the order would tell amounts. 2 queries (3 when the page is empty).
    /// </summary>
    public async Task<Outcome<PrebillSectionPage>> SectionsAsync(Guid id, string? sort, string? dir, string? after, int pageSize, Actor actor, CancellationToken ct,
        string? state = null, string? reviewer = null)
    {
        pageSize = Math.Clamp(pageSize, 25, 100);
        var amounts = actor.Can(ViewAmounts);
        sort = string.IsNullOrEmpty(sort) ? "position" : sort;
        if (sort is not ("position" or "net" or "minutes"))
        {
            return Outcome<PrebillSectionPage>.Invalid("sort", "invalid-sort", "Sort by position, net or minutes.");
        }

        if (sort == "net" && !amounts)
        {
            return Outcome<PrebillSectionPage>.Invalid("sort", "needs-amounts", "Sorting by amount needs the permission to see amounts.");
        }

        var descending = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase);
        if (!KeyCursor.TryParse(after, out var cursor))
        {
            return InvalidCursor<PrebillSectionPage>();
        }

        // The User's Professional only for "reviewer=me"; screens compare reviewerId with their own (GET /api/professionals/me, once).
        var me = reviewer == "me" ? await professionals.OfLoginAsync(actor.Login, ct) : null;
        var filtered = SectionFilter(id, state, reviewer, me);
        if (filtered.Value is not { } query)
        {
            return Outcome<PrebillSectionPage>.Invalid(filtered.Problems);
        }

        if (cursor is { } c)
        {
            query = (sort, descending) switch
            {
                ("net", false) => query.Where(s => s.FeesNet > c.Key || (s.FeesNet == c.Key && s.Position > c.Position)),
                ("net", true) => query.Where(s => s.FeesNet < c.Key || (s.FeesNet == c.Key && s.Position < c.Position)),
                ("minutes", false) => query.Where(s => s.Minutes > c.Key || (s.Minutes == c.Key && s.Position > c.Position)),
                ("minutes", true) => query.Where(s => s.Minutes < c.Key || (s.Minutes == c.Key && s.Position < c.Position)),
                (_, false) => query.Where(s => s.Position > c.Position),
                (_, true) => query.Where(s => s.Position < c.Position),
            };
        }

        query = (sort, descending) switch
        {
            ("net", false) => query.OrderBy(s => s.FeesNet).ThenBy(s => s.Position),
            ("net", true) => query.OrderByDescending(s => s.FeesNet).ThenByDescending(s => s.Position),
            ("minutes", false) => query.OrderBy(s => s.Minutes).ThenBy(s => s.Position),
            ("minutes", true) => query.OrderByDescending(s => s.Minutes).ThenByDescending(s => s.Position),
            (_, false) => query.OrderBy(s => s.Position),
            (_, true) => query.OrderByDescending(s => s.Position),
        };
        var rows = await query.Take(pageSize + 1).Select(SectionColumns).ToListAsync(ct);
        if (rows.Count == 0 && !await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return Outcome<PrebillSectionPage>.Missing();
        }

        var page = rows.Take(pageSize).ToList();
        var info = page.Count == 0 ? new Dictionary<Guid, Legal.Contracts.MatterSummary>() : await matters.GetAsync(page.Select(s => s.MatterId).ToList(), ct);
        var reviewers = await ReviewerNamesAsync(page.Select(s => s.ReviewerProfessionalId), ct);
        string? next = null;
        if (rows.Count > pageSize)
        {
            var last = page[^1];
            next = new KeyCursor(sort switch { "net" => last.FeesNet, "minutes" => last.Minutes, _ => last.Position }, last.Position).ToString();
        }

        // The restriction and the return instruction (≤ 2,000 each) come with the section, not with each row of the page (§4 Responses).
        return Outcome<PrebillSectionPage>.Ok(new PrebillSectionPage(
            page.Select(s => SectionRow(s with { Restriction = null, ReturnInstruction = null }, info, amounts, reviewers)).ToList(), next, pageSize));
    }

    /// <summary>
    /// One section: its amounts, its Matter-wide discount lines and its first page of Payors (with <c>payorsNext</c>). 5 queries:
    /// the section, the Payor totals, its discount lines, the Matter's name, the Payors' names.
    /// </summary>
    public async Task<PrebillSectionDetail?> SectionAsync(Guid id, Guid matterId, Actor actor, CancellationToken ct)
    {
        var section = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id && s.MatterId == matterId).Select(SectionColumns).FirstOrDefaultAsync(ct);
        if (section is null)
        {
            return null;
        }

        var amounts = actor.Can(ViewAmounts);
        var (payors, lines) = await SectionPayorsCoreAsync(id, section, null, amounts, ct);
        var info = await matters.GetAsync([matterId], ct);
        var flow = PrebillMatter.ParseFlow(section.ReviewerFlow);
        var reviewers = await ReviewerNamesAsync(flow.Append(section.ReviewerProfessionalId ?? Guid.Empty).Where(g => g != Guid.Empty), ct);
        // Every line of the section, in the totals or not (a non-billable line stays visible, prebill-review §3.4): the lines grid's
        // length. An index-only count over (prebill_id, matter_position, line_ordinal).
        var position = section.Position;
        var lineRows = await db.PrebillLines.AsNoTracking().CountAsync(l => l.PrebillId == id && l.MatterPosition == position, ct);
        return new PrebillSectionDetail(SectionRow(section, info, amounts, reviewers),
            lines.Where(l => l.PayorId is null).Select(l => DiscountView(l, amounts)).ToList(), payors,
            flow.Select((p, i) => new PrebillFlowStep(i, p, reviewers.GetValueOrDefault(p)?.Initials, reviewers.GetValueOrDefault(p)?.Name, i == section.ReviewerStep)).ToList(),
            section.ConcludedBy, section.ConcludedAt, section.ReturnedBy, section.ReturnedAt, lineRows, section.ReviewerOrigin);
    }

    /// <summary>A section's Payors after the first page, by keyset on position, 50 a page. 4 queries.</summary>
    public async Task<Outcome<PrebillSectionPayorPage>> SectionPayorsAsync(
        Guid id, Guid matterId, string? after, Actor actor, CancellationToken ct, ListCriteria<PrebillSectionPayorRow>? criteria = null)
    {
        if (!PositionCursor.TryParse(after, out var from))
        {
            return InvalidCursor<PrebillSectionPayorPage>();
        }

        var section = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id && s.MatterId == matterId).Select(SectionColumns).FirstOrDefaultAsync(ct);
        return section is null
            ? Outcome<PrebillSectionPayorPage>.Missing()
            : Outcome<PrebillSectionPayorPage>.Ok((await SectionPayorsCoreAsync(id, section, from, actor.Can(ViewAmounts), ct, criteria)).Payors);
    }

    /// <summary>
    /// The Caso tab's Payors sort and filter (ux-v2 §6 "Other grids", §11): in memory over the Pre-bill's Payor totals, which the
    /// request already reads to split the section (hundreds at most). Escritório de cobrança filters but does not sort (its names are
    /// the Reference Lists'); the net only with <c>billing.view-amounts</c>.
    /// </summary>
    private static ListFields<PrebillSectionPayorRow> SectionPayorFieldsOf(bool amounts)
    {
        var fields = new ListFields<PrebillSectionPayorRow>()
            .Text("payor", r => r.Name)
            .Number("share", r => r.Share ?? 0m)
            .Reference("billingOffice", r => r.BillingOfficeId);
        if (amounts)
        {
            fields = fields.Number("net", r => r.Net ?? 0m);
        }

        return fields.ThenBy(r => r.Position);
    }

    private static readonly ListFields<PrebillSectionPayorRow> SectionPayorFieldsWithAmounts = SectionPayorFieldsOf(amounts: true);

    private static readonly ListFields<PrebillSectionPayorRow> SectionPayorFieldsWithoutAmounts = SectionPayorFieldsOf(amounts: false);

    /// <summary>The Payor fields a User may sort and filter the Caso tab by: the net only with amounts.</summary>
    public static ListFields<PrebillSectionPayorRow> SectionPayorFieldsFor(bool amounts) =>
        amounts ? SectionPayorFieldsWithAmounts : SectionPayorFieldsWithoutAmounts;

    /// <summary>
    /// The Payors' totals, sorted by position or net (net only with <c>billing.view-amounts</c>), by keyset over
    /// (prebill_id, payor_position | net), 50 a page. 2 queries (3 when the page is empty).
    /// </summary>
    public async Task<Outcome<PrebillPayorPage>> PayorsAsync(Guid id, string? sort, string? dir, string? after, int pageSize, Actor actor, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        var amounts = actor.Can(ViewAmounts);
        sort = string.IsNullOrEmpty(sort) ? "position" : sort;
        if (sort is not ("position" or "net"))
        {
            return Outcome<PrebillPayorPage>.Invalid("sort", "invalid-sort", "Sort by position or net.");
        }

        if (sort == "net" && !amounts)
        {
            return Outcome<PrebillPayorPage>.Invalid("sort", "needs-amounts", "Sorting by amount needs the permission to see amounts.");
        }

        if (!KeyCursor.TryParse(after, out var cursor))
        {
            return InvalidCursor<PrebillPayorPage>();
        }

        var descending = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase);
        var query = db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == id);
        if (cursor is { } c)
        {
            query = (sort, descending) switch
            {
                ("net", false) => query.Where(t => t.Net > c.Key || (t.Net == c.Key && t.PayorPosition > c.Position)),
                ("net", true) => query.Where(t => t.Net < c.Key || (t.Net == c.Key && t.PayorPosition < c.Position)),
                (_, false) => query.Where(t => t.PayorPosition > c.Position),
                (_, true) => query.Where(t => t.PayorPosition < c.Position),
            };
        }

        query = (sort, descending) switch
        {
            ("net", false) => query.OrderBy(t => t.Net).ThenBy(t => t.PayorPosition),
            ("net", true) => query.OrderByDescending(t => t.Net).ThenByDescending(t => t.PayorPosition),
            (_, false) => query.OrderBy(t => t.PayorPosition),
            (_, true) => query.OrderByDescending(t => t.PayorPosition),
        };
        var rows = await query.Take(pageSize + 1).ToListAsync(ct);
        if (rows.Count == 0 && !await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return Outcome<PrebillPayorPage>.Missing();
        }

        var page = rows.Take(pageSize).ToList();
        var names = await PersonNamesAsync(page.Where(t => t.PersonId is not null).Select(t => t.PersonId!.Value), ct);
        var next = rows.Count > pageSize ? new KeyCursor(sort == "net" ? page[^1].Net : page[^1].PayorPosition, page[^1].PayorPosition).ToString() : null;
        return Outcome<PrebillPayorPage>.Ok(new PrebillPayorPage(page.Select(t => PayorView(t, names, amounts)).ToList(), next, pageSize));
    }

    /// <summary>
    /// The Pagadores tab's sort and filter (ux-v2 §6 "Other grids", step 8c): in memory over the Pre-bill's Payor totals (≤ 500 Payors,
    /// prebill-review §8), as the Caso tab's Payors. Escritório de cobrança filters but does not sort (its names are the Reference
    /// Lists'); the amounts only with <c>billing.view-amounts</c>.
    /// </summary>
    private static ListFields<PrebillPayorListRow> PayorFieldsOf(bool amounts)
    {
        var fields = new ListFields<PrebillPayorListRow>()
            .Text("payor", r => r.View.Name)
            .Number("share", r => r.View.Share ?? 0m)
            .Number("ownDiscount", r => r.View.OwnDiscountPercent ?? 0m)
            .Reference("billingOffice", r => r.BillingOfficeId);
        if (amounts)
        {
            fields = fields.Number("gross", r => r.View.Gross ?? 0m).Number("discounts", r => r.View.Discounts ?? 0m).Number("net", r => r.View.Net ?? 0m);
        }

        return fields.ThenBy(r => r.View.Position);
    }

    private static readonly ListFields<PrebillPayorListRow> PayorFieldsWithAmounts = PayorFieldsOf(amounts: true);

    private static readonly ListFields<PrebillPayorListRow> PayorFieldsWithoutAmounts = PayorFieldsOf(amounts: false);

    /// <summary>The Pagadores fields a User may sort and filter by: the amounts only with amounts.</summary>
    internal static ListFields<PrebillPayorListRow> PayorFieldsFor(bool amounts) => amounts ? PayorFieldsWithAmounts : PayorFieldsWithoutAmounts;

    /// <summary>
    /// The Payors in a User's sort and filter (step 8c): every Payor total of the Pre-bill (≤ 500) and their names, then filtered,
    /// ordered and paged in memory; the cursor is the last Payor shown (the page goes on after its place in this order). 2 queries
    /// (3 when there is no Payor), as the unsorted read. <see cref="PrebillPayorPage.Rows"/> is how many Payors the filter keeps.
    /// </summary>
    internal async Task<Outcome<PrebillPayorPage>> ArrangedPayorsAsync(
        Guid id, ListCriteria<PrebillPayorListRow> criteria, string? after, int pageSize, Actor actor, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        var signature = string.Join(',', criteria.Sort.Select(k => (k.Descending ? "-" : "") + k.Field.Name));
        if (!ArrangedCursor.TryParse(after, signature, out var from))
        {
            return InvalidCursor<PrebillPayorPage>(); // not one of ours, or written for another sort (§11: 400)
        }

        var totals = await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == id).ToListAsync(ct);
        if (totals.Count == 0 && !await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return Outcome<PrebillPayorPage>.Missing();
        }

        var amounts = actor.Can(ViewAmounts);
        var names = await PersonNamesAsync(totals.Where(t => t.PersonId is not null).Select(t => t.PersonId!.Value), ct);
        // Every Payor in the view's order, then the filter: a cursor whose Payor no longer meets the filter (a review edit changed its
        // net) still says where the next page starts, the first Payor after it in that order that does.
        var rows = totals.Select(t => new PrebillPayorListRow(PayorView(t, names, amounts), t.BillingOfficeId)).ToList();
        var all = (criteria.Sort.Count > 0 ? criteria.Order(rows, ListText.Comparer) : rows.OrderBy(r => r.View.Position)).ToList();
        var kept = criteria.Filter(rows).Select(r => r.View.Position).ToHashSet();
        var ordered = all.Where(r => kept.Contains(r.View.Position)).ToList();
        var start = 0;
        if (from is { } a)
        {
            var at = all.FindIndex(r => r.View.Position == a);
            start = at < 0 ? ordered.Count : all.Take(at + 1).Count(r => kept.Contains(r.View.Position));
        }

        var page = ordered.Skip(start).Take(pageSize).Select(r => r.View).ToList();
        var next = start + pageSize < ordered.Count ? ArrangedCursor.Of(signature, page[^1].Position) : null;
        return Outcome<PrebillPayorPage>.Ok(new PrebillPayorPage(page, next, pageSize) { Rows = ordered.Count });
    }

    /// <summary>
    /// One Payor as the snapshot keeps it (its terms with their origin and its Invoice Contacts, gated by the snapshot's allow-list)
    /// and its totals. Read only when a User opens the Payor. 3 queries.
    /// </summary>
    public async Task<PrebillPayorDetail?> PayorAsync(Guid id, int position, Actor actor, CancellationToken ct)
    {
        var total = await db.PrebillPayorTotals.AsNoTracking().FirstOrDefaultAsync(t => t.PrebillId == id && t.PayorPosition == position, ct);
        if (total is null)
        {
            return null;
        }

        var amounts = actor.Can(ViewAmounts);
        var snapshot = await db.Prebills.AsNoTracking().Where(p => p.Id == id).Select(p => p.Snapshot).FirstAsync(ct);
        var terms = PrebillSnapshot.PayorAt(snapshot, position);
        terms = amounts || terms is null ? terms : Allowed(terms);
        var contacts = (terms?["invoiceContacts"] as JsonArray ?? [])
            .Select(c => (Contact: c?["contactId"]?.GetValue<Guid>(), Person: c?["personId"]?.GetValue<Guid>(), Primary: c?["primary"]?.GetValue<bool>() ?? false))
            .Where(c => c.Contact is not null && c.Person is not null).ToList();
        var names = await PersonNamesAsync(contacts.Select(c => c.Person!.Value).Concat(total.PersonId is { } p ? [p] : []), ct);
        return new PrebillPayorDetail(PayorView(total, names, amounts), terms,
            contacts.Select(c => new PrebillContactView(c.Contact!.Value, c.Person!.Value, names.GetValueOrDefault(c.Person!.Value), c.Primary)).ToList());
    }

    /// <summary>
    /// One Payor's part of each Matter, in section order by keyset on position, 50 a page: computed on read for the page by
    /// <see cref="PrebillMath.SplitSection"/> (§3.8.9), or read from the stored rows while the Pre-bill still has them. 4 queries: the
    /// Payor totals, the sections, their discount lines (or stored rows), the names.
    /// </summary>
    public async Task<Outcome<PrebillPayorMatterPage>> PayorMattersAsync(Guid id, int position, string? after, Actor actor, CancellationToken ct)
    {
        if (!PositionCursor.TryParse(after, out var from))
        {
            return InvalidCursor<PrebillPayorMatterPage>();
        }

        var payors = await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == id).OrderBy(t => t.PayorPosition).ToListAsync(ct);
        var index = payors.FindIndex(t => t.PayorPosition == position);
        if (index < 0)
        {
            return Outcome<PrebillPayorMatterPage>.Missing();
        }

        var payor = payors[index];
        var query = db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id);
        if (from is { } f)
        {
            query = query.Where(s => s.Position > f);
        }

        var rows = await query.OrderBy(s => s.Position).Take(PayorsPage + 1).Select(SectionColumns).ToListAsync(ct);
        var page = rows.Take(PayorsPage).ToList();
        var ids = page.Select(s => s.MatterId).ToList();
        Func<SectionData, (decimal Gross, decimal Discounts)> part;
        if (payor.SplitStored)
        {
            var stored = ids.Count == 0 ? [] : await db.PrebillPayorAmounts.AsNoTracking()
                .Where(a => a.PrebillId == id && a.PayorPosition == position && ids.Contains(a.MatterId)).ToListAsync(ct);
            var byMatter = stored.ToLookup(a => a.MatterId);
            part = s => (byMatter[s.MatterId].Sum(a => a.Gross), byMatter[s.MatterId].Sum(a => a.Discounts));
        }
        else
        {
            var lines = ids.Count == 0
                ? []
                : await db.PrebillDiscounts.AsNoTracking().Where(d => d.PrebillId == id && ids.Contains(d.MatterId) && (d.PayorId == null || d.PayorId == payor.PayorId)).ToListAsync(ct);
            var byMatter = lines.ToLookup(l => l.MatterId);
            part = s => Split(s.FeesGross, byMatter[s.MatterId].ToList(), payors)[index];
        }

        var info = ids.Count == 0 ? new Dictionary<Guid, Legal.Contracts.MatterSummary>() : await matters.GetAsync(ids, ct);
        var amounts = actor.Can(ViewAmounts);
        var items = page.Select(s =>
        {
            var (gross, discounts) = part(s);
            var m = info.GetValueOrDefault(s.MatterId);
            return new PrebillPayorMatterRow(s.MatterId, m?.Code ?? "", m?.Title ?? "", s.Position,
                amounts ? gross : null, amounts ? discounts : null, amounts ? gross - discounts : null);
        }).ToList();
        return Outcome<PrebillPayorMatterPage>.Ok(new PrebillPayorMatterPage(items, rows.Count > PayorsPage ? PositionCursor.Of(page[^1].Position) : null, PayorsPage));
    }

    /// <summary>
    /// The per-Professional summary (prebill-review-ux-v2.md §3.1; LegalDesk 12 "Resumo dos Profissionais",
    /// <c>resumo.profissionais.modal.js:147-153</c>): per Category and billed-as Professional (and, with <c>billing.view-amounts</c>, per
    /// rate): lines, Billable Time ("Revisado") and Worked Time ("Trabalhado"), with amounts their values in the Pre-bill's currency, and
    /// each row's share of the total (of the billed value with amounts, of the Billable Time without), with the totals of every row.
    /// The billed value is Σ of the lines' values, rounded once per row and exchange rate; the worked value is rate × Worked Time / 60 of the
    /// lines valued at their rate (a fixed fee's consumed time is 0,00 in both), rounded the same way (LegalDesk 12
    /// <c>Sync com Sisjuri.sql:22542-22543</c>). Category and rate are the line's, frozen at generation or by its last edit, never read again.
    /// <para>
    /// One GROUP BY over the stored per-Professional totals by <c>(prebill_id, matter_position)</c> (one row per section, Professional,
    /// Category, rate and exchange rate: ≤ ≈ 25,000 at the target, never the lines), then the names and Categories: 3 queries, at most a
    /// few thousand rows in memory, sorted by Category, name and rate, 25–100 a page. Without
    /// amounts one row per Professional and Category, so neither a row nor the cursor tells a rate. The cursor is opaque: the last row's
    /// Professional, Category, its place among their rows and the sort it was written for; one that names no row, or comes from another
    /// sort, is refused (400 <c>invalid-cursor</c>).
    /// </para>
    /// </summary>
    public async Task<Outcome<PrebillProfessionalPage>> ProfessionalsAsync(
        Guid id, string? after, int pageSize, Actor actor, CancellationToken ct, ListCriteria<PrebillProfessionalRow>? criteria = null)
    {
        pageSize = Math.Clamp(pageSize, 25, 100);
        if (!ProfessionalCursor.TryParse(after, out var cursor))
        {
            return InvalidCursor<PrebillProfessionalPage>();
        }

        var amounts = actor.Can(ViewAmounts);
        if (await ProfessionalRowsAsync(id, amounts, ct) is not { } all)
        {
            return Outcome<PrebillProfessionalPage>.Missing();
        }

        var (rows, totals) = ArrangeProfessionals(all, criteria, amounts);
        var order = SortSignature(criteria);
        var start = 0;
        if (cursor is { } c)
        {
            // A cursor of another sort points at a place in another order: refused rather than read as a place in this one.
            if (c.Sort != order)
            {
                return InvalidCursor<PrebillProfessionalPage>();
            }

            // The cursor's row: the Ordinal-th row of its Professional and Category in this order (a sort may part them).
            var at = -1;
            for (int i = 0, seen = 0; i < rows.Count; i++)
            {
                if (Same(rows[i], c) && seen++ == c.Ordinal)
                {
                    at = i;
                    break;
                }
            }

            if (at < 0)
            {
                return InvalidCursor<PrebillProfessionalPage>();
            }

            start = at + 1;
        }

        var page = rows.Skip(start).Take(pageSize).ToList();
        string? next = null;
        if (start + pageSize < rows.Count)
        {
            var lastAt = start + page.Count - 1;
            var last = rows[lastAt];
            var ordinal = 0;
            for (var i = 0; i < lastAt; i++)
            {
                ordinal += rows[i].ProfessionalId == last.ProfessionalId && rows[i].CategoryId == last.CategoryId ? 1 : 0;
            }

            next = new ProfessionalCursor(last.ProfessionalId, last.CategoryId, ordinal, order).ToString();
        }

        return Outcome<PrebillProfessionalPage>.Ok(new PrebillProfessionalPage(page, next, pageSize, totals));

        static bool Same(PrebillProfessionalRow r, ProfessionalCursor c) => r.ProfessionalId == c.ProfessionalId && r.CategoryId == c.CategoryId;
    }

    /// <summary>
    /// The Profissionais tab's sort and filter (ux-v2 §6 "Other grids", §11): in memory over the bounded rows, never the lines. A
    /// row is a billed-as Professional, so <c>professional</c> (its name) is also the "Cobrar como"; <c>hours</c> is the Billable Time. Rate and
    /// values only with <c>billing.view-amounts</c> (<see cref="ProfessionalFieldsFor"/>).
    /// </summary>
    private static ListFields<PrebillProfessionalRow> ProfessionalFieldsOf(bool amounts)
    {
        var fields = new ListFields<PrebillProfessionalRow>()
            .Text("professional", r => r.Name)
            .Text("category", r => r.CategoryName)
            .Number("lines", r => r.Lines)
            .Number("workedHours", r => r.WorkedMinutes / 60m)
            .Number("hours", r => r.Minutes / 60m)
            .Number("share", r => r.Share ?? 0m);
        if (amounts)
        {
            fields = fields.Number("rate", r => r.Rate ?? 0m).Number("workedValue", r => r.WorkedValue ?? 0m).Number("value", r => r.Value ?? 0m);
        }

        return fields.ThenBy(r => r.ProfessionalId).ThenBy(r => r.CategoryId).ThenBy(r => r.Rate).ThenBy(r => r.RateCurrency);
    }

    private static readonly ListFields<PrebillProfessionalRow> ProfessionalFieldsWithAmounts = ProfessionalFieldsOf(amounts: true);

    private static readonly ListFields<PrebillProfessionalRow> ProfessionalFieldsWithoutAmounts = ProfessionalFieldsOf(amounts: false);

    /// <summary>The Profissionais fields a User may sort and filter by: rate and values only with amounts.</summary>
    public static ListFields<PrebillProfessionalRow> ProfessionalFieldsFor(bool amounts) =>
        amounts ? ProfessionalFieldsWithAmounts : ProfessionalFieldsWithoutAmounts;

    /// <summary>
    /// The rows in the requested order (the tab's own order when none) with the conditions applied, and their totals: the whole
    /// Pre-bill's without a condition, the kept rows' with one (their shares summed).
    /// </summary>
    internal static (List<PrebillProfessionalRow> Rows, PrebillProfessionalTotals Totals) ArrangeProfessionals(
        (List<PrebillProfessionalRow> Rows, PrebillProfessionalTotals Totals) all, ListCriteria<PrebillProfessionalRow>? criteria, bool amounts)
    {
        if (criteria is null || (criteria.Sort.Count == 0 && criteria.Conditions.Count == 0))
        {
            return all;
        }

        IEnumerable<PrebillProfessionalRow> rows = criteria.Filter(all.Rows);
        if (criteria.Sort.Count > 0)
        {
            rows = criteria.Order(rows, ListText.Comparer);
        }

        var kept = rows.ToList();
        if (criteria.Conditions.Count == 0)
        {
            return (kept, all.Totals);
        }

        return (kept, ProfessionalTotalsOf(kept, amounts) with { Share = kept.Sum(r => r.Share ?? 0m) });
    }

    private static PrebillProfessionalTotals ProfessionalTotalsOf(IReadOnlyList<PrebillProfessionalRow> rows, bool amounts) =>
        new(rows.Count, rows.Sum(r => r.Lines), rows.Sum(r => r.Minutes), rows.Sum(r => r.WorkedMinutes),
            amounts ? rows.Sum(r => r.Value!.Value) : null, amounts ? rows.Sum(r => r.WorkedValue!.Value) : null);

    /// <summary>Every row of the per-Professional summary, sorted, with the totals (the tab's pages and its CSV export); null: no such Pre-bill.</summary>
    internal async Task<(List<PrebillProfessionalRow> Rows, PrebillProfessionalTotals Totals)?> ProfessionalRowsAsync(Guid id, bool amounts, CancellationToken ct)
    {
        // The stored per-Professional totals of every section (billed time only: a non-billable line, or one with no Professional, is in
        // none), summed across sections by the database; never the lines.
        var groups = await db.PrebillProfessionalTotals.AsNoTracking()
            .Where(t => t.PrebillId == id)
            .GroupBy(t => new { t.BilledAsId, t.CategoryId, t.Rate, t.RateCurrency, t.Factor })
            .Select(g => new
            {
                BilledAsId = (Guid?)g.Key.BilledAsId,
                g.Key.CategoryId,
                g.Key.Rate,
                g.Key.RateCurrency,
                g.Key.Factor,
                Lines = g.Sum(t => t.Lines),
                Minutes = g.Sum(t => t.Minutes),
                Worked = g.Sum(t => t.WorkedMinutes),
                PricedWorked = g.Sum(t => t.PricedWorkedMinutes),
                Value = g.Sum(t => t.ValueSum),
            })
            .ToListAsync(ct);
        if (groups.Count == 0 && !await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return null;
        }

        var ids = groups.Select(g => g.BilledAsId!.Value).Distinct().ToList();
        var names = ids.Count == 0 ? new Dictionary<Guid, LegalDesk.Modules.TimeExpense.Contracts.ProfessionalSummary>() : await professionals.GetAsync(ids, clock.Today, ct);
        var categoryNames = groups.Any(g => g.CategoryId != null)
            ? (await categories.ListAsync(ct)).ToDictionary(k => k.Id, k => k.Name)
            : new Dictionary<Guid, string>();
        var compare = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase);
        var rows = groups.GroupBy(g => (Id: g.BilledAsId!.Value, g.CategoryId, Rate: amounts ? g.Rate : null, RateCurrency: amounts ? g.RateCurrency : null))
            .Select(g =>
            {
                var who = names.GetValueOrDefault(g.Key.Id);
                var category = g.Key.CategoryId is { } k ? categoryNames.GetValueOrDefault(k) : null;
                return new PrebillProfessionalRow(g.Key.Id, who?.Initials, who?.Name, g.Key.Rate, g.Key.RateCurrency,
                    g.Sum(x => x.Lines), g.Sum(x => x.Minutes), amounts ? g.Sum(x => Money.Round(x.Value * x.Factor)) : null,
                    g.Key.CategoryId, category, g.Sum(x => x.Worked),
                    amounts ? g.Sum(x => Money.Round((x.Rate ?? 0m) * x.PricedWorked / 60m * x.Factor)) : null, null);
            })
            .OrderBy(r => r.CategoryName is null).ThenBy(r => r.CategoryName ?? "", compare).ThenBy(r => r.CategoryId)
            .ThenBy(r => r.Name ?? "", compare).ThenBy(r => r.ProfessionalId).ThenByDescending(r => r.Rate).ThenBy(r => r.RateCurrency, StringComparer.Ordinal)
            .ToList();
        var totals = ProfessionalTotalsOf(rows, amounts);
        // Each row's share of the total: of the billed value with amounts (LegalDesk 12 has none; owner 2026-12-04), of the Billable Time
        // without, so the share never tells an amount. Percent with two decimals; the rows' shares may not add up to 100 exactly.
        rows = [.. rows.Select(r => r with
        {
            Share = amounts
                ? totals.Value is > 0m and var v ? Money.Round(r.Value!.Value * 100m / v) : null
                : totals.Minutes > 0 ? Money.Round(r.Minutes * 100m / totals.Minutes) : null,
        })];
        return (rows, totals);
    }

    private static readonly System.Linq.Expressions.Expression<Func<PrebillMatter, SectionData>> SectionColumns =
        s => new SectionData(s.MatterId, s.Position, s.Lines, s.Minutes, s.FeesGross, s.Discounts, s.FeesNet,
            s.State, s.ReviewerProfessionalId, s.ReviewerFlow, s.ReviewerStep, s.Restriction, s.ReturnInstruction, s.ContentVersion, s.ConcludedBy, s.ConcludedAt, s.ReturnedBy, s.ReturnedAt,
            s.ReviewerOrigin);

    /// <summary>
    /// The Casos tab's filter (prebill-review §3.14): <paramref name="state"/> a section state, or <c>open</c> (not concluded);
    /// <paramref name="reviewer"/> <c>me</c>, <c>none</c> or a Professional's id. A query over the (prebill_id, state) or the reviewer index.
    /// </summary>
    internal Outcome<IQueryable<PrebillMatter>> SectionFilter(Guid id, string? state, string? reviewer, Guid? me)
    {
        var query = db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id);
        if (!string.IsNullOrEmpty(state))
        {
            if (state == "open")
            {
                query = query.Where(s => s.State == PrebillSectionState.Pending || s.State == PrebillSectionState.InReview || s.State == PrebillSectionState.Returned);
            }
            else if (Enum.TryParse<PrebillSectionState>(state, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed))
            {
                query = query.Where(s => s.State == parsed);
            }
            else
            {
                return Outcome<IQueryable<PrebillMatter>>.Invalid("state", "invalid-state-filter", "Filter by a section state or 'open'.");
            }
        }

        switch (reviewer)
        {
            case null or "":
                break;
            case "none":
                query = query.Where(s => s.ReviewerProfessionalId == null);
                break;
            case "me":
                query = me is { } mine ? query.Where(s => s.ReviewerProfessionalId == mine) : query.Where(s => false);
                break;
            default:
                if (!Guid.TryParse(reviewer, out var who))
                {
                    return Outcome<IQueryable<PrebillMatter>>.Invalid("reviewer", "invalid-reviewer-filter", "Filter by 'me', 'none' or a Professional's id.");
                }

                query = query.Where(s => s.ReviewerProfessionalId == who);
                break;
        }

        return Outcome<IQueryable<PrebillMatter>>.Ok(query);
    }

    /// <summary>The reviewers' initials and names, one directory call for a page (none when nobody).</summary>
    private async Task<IReadOnlyDictionary<Guid, LegalDesk.Modules.TimeExpense.Contracts.ProfessionalSummary>> ReviewerNamesAsync(IEnumerable<Guid?> ids, CancellationToken ct) =>
        await ReviewerNamesAsync(ids.Where(i => i is not null).Select(i => i!.Value), ct);

    private async Task<IReadOnlyDictionary<Guid, LegalDesk.Modules.TimeExpense.Contracts.ProfessionalSummary>> ReviewerNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var distinct = ids.Distinct().ToList();
        return distinct.Count == 0 ? new Dictionary<Guid, LegalDesk.Modules.TimeExpense.Contracts.ProfessionalSummary>() : await professionals.GetAsync(distinct, clock.Today, ct);
    }

    /// <summary>A section's review as the screens show it (prebill-review §3.15): state, reviewer, restriction, instruction, version.</summary>
    internal static PrebillSectionReviewView ReviewView(
        PrebillSectionState state, Guid? reviewerId, string? restriction, string? instruction, int contentVersion, int step, string? flow,
        IReadOnlyDictionary<Guid, LegalDesk.Modules.TimeExpense.Contracts.ProfessionalSummary> names)
    {
        var steps = PrebillMatter.ParseFlow(flow).Count;
        var who = reviewerId is { } r ? names.GetValueOrDefault(r) : null;
        return new PrebillSectionReviewView(state, reviewerId, who?.Initials, who?.Name, restriction, instruction, contentVersion,
            steps == 0 ? null : step, steps, steps > 0 && step > 0, steps > 0 && step < steps - 1);
    }

    private async Task<(PrebillSectionPayorPage Payors, List<PrebillDiscount> Lines)> SectionPayorsCoreAsync(
        Guid id, SectionData section, int? after, bool amounts, CancellationToken ct, ListCriteria<PrebillSectionPayorRow>? criteria = null)
    {
        var payors = await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == id).OrderBy(t => t.PayorPosition).ToListAsync(ct);
        // With a sort or a filter every Payor is described (the same queries, over all of them), then ordered and paged in memory.
        var arranged = criteria is { } k && (k.Sort.Count > 0 || k.Conditions.Count > 0);
        var page = arranged ? payors : payors.Where(t => after is null || t.PayorPosition > after).Take(PayorsPage + 1).ToList();
        var hasMore = !arranged && page.Count > PayorsPage;
        page = arranged ? page : page.Take(PayorsPage).ToList();
        // A page names its ≤ 50 Payors in an IN list; an arranged view reads the section's rows for every Payor without one (the
        // Pre-bill's Payors are all of them, hundreds at most: an IN list that long would pass Oracle's 1,000 limit and gain nothing).
        var pageIds = page.Select(t => t.PayorId).ToList();
        var discountRows = db.PrebillDiscounts.AsNoTracking().Where(d => d.PrebillId == id && d.MatterId == section.MatterId);
        if (!arranged)
        {
            discountRows = discountRows.Where(d => d.PayorId == null || pageIds.Contains(d.PayorId.Value));
        }

        var lines = await discountRows.OrderBy(d => d.Position).ThenBy(d => d.Month).ToListAsync(ct);
        // While the Pre-bill still has its stored Payor × Matter rows (generated before 2026-12-02, not yet retired, or out of review),
        // they are what was generated: the page reads them for its Payors. Otherwise the split on read (§3.8.9).
        var split = new (decimal Gross, decimal Discounts)[payors.Count];
        if (payors.Any(t => t.SplitStored))
        {
            var amountsOf = db.PrebillPayorAmounts.AsNoTracking().Where(a => a.PrebillId == id && a.MatterId == section.MatterId);
            if (!arranged)
            {
                amountsOf = amountsOf.Where(a => pageIds.Contains(a.PayorId));
            }

            var stored = (await amountsOf.ToListAsync(ct)).ToLookup(a => a.PayorPosition);
            for (var p = 0; p < payors.Count; p++)
            {
                split[p] = (stored[payors[p].PayorPosition].Sum(a => a.Gross), stored[payors[p].PayorPosition].Sum(a => a.Discounts));
            }
        }
        else
        {
            split = Split(section.FeesGross, lines, payors);
        }

        var names = await PersonNamesAsync(page.Where(t => t.PersonId is not null).Select(t => t.PersonId!.Value), ct);
        var own = lines.Where(l => l.PayorId is not null).ToLookup(l => l.PayorId!.Value);
        var placeOf = new Dictionary<int, int>(payors.Count); // a Payor's place in `payors` (and `split`), by position
        for (var p = 0; p < payors.Count; p++)
        {
            placeOf[payors[p].PayorPosition] = p;
        }

        var rows = page.Select(t =>
        {
            var (gross, discounts) = split[placeOf[t.PayorPosition]];
            var view = PayorView(t, names, amounts);
            return new PrebillSectionPayorRow(view.Position, view.PayorId, view.PersonId, view.Name, view.Share, view.OwnDiscountPercent,
                amounts ? gross : null, amounts ? discounts : null, amounts ? gross - discounts : null,
                own[t.PayorId].Select(l => DiscountView(l, amounts)).ToList(), t.BillingOfficeId);
        }).ToList();
        if (arranged)
        {
            IEnumerable<PrebillSectionPayorRow> kept = criteria!.Filter(rows);
            var ordered = (criteria.Sort.Count > 0 ? criteria.Order(kept, ListText.Comparer) : kept).ToList();
            // The cursor is the last Payor shown: the page goes on after its place in this order (none: past the end).
            var start = after is { } a ? ordered.FindIndex(r => r.Position == a) is var at and >= 0 ? at + 1 : ordered.Count : 0;
            rows = ordered.Skip(start).Take(PayorsPage).ToList();
            hasMore = start + PayorsPage < ordered.Count;
            return (new PrebillSectionPayorPage(rows, hasMore ? PositionCursor.Of(rows[^1].Position) : null, PayorsPage), lines);
        }

        return (new PrebillSectionPayorPage(rows, hasMore ? PositionCursor.Of(page[^1].PayorPosition) : null, PayorsPage), lines);
    }

    /// <summary>The section's split over every Payor of the Pre-bill, in position order (§3.8.9; <see cref="PrebillPayorSplit"/>).</summary>
    internal static (decimal Gross, decimal Discounts)[] Split(decimal gross, IReadOnlyList<PrebillDiscount> lines, IReadOnlyList<PrebillPayorTotal> payors) =>
        PrebillPayorSplit.Of(gross, lines, payors);

    private static PrebillDiscountView DiscountView(PrebillDiscount d, bool amounts) =>
        new(d.PayorId, d.Source, d.Label, d.Percent, amounts ? d.Base : null, amounts ? d.Amount : null, d.Itemised, d.Position, d.Month);

    private static PrebillSectionRow SectionRow(
        SectionData s, IReadOnlyDictionary<Guid, Legal.Contracts.MatterSummary> info, bool amounts,
        IReadOnlyDictionary<Guid, LegalDesk.Modules.TimeExpense.Contracts.ProfessionalSummary>? reviewers = null)
    {
        var m = info.GetValueOrDefault(s.MatterId);
        return new PrebillSectionRow(s.MatterId, m?.Code ?? "", m?.Title ?? "", s.Position, s.Lines, s.Minutes,
            amounts ? s.FeesGross : null, amounts ? s.Discounts : null, amounts ? s.FeesNet : null,
            reviewers is null ? null
                : ReviewView(s.State, s.ReviewerProfessionalId, s.Restriction, s.ReturnInstruction, s.ContentVersion, s.ReviewerStep, s.ReviewerFlow, reviewers));
    }

    private static PrebillPayorView PayorView(PrebillPayorTotal t, IReadOnlyDictionary<Guid, string> names, bool amounts) => new(
        t.PayorPosition, t.PayorId, t.PersonId, t.PersonId is { } p ? names.GetValueOrDefault(p) : null, t.Share, t.OwnDiscountPercent,
        amounts ? t.Gross : null, amounts ? t.Discounts : null, amounts ? t.Net : null,
        t.PayorCurrency, amounts ? t.NetInPayorCurrency : null, t.PayorRate);

    /// <summary>The Persons' names in one query (none when there is nobody to name).</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> PersonNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var distinct = ids.Distinct().ToList();
        return distinct.Count == 0 ? new Dictionary<Guid, string>() : (await persons.GetAsync(distinct, ct)).ToDictionary(p => p.Key, p => p.Value.Name);
    }

    private sealed record SectionData(
        Guid MatterId, int Position, int Lines, int Minutes, decimal FeesGross, decimal Discounts, decimal FeesNet, PrebillSectionState State, Guid? ReviewerProfessionalId,
        string? ReviewerFlow, int ReviewerStep, string? Restriction, string? ReturnInstruction, int ContentVersion, string? ConcludedBy, DateTimeOffset? ConcludedAt,
        string? ReturnedBy, DateTimeOffset? ReturnedAt, ReviewerOrigin ReviewerOrigin = ReviewerOrigin.None);

    /// <summary>A page link the server did not write, or one that names no row any more: 400, never a silent restart.</summary>
    internal static Outcome<T> InvalidCursor<T>() =>
        Outcome<T>.Invalid("after", "invalid-cursor", "This page link is not valid any more. Start again from the first page.");

    /// <summary>A keyset cursor on (a sort key, a position), opaque to the client (<see cref="OpaqueCursor"/>).</summary>
    private readonly record struct KeyCursor(decimal Key, int Position)
    {
        public override string ToString() => OpaqueCursor.Encode($"{Key.ToString(CultureInfo.InvariantCulture)}_{Position.ToString(CultureInfo.InvariantCulture)}");

        /// <summary>No text: the first page. Text the server did not write: false.</summary>
        public static bool TryParse(string? text, out KeyCursor? cursor)
        {
            cursor = null;
            if (string.IsNullOrEmpty(text))
            {
                return true;
            }

            if (OpaqueCursor.Decode(text)?.Split('_') is [var key, var position] && decimal.TryParse(key, NumberStyles.Number, CultureInfo.InvariantCulture, out var k)
                && int.TryParse(position, NumberStyles.None, CultureInfo.InvariantCulture, out var p))
            {
                cursor = new KeyCursor(k, p);
                return true;
            }

            return false;
        }
    }

    /// <summary>A keyset cursor on a position alone (a section's Payors, a Payor's Matters), opaque to the client.</summary>
    /// <summary>A sorted or filtered Pagadores page's cursor: the sort it was written for and the last Payor's position.</summary>
    private static class ArrangedCursor
    {
        public static string Of(string signature, int position) => OpaqueCursor.Encode($"{signature}|{position.ToString(CultureInfo.InvariantCulture)}");

        public static bool TryParse(string? text, string signature, out int? position)
        {
            position = null;
            if (string.IsNullOrEmpty(text))
            {
                return true;
            }

            var decoded = OpaqueCursor.Decode(text);
            var bar = decoded?.LastIndexOf('|') ?? -1;
            if (bar < 0 || decoded![..bar] != signature
                || !int.TryParse(decoded[(bar + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var p))
            {
                return false;
            }

            position = p;
            return true;
        }
    }

    private static class PositionCursor
    {
        public static string Of(int position) => OpaqueCursor.Encode(position.ToString(CultureInfo.InvariantCulture));

        public static bool TryParse(string? text, out int? position)
        {
            position = null;
            if (string.IsNullOrEmpty(text))
            {
                return true;
            }

            if (int.TryParse(OpaqueCursor.Decode(text), NumberStyles.None, CultureInfo.InvariantCulture, out var p))
            {
                position = p;
                return true;
            }

            return false;
        }
    }

    /// <summary>The last row of a Professionals page: its Professional, Category and its place among their rows. No rate, no amount.</summary>
    /// <summary>The sort a Profissionais cursor was written for (<c>"-value,professional"</c>; empty: the default order).</summary>
    private static string SortSignature(ListCriteria<PrebillProfessionalRow>? criteria) =>
        criteria is null ? "" : string.Join(',', criteria.Sort.Select(k => (k.Descending ? "-" : "") + k.Field.Name));

    /// <summary>
    /// The last Profissionais row shown: its Professional and Category, which of their rows it is in this order (a sort may part
    /// them, one per rate), and the sort it was written for, so a cursor from another sort is refused.
    /// </summary>
    private readonly record struct ProfessionalCursor(Guid ProfessionalId, Guid? CategoryId, int Ordinal, string Sort)
    {
        public override string ToString() =>
            OpaqueCursor.Encode($"{ProfessionalId:N}.{CategoryId?.ToString("N") ?? "-"}.{Ordinal.ToString(CultureInfo.InvariantCulture)}.{Sort}");

        public static bool TryParse(string? text, out ProfessionalCursor? cursor)
        {
            cursor = null;
            if (string.IsNullOrEmpty(text))
            {
                return true;
            }

            if (OpaqueCursor.Decode(text)?.Split('.') is [var id, var category, var ordinal, var sort] && Guid.TryParseExact(id, "N", out var g)
                && (category == "-" || Guid.TryParseExact(category, "N", out _))
                && int.TryParse(ordinal, NumberStyles.None, CultureInfo.InvariantCulture, out var o))
            {
                cursor = new ProfessionalCursor(g, category == "-" ? null : Guid.ParseExact(category, "N"), o, sort);
                return true;
            }

            return false;
        }
    }
}

public sealed record PrebillSectionRow(
    Guid MatterId, string MatterCode, string MatterTitle, int Position, int Lines, int Minutes, decimal? FeesGross, decimal? Discounts, decimal? FeesNet,
    PrebillSectionReviewView? Review = null);

/// <summary>
/// A section's review (prebill-review §3.2): its state, its Section Reviewer (null: <i>Sem revisor</i>; a screen knows it is the
/// User's by comparing with its own Professional), the restriction or return instruction, the version an act sends back, and where
/// it stands in its flow.
/// </summary>
public sealed record PrebillSectionReviewView(
    PrebillSectionState State, Guid? ReviewerId, string? ReviewerInitials, string? ReviewerName, string? Restriction, string? ReturnInstruction,
    int ContentVersion, int? Step, int Steps, bool HasPrevious, bool HasNext);

/// <summary>One step of a section's reviewer flow, in order; <paramref name="Current"/> is the step the section is at.</summary>
public sealed record PrebillFlowStep(int Step, Guid ProfessionalId, string? Initials, string? Name, bool Current);

public sealed record PrebillSectionPage(IReadOnlyList<PrebillSectionRow> Items, string? Next, int PageSize);

/// <summary>A Payor's row: its share and own discount are terms (shown without amounts); gross, discounts and net are amounts.</summary>
/// <param name="Currency">The currency of this Payor's invoices when it isn't the Pre-bill's (billing-methods-m3b.md §3.4); null otherwise.</param>
/// <param name="NetInCurrency">The net in <paramref name="Currency"/> at the Pre-bill's frozen rate, <c>Round(net × rate)</c>.</param>
/// <param name="Rate">The frozen rate from the Pre-bill's currency to <paramref name="Currency"/>.</param>
public sealed record PrebillPayorView(
    int Position, Guid PayorId, Guid? PersonId, string? Name, decimal? Share, decimal? OwnDiscountPercent, decimal? Gross, decimal? Discounts, decimal? Net,
    string? Currency = null, decimal? NetInCurrency = null, decimal? Rate = null);

/// <summary>
/// An Exchange Rate the Pre-bill used, frozen on it ("Câmbio da pré-fatura", billing-methods-m3b.md §3.4, §3.9): "1 from = rate to", the
/// day of the rate and where it came from; <paramref name="LookbackDays"/> &gt; 0 when the day before the Pre-bill had none.
/// </summary>
public sealed record PrebillExchangeRateView(
    string From, string To, decimal Rate, DateOnly ReferenceDate, DateOnly RateDate, string Source, string? Bulletin, bool Inverted, int LookbackDays);

public sealed record PrebillPayorPage(IReadOnlyList<PrebillPayorView> Items, string? Next, int PageSize)
{
    /// <summary>How many Payors a sorted or filtered read keeps (null on the plain read: the Pre-bill's count).</summary>
    public int? Rows { get; init; }
}

/// <summary>A Payor and its billing office, for the Pagadores tab's sort and filter (<see cref="PrebillService.PayorFieldsFor"/>).</summary>
internal sealed record PrebillPayorListRow(PrebillPayorView View, Guid? BillingOfficeId);

/// <summary>
/// A Payor's part of one section, with the office that numbers and dates its documents (frozen at generation, invoices.md §3.3; null only on
/// rows from before 2026-12-04 whose Pre-bill had no office). An office is not an amount: shown to every User who sees the Pre-bill.
/// </summary>
public sealed record PrebillSectionPayorRow(
    int Position, Guid PayorId, Guid? PersonId, string? Name, decimal? Share, decimal? OwnDiscountPercent, decimal? Gross, decimal? Discounts, decimal? Net,
    IReadOnlyList<PrebillDiscountView> DiscountLines, Guid? BillingOfficeId = null);

public sealed record PrebillSectionPayorPage(IReadOnlyList<PrebillSectionPayorRow> Items, string? Next, int PageSize);

public sealed record PrebillSectionDetail(
    PrebillSectionRow Section, IReadOnlyList<PrebillDiscountView> DiscountLines, PrebillSectionPayorPage Payors, IReadOnlyList<PrebillFlowStep> Flow,
    string? ConcludedBy, DateTimeOffset? ConcludedAt, string? ReturnedBy, DateTimeOffset? ReturnedAt, int LineRows = 0,
    ReviewerOrigin ReviewerOrigin = ReviewerOrigin.None);

public sealed record PrebillContactView(Guid ContactId, Guid PersonId, string? Name, bool Primary);

public sealed record PrebillPayorDetail(PrebillPayorView Payor, JsonNode? Terms, IReadOnlyList<PrebillContactView> Contacts);

public sealed record PrebillPayorMatterRow(Guid MatterId, string MatterCode, string MatterTitle, int Position, decimal? Gross, decimal? Discounts, decimal? Net);

public sealed record PrebillPayorMatterPage(IReadOnlyList<PrebillPayorMatterRow> Items, string? Next, int PageSize);

/// <summary>
/// A row of the per-Professional summary: <paramref name="Minutes"/> is the Billable Time ("Revisado"), <paramref name="Value"/> its value
/// and <paramref name="WorkedValue"/> the Worked Time's at the same rate, in the Pre-bill's currency; <paramref name="Share"/> the percent
/// of the total. Rate and amounts null without <c>billing.view-amounts</c>.
/// </summary>
public sealed record PrebillProfessionalRow(
    Guid ProfessionalId, string? Initials, string? Name, decimal? Rate, string? RateCurrency, int Lines, int Minutes, decimal? Value,
    Guid? CategoryId, string? CategoryName, int WorkedMinutes, decimal? WorkedValue, decimal? Share);

/// <summary>
/// The summary's totals over every row (every page; <paramref name="Rows"/>: how many, the rows of its Export); amounts null without
/// <c>billing.view-amounts</c>.
/// </summary>
/// <summary>The Profissionais totals. <paramref name="Share"/> is set only under a filter: the kept rows' shares summed (null: 100 %).</summary>
public sealed record PrebillProfessionalTotals(int Rows, int Lines, int Minutes, int WorkedMinutes, decimal? Value, decimal? WorkedValue, decimal? Share = null);

public sealed record PrebillProfessionalPage(IReadOnlyList<PrebillProfessionalRow> Items, string? Next, int PageSize, PrebillProfessionalTotals Totals);

/// <summary>
/// A page cursor as the client sees it: base64url text it hands back unchanged and never reads (prebill-review §3.14). It keeps rates
/// and amounts out of URLs and logs at a glance; it is not a secret, and every cursor is checked again when it comes back.
/// </summary>
internal static class OpaqueCursor
{
    public static string Encode(string value) => Microsoft.AspNetCore.WebUtilities.Base64UrlTextEncoder.Encode(System.Text.Encoding.UTF8.GetBytes(value));

    /// <summary>The cursor's text, or null when it isn't one.</summary>
    public static string? Decode(string text)
    {
        try
        {
            return System.Text.Encoding.UTF8.GetString(Microsoft.AspNetCore.WebUtilities.Base64UrlTextEncoder.Decode(text));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
