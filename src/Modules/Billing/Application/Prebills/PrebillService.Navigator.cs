using System.Text.Json.Serialization;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The review workspace's navigator (docs/specs/prebill-review-ux-v2.md §2.1, §11): a Pre-bill's sections in a compact projection,
/// in position order, one keyset page of at most <see cref="NavPage"/> at a time (never OFFSET, ADR-0048). Most Pre-bills fit in
/// one page, and then the screen counts, sorts and searches in the browser. A larger one (an arrangement over thousands of Matters)
/// comes page by page: the first page carries the counts of the whole Pre-bill, read in one streamed pass that keeps only the page
/// (constant memory, the same number of queries as a small Pre-bill); later pages are one seek on (prebill_id, position) each with
/// the segment's predicates; a search reads the Matters' names 400 sections at a time and stops after <see cref="NavSearchScan"/>
/// sections, saying where to go on. ≈ 190 bytes a section before the names (≈ 250 with them), ≤ 100 KB an answer; no cache, since every review act changes it.
/// </summary>
internal sealed partial class PrebillService
{
    /// <summary>The most sections in one answer of the navigator.</summary>
    public const int NavPage = 400;

    /// <summary>The most sections one search request reads (ten pages of names) before it answers with where to go on.</summary>
    public const int NavSearchScan = 5_000;

    /// <summary>
    /// The navigator's sort and filter on a large Pre-bill (ux-v2 §6 "Other grids", §11): the columns of <c>prebill_matter</c>, in the
    /// Pre-bill's <c>(prebill_id, position)</c> range; <c>position</c> is the Pre-bill's order and the tiebreak. The reviewer, the
    /// Responsible Partner and the Client sort by the names mirrored on the section (step 8b2c: the reviewer's and partner's names, the
    /// Client's code, as the small Pre-bill's sort in the browser does). <c>net</c> needs amounts.
    /// </summary>
    public static readonly ListFields<PrebillMatter> NavFields = new ListFields<PrebillMatter>()
        .Number("position", s => s.Position)
        .Enum("state", s => s.State)
        .Reference("reviewer", s => s.ReviewerProfessionalId, s => s.ReviewerName)
        .Reference("partner", s => s.ResponsiblePartnerId, s => s.ResponsiblePartnerName)
        .Reference("client", s => s.ClientId, s => s.ClientCode)
        .Number("lines", s => s.Lines)
        .Number("editedLines", s => s.EditedLines)
        .Boolean("edited", s => s.EditedLines > 0, sortable: false)
        .Number("net", s => s.FeesNet)
        .ThenBy(s => s.Position);

    /// <summary>
    /// The conditions on the names mirrored on the section (<see cref="Prebill.SectionNames"/>): on a Pre-bill generated before them,
    /// read through the Matter directory instead, as before step 8b2c.
    /// </summary>
    public static readonly IReadOnlyList<string> NavMatchFields = ["client", "partner"];

    /// <summary>The sorts that need the names mirrored on the section: refused on a Pre-bill generated before them.</summary>
    public static readonly IReadOnlyList<string> NavNameSorts = ["reviewer", "partner", "client"];

    internal const string SectionNamesMissing = "section-names-missing";

    /// <summary>
    /// The navigator's sort and filter from the request: the column conditions for <see cref="NavFields"/>, the Client and partner
    /// conditions (<c>client:in|notIn:ids</c>, <c>partner:in|notIn:ids</c> or <c>partner:empty|notEmpty</c>) apart, and the cursor of a
    /// sorted or filtered page. Problems are a 400.
    /// </summary>
    public static NavQuery? ParseNavQuery(string? sort, string[]? f, string? cursor, bool amounts, out IReadOnlyList<ListProblem> problems)
    {
        var found = new List<ListProblem>();
        var matches = new List<NavMatch>();
        var others = new List<string>();
        foreach (var raw in (f ?? []).Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            var parts = raw.Split(':', 3);
            if (!NavMatchFields.Contains(parts[0]))
            {
                others.Add(raw);
                continue;
            }

            var op = parts.Length > 1 ? parts[1] : "";
            if (op is "empty" or "notEmpty")
            {
                matches.Add(new NavMatch(parts[0], op, new HashSet<Guid>()));
                continue;
            }

            var ids = parts.Length == 3
                ? parts[2].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(v => Guid.TryParse(v, out var g) ? g : (Guid?)null).ToList()
                : [];
            if (op is not ("in" or "notIn") || ids.Count == 0 || ids.Count > ListFields<PrebillMatter>.MaxValues || ids.Any(g => g is null))
            {
                found.Add(new("f", "invalid-filter", $"'{raw}' is not a valid filter: use {parts[0]}:in:<ids> or notIn (at most {ListFields<PrebillMatter>.MaxValues})."));
                continue;
            }

            matches.Add(new NavMatch(parts[0], op, ids.Select(g => g!.Value).ToHashSet()));
        }

        // On a Pre-bill with names every condition is a column (criteria); on an older one the Client and partner conditions go
        // through the Matter directory (matches) over the other columns (legacy).
        var conditions = (f ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        if (!NavFields.TryParse(sort, conditions, out var criteria, out var listProblems) || !NavFields.TryParse(sort, others, out var legacy, out _))
        {
            found.AddRange(listProblems);
        }
        else if (!amounts && (criteria.Sort.Any(k => k.Field.Name == "net") || criteria.Conditions.Any(c => c.Field.Name == "net")))
        {
            found.Add(new("sort", "needs-amounts", "Sorting or filtering by amount needs the permission to see amounts."));
        }
        else if (criteria.CursorProblems(cursor) is { Count: > 0 } bad)
        {
            found.AddRange(bad.Select(p => p with { Path = "cursor" }));
        }
        else if (found.Count == 0)
        {
            problems = found;
            return new NavQuery(criteria, matches, cursor) { Legacy = legacy };
        }

        problems = found;
        return null;
    }

    public async Task<Outcome<PrebillSectionNav>> NavigatorAsync(Guid id, Actor actor, CancellationToken ct, int? after = null, string? segment = null, string? q = null,
        NavQuery? query = null)
    {
        var seg = segment is "mine" or "open" or "done" ? segment : "all";
        var me = await professionals.OfLoginAsync(actor.Login, ct);
        var key = ListText.SearchKey(q);
        List<NavData> rows;
        int? next = null;
        PrebillNavCounts? counts = null;
        string? cursor = null;
        IReadOnlyDictionary<Guid, Legal.Contracts.MatterSummary> info;
        if (query is { Active: true })
        {
            if (await NavQueryAsync(id, me, seg, key, query, ct) is not { } found)
            {
                return Outcome<PrebillSectionNav>.Invalid("sort", SectionNamesMissing, SectionNamesMissingMessage);
            }

            (rows, cursor, info) = found;
        }
        else if (key is not null)
        {
            (rows, next, info) = await NavSearchAsync(id, me, seg, after, key, ct);
        }
        else
        {
            if (after is null)
            {
                (rows, next, counts) = await NavFirstPageAsync(id, me, seg, ct);
            }
            else
            {
                rows = await NavSections(id, me, seg).Where(s => s.Position > after.Value).OrderBy(s => s.Position).Take(NavPage + 1)
                    .Select(s => new NavData(s.MatterId, s.Position, s.State, s.ReviewerProfessionalId, s.ReviewerFlow, s.ReviewerStep, s.Lines, s.Minutes, s.FeesNet, s.EditedLines))
                    .ToListAsync(ct);
                if (rows.Count > NavPage)
                {
                    rows.RemoveAt(NavPage);
                    next = rows[^1].Position;
                }
            }

            info = rows.Count == 0 ? new Dictionary<Guid, Legal.Contracts.MatterSummary>() : await matters.GetAsync(rows.Select(r => r.MatterId).ToList(), ct);
        }

        if (rows.Count == 0 && (counts is null || counts.All == 0) && !await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return Outcome<PrebillSectionNav>.Missing();
        }

        // The reviewers and the Responsible Partners are named in one call (the filter's Sócio responsável, ux-v2 §6).
        var reviewers = await ReviewerNamesAsync(rows.Select(r => r.ReviewerId)
            .Concat(rows.Select(r => info.GetValueOrDefault(r.MatterId)?.ResponsiblePartnerId)), ct);
        var amounts = actor.Can(ViewAmounts);
        var items = rows.Select(r =>
        {
            var m = info.GetValueOrDefault(r.MatterId);
            return new PrebillNavRow(r.MatterId, m?.Code ?? "", m?.Title ?? "", m?.ClientCode ?? "", r.Position, r.State, r.ReviewerId,
                r.Lines, r.Minutes, amounts ? r.Net : null, me is { } who ? PartOf(who, r) : null, r.EditedLines,
                m?.ClientId, m?.ResponsiblePartnerId);
        }).ToList();
        var clients = info.Values.GroupBy(m => m.ClientId).Select(g => new PrebillNavClient(g.Key, g.First().ClientCode, g.First().ClientName))
            .OrderBy(c => c.Code, StringComparer.Ordinal).ToList();
        return Outcome<PrebillSectionNav>.Ok(new PrebillSectionNav(items,
            reviewers.Select(p => new PrebillNavReviewer(p.Key, p.Value.Initials, p.Value.Name)).OrderBy(p => p.Name, StringComparer.Ordinal).ToList(), me,
            next, counts, cursor, clients));
    }

    private const string SectionNamesMissingMessage =
        "This Pre-bill was generated before its sections carried the names to sort by: sort by reviewer, partner or Client after "
        + "\"Cancelar e gerar de novo\", or on the sections read so far.";

    /// <summary>The search over the names mirrored on the section (step 8b2c): the Matter's code and title, the Client's code and name.</summary>
    private static System.Linq.Expressions.Expression<Func<PrebillMatter, bool>> NameSearch(string key) => s =>
        (s.MatterCode != null && s.MatterCode.Contains(key)) || (s.MatterTitle != null && s.MatterTitle.Contains(key))
        || (s.ClientCode != null && s.ClientCode.Contains(key)) || (s.ClientName != null && s.ClientName.Contains(key));

    /// <summary>Only sections of a Pre-bill with names (an EXISTS in the page's own query; asked apart only when the page is empty).</summary>
    private IQueryable<PrebillMatter> WithNames(IQueryable<PrebillMatter> sections, Guid id) =>
        sections.Where(_ => db.Prebills.Any(p => p.Id == id && p.SectionNames));

    private Task<bool> HasSectionNamesAsync(Guid id, CancellationToken ct) => db.Prebills.AsNoTracking().AnyAsync(p => p.Id == id && p.SectionNames, ct);

    private static readonly System.Linq.Expressions.Expression<Func<PrebillMatter, NavData>> NavColumns =
        s => new NavData(s.MatterId, s.Position, s.State, s.ReviewerProfessionalId, s.ReviewerFlow, s.ReviewerStep, s.Lines, s.Minutes, s.FeesNet, s.EditedLines);

    /// <summary>
    /// A sorted or filtered page of a large Pre-bill's navigator (§11): a keyset page of ≤ <see cref="NavPage"/> sections in the
    /// requested order with the column conditions, the search and the Client and partner conditions on the names mirrored on the section
    /// (step 8b2c; one query, then the names to show). On a Pre-bill generated before those names (<see cref="Prebill.SectionNames"/>),
    /// the search and the Client and partner conditions read the sections 400 at a time with their Matters, as before, until a page of
    /// matches is full or <see cref="NavSearchScan"/> sections were read; the cursor then says where to go on. A name sort there: null.
    /// </summary>
    private async Task<(List<NavData> Rows, string? Cursor, IReadOnlyDictionary<Guid, Legal.Contracts.MatterSummary> Info)?> NavQueryAsync(
        Guid id, Guid? me, string seg, string? key, NavQuery query, CancellationToken ct)
    {
        var named = key is not null || query.Matches.Count > 0 || query.Criteria.Sort.Any(k => NavNameSorts.Contains(k.Field.Name));
        var sections = query.Criteria.Filter(NavSections(id, me, seg));
        sections = key is null ? sections : sections.Where(NameSearch(key));
        var page = await query.Criteria.PageAsync(named ? WithNames(sections, id) : sections, db.Database, NavColumns, query.Cursor, NavPage, ct);
        if (page.Items.Count > 0 || !named || await HasSectionNamesAsync(id, ct))
        {
            var rows = page.Items.ToList();
            var names = rows.Count == 0 ? new Dictionary<Guid, Legal.Contracts.MatterSummary>() : await matters.GetAsync(rows.Select(r => r.MatterId).ToList(), ct);
            return (rows, page.Next, names);
        }

        if (query.Criteria.Sort.Any(k => NavNameSorts.Contains(k.Field.Name)))
        {
            return null;
        }

        var criteria = query.Legacy;
        var source = criteria.Filter(NavSections(id, me, seg));
        var found = new List<NavData>();
        var info = new Dictionary<Guid, Legal.Contracts.MatterSummary>();
        var after = query.Cursor;
        var scanned = 0;
        while (true)
        {
            var chunk = await criteria.PageQuery(source, db.Database, NavColumns, after, NavPage).ToListAsync(ct);
            var read = chunk.Take(NavPage).ToList();
            var more = chunk.Count > NavPage;
            if (read.Count == 0)
            {
                return (found, null, info);
            }

            var names = await matters.GetAsync(read.Select(r => r.Item.MatterId).ToList(), ct);
            for (var i = 0; i < read.Count; i++)
            {
                var r = read[i];
                if (names.TryGetValue(r.Item.MatterId, out var m) && NavMatches(m, key, query.Matches))
                {
                    found.Add(r.Item);
                    info[r.Item.MatterId] = m;
                    if (found.Count == NavPage)
                    {
                        return (found, i == read.Count - 1 && !more ? null : criteria.CursorAfter(r), info);
                    }
                }
            }

            scanned += read.Count;
            if (!more)
            {
                return (found, null, info);
            }

            after = criteria.CursorAfter(read[^1]);
            if (scanned >= NavSearchScan)
            {
                return (found, after, info);
            }
        }
    }

    private static bool NavMatches(Legal.Contracts.MatterSummary m, string? key, IReadOnlyList<NavMatch> matches)
    {
        if (key is not null && !(ListText.SearchKey($"{m.Code} {m.Title} {m.ClientCode}") ?? "").Contains(key, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var match in matches)
        {
            Guid? value = match.Field == "client" ? m.ClientId : m.ResponsiblePartnerId;
            var ok = match.Operator switch
            {
                "in" => value is { } v && match.Ids.Contains(v),
                "notIn" => value is not { } w || !match.Ids.Contains(w),
                "empty" => value is null,
                _ => value is not null,
            };
            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The first page and the whole Pre-bill's counts in one pass: the sections stream in position order, every one is counted, and
    /// only the first <see cref="NavPage"/> of the segment are kept (one more says there is a next page).
    /// </summary>
    private async Task<(List<NavData> Rows, int? Next, PrebillNavCounts Counts)> NavFirstPageAsync(Guid id, Guid? me, string seg, CancellationToken ct)
    {
        var rows = new List<NavData>();
        int? next = null;
        int all = 0, mine = 0, open = 0, myDone = 0, myTotal = 0;
        var stream = db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id).OrderBy(s => s.Position)
            .Select(s => new NavData(s.MatterId, s.Position, s.State, s.ReviewerProfessionalId, s.ReviewerFlow, s.ReviewerStep, s.Lines, s.Minutes, s.FeesNet, s.EditedLines))
            .AsAsyncEnumerable();
        await foreach (var r in stream.WithCancellation(ct))
        {
            all++;
            var isOpen = IsOpenSection(r.State);
            open += isOpen ? 1 : 0;
            var part = me is { } who ? PartOf(who, r) : null;
            mine += part == "current" ? 1 : 0;
            myDone += part == "done" ? 1 : 0;
            myTotal += part is null ? 0 : 1;
            if (seg switch { "mine" => part == "current", "open" => isOpen, "done" => !isOpen, _ => true })
            {
                if (rows.Count < NavPage)
                {
                    rows.Add(r);
                }
                else
                {
                    next ??= rows[^1].Position;
                }
            }
        }

        return (rows, next, new PrebillNavCounts(all, mine, open, all - open, myDone, myTotal));
    }

    /// <summary>
    /// A search over a large Pre-bill: the segment's sections after <paramref name="after"/> whose mirrored names hold the text (step
    /// 8b2c). On a Pre-bill generated before those names, 400 at a time with their Matters' names, until a page of matches is full or
    /// <see cref="NavSearchScan"/> sections were read; then <c>next</c> says where to go on.
    /// </summary>
    private async Task<(List<NavData> Rows, int? Next, IReadOnlyDictionary<Guid, Legal.Contracts.MatterSummary> Info)> NavSearchAsync(
        Guid id, Guid? me, string seg, int? after, string key, CancellationToken ct)
    {
        // The names mirrored on the section (step 8b2c): one seek in position order.
        var hits = await WithNames(NavSections(id, me, seg).Where(s => s.Position > (after ?? 0)).Where(NameSearch(key)), id)
            .OrderBy(s => s.Position).Take(NavPage + 1).Select(NavColumns).ToListAsync(ct);
        if (hits.Count > 0 || await HasSectionNamesAsync(id, ct))
        {
            int? more = null;
            if (hits.Count > NavPage)
            {
                hits.RemoveAt(NavPage);
                more = hits[^1].Position;
            }

            return (hits, more, hits.Count == 0 ? new Dictionary<Guid, Legal.Contracts.MatterSummary>() : await matters.GetAsync(hits.Select(r => r.MatterId).ToList(), ct));
        }

        // A Pre-bill generated before the names: its Matters' names, 400 sections at a time.
        var found = new List<NavData>();
        var info = new Dictionary<Guid, Legal.Contracts.MatterSummary>();
        var from = after ?? 0;
        var scanned = 0;
        while (true)
        {
            var chunk = await NavSections(id, me, seg).Where(s => s.Position > from).OrderBy(s => s.Position).Take(NavPage)
                .Select(NavColumns).ToListAsync(ct);
            if (chunk.Count == 0)
            {
                return (found, null, info);
            }

            var names = await matters.GetAsync(chunk.Select(r => r.MatterId).ToList(), ct);
            foreach (var r in chunk)
            {
                from = r.Position;
                if (names.TryGetValue(r.MatterId, out var m)
                    && (ListText.SearchKey($"{m.Code} {m.Title} {m.ClientCode}") ?? "").Contains(key, StringComparison.Ordinal))
                {
                    found.Add(r);
                    info[r.MatterId] = m;
                    if (found.Count == NavPage)
                    {
                        return (found, from, info);
                    }
                }
            }

            scanned += chunk.Count;
            if (chunk.Count < NavPage)
            {
                return (found, null, info);
            }

            if (scanned >= NavSearchScan)
            {
                return (found, from, info);
            }
        }
    }

    /// <summary>A segment of the navigator as predicates on (prebill_id, position): mine is the User's to review now.</summary>
    private IQueryable<PrebillMatter> NavSections(Guid id, Guid? me, string seg)
    {
        var query = db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id);
        return seg switch
        {
            "mine" when me is { } who => query.Where(s =>
                (s.State == PrebillSectionState.Pending || s.State == PrebillSectionState.InReview || s.State == PrebillSectionState.Returned)
                && s.ReviewerProfessionalId == who),
            "mine" => query.Where(s => false),
            "open" => query.Where(s => s.State == PrebillSectionState.Pending || s.State == PrebillSectionState.InReview || s.State == PrebillSectionState.Returned),
            "done" => query.Where(s => s.State != PrebillSectionState.Pending && s.State != PrebillSectionState.InReview && s.State != PrebillSectionState.Returned),
            _ => query,
        };
    }

    private static bool IsOpenSection(PrebillSectionState state) =>
        state is PrebillSectionState.Pending or PrebillSectionState.InReview or PrebillSectionState.Returned;

    /// <summary>
    /// The User's part in a section (§2.1 "my progress"): <c>current</c> when it is theirs to review now; <c>done</c> when they were an
    /// earlier step of its flow, or its step when it was concluded; <c>later</c> when they come after the current step of an open one.
    /// Null when they have no part in it.
    /// </summary>
    internal static string? PartOf(Guid me, NavData r)
    {
        var open = IsOpenSection(r.State);
        if (open && r.ReviewerId == me)
        {
            return "current";
        }

        var flow = PrebillMatter.ParseFlow(r.ReviewerFlow);
        var done = false;
        var later = false;
        for (var i = 0; i < flow.Count; i++)
        {
            if (flow[i] != me)
            {
                continue;
            }

            if (i < r.ReviewerStep || (!open && i == r.ReviewerStep))
            {
                done = true;
            }
            else if (open && i > r.ReviewerStep)
            {
                later = true;
            }
        }

        if (!open && r.ReviewerId == me)
        {
            done = true; // concluded by me, or delegated to me and concluded
        }

        return done ? "done" : later ? "later" : null;
    }

    internal sealed record NavData(
        Guid MatterId, int Position, PrebillSectionState State, Guid? ReviewerId, string? ReviewerFlow, int ReviewerStep, int Lines, int Minutes, decimal Net,
        int EditedLines);
}

/// <summary>
/// The navigator's answer (prebill-review-ux-v2 §2.1): one page of sections in position order, the reviewers named once, and the
/// User's own Professional (null: none), which the screen compares with each <see cref="PrebillNavRow.ReviewerId"/>.
/// <paramref name="Next"/> is the position to ask after (<c>?after=</c>) when more sections follow; null when this is the last page.
/// <paramref name="Clients"/> names the rows' Clients once. <paramref name="Cursor"/> replaces <paramref name="Next"/> on a sorted or filtered page (<c>?cursor=</c>).
/// <paramref name="Counts"/> come with the first page of a list (no <c>after</c>, no search): the whole Pre-bill's segments and the
/// User's progress, whatever the page holds.
/// </summary>
/// <summary>
/// The navigator's sort and filter (ux-v2 §6 "Other grids"): the column criteria, the Client and partner conditions and the cursor of a
/// sorted or filtered page. Not active (the plain pages by position) when none is given.
/// </summary>
public sealed record NavQuery(ListCriteria<PrebillMatter> Criteria, IReadOnlyList<NavMatch> Matches, string? Cursor)
{
    /// <summary>The column criteria without the Client and partner conditions, for a Pre-bill generated before the names (step 8b2c).</summary>
    public required ListCriteria<PrebillMatter> Legacy { get; init; }

    public bool Active => Criteria.Sort.Count > 0 || Criteria.Conditions.Count > 0 || Matches.Count > 0 || Cursor is not null;
}

/// <summary>A navigator condition on the Matter (<c>client</c> or <c>partner</c>): in, notIn, empty or notEmpty.</summary>
public sealed record NavMatch(string Field, string Operator, IReadOnlySet<Guid> Ids);

public sealed record PrebillSectionNav(
    IReadOnlyList<PrebillNavRow> Items, IReadOnlyList<PrebillNavReviewer> Reviewers, Guid? Me, int? Next = null, PrebillNavCounts? Counts = null,
    string? Cursor = null, IReadOnlyList<PrebillNavClient>? Clients = null);

/// <summary>
/// The navigator's counts over the whole Pre-bill: every section, the User's to review now (Meus), the open and the concluded ones,
/// and the User's progress (<paramref name="MyDone"/> of <paramref name="MyTotal"/> sections they have a part in).
/// </summary>
public sealed record PrebillNavCounts(int All, int Mine, int Open, int Done, int MyDone, int MyTotal);

/// <summary>
/// One section in the navigator. <paramref name="Net"/> only with <c>billing.view-amounts</c>. <paramref name="Mine"/> is the User's
/// part: <c>current</c>, <c>done</c>, <c>later</c> or null (<see cref="PrebillService.PartOf"/>). <paramref name="EditedLines"/>: how many
/// of its lines differ from their originals now ("47 ed.", ux-v2 §8).
/// </summary>
public sealed record PrebillNavRow(
    Guid MatterId, string Code, string Title, string ClientCode, int Position, PrebillSectionState State, Guid? ReviewerId, int Lines, int Minutes,
    decimal? Net, string? Mine, int EditedLines = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ClientId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ResponsiblePartnerId = null);

/// <summary>A Client the navigator's rows name, once per answer (the filter's Cliente, ux-v2 §6).</summary>
public sealed record PrebillNavClient(Guid Id, string Code, string Name);

public sealed record PrebillNavReviewer(Guid Id, string? Initials, string? Name);
