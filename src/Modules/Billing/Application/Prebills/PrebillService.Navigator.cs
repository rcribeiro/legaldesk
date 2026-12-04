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

    public async Task<PrebillSectionNav?> NavigatorAsync(Guid id, Actor actor, CancellationToken ct, int? after = null, string? segment = null, string? q = null)
    {
        var seg = segment is "mine" or "open" or "done" ? segment : "all";
        var me = await professionals.OfLoginAsync(actor.Login, ct);
        var key = ListText.SearchKey(q);
        List<NavData> rows;
        int? next = null;
        PrebillNavCounts? counts = null;
        IReadOnlyDictionary<Guid, Legal.Contracts.MatterSummary> info;
        if (key is not null)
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
            return null;
        }

        var reviewers = await ReviewerNamesAsync(rows.Select(r => r.ReviewerId), ct);
        var amounts = actor.Can(ViewAmounts);
        var items = rows.Select(r =>
        {
            var m = info.GetValueOrDefault(r.MatterId);
            return new PrebillNavRow(r.MatterId, m?.Code ?? "", m?.Title ?? "", m?.ClientCode ?? "", r.Position, r.State, r.ReviewerId,
                r.Lines, r.Minutes, amounts ? r.Net : null, me is { } who ? PartOf(who, r) : null, r.EditedLines);
        }).ToList();
        return new PrebillSectionNav(items,
            reviewers.Select(p => new PrebillNavReviewer(p.Key, p.Value.Initials, p.Value.Name)).OrderBy(p => p.Name, StringComparer.Ordinal).ToList(), me,
            next, counts);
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
    /// A search over a large Pre-bill: the segment's sections after <paramref name="after"/>, 400 at a time with their Matters' names,
    /// until a page of matches is full or <see cref="NavSearchScan"/> sections were read; then <c>next</c> says where to go on.
    /// </summary>
    private async Task<(List<NavData> Rows, int? Next, IReadOnlyDictionary<Guid, Legal.Contracts.MatterSummary> Info)> NavSearchAsync(
        Guid id, Guid? me, string seg, int? after, string key, CancellationToken ct)
    {
        var found = new List<NavData>();
        var info = new Dictionary<Guid, Legal.Contracts.MatterSummary>();
        var from = after ?? 0;
        var scanned = 0;
        while (true)
        {
            var chunk = await NavSections(id, me, seg).Where(s => s.Position > from).OrderBy(s => s.Position).Take(NavPage)
                .Select(s => new NavData(s.MatterId, s.Position, s.State, s.ReviewerProfessionalId, s.ReviewerFlow, s.ReviewerStep, s.Lines, s.Minutes, s.FeesNet, s.EditedLines))
                .ToListAsync(ct);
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
/// <paramref name="Counts"/> come with the first page of a list (no <c>after</c>, no search): the whole Pre-bill's segments and the
/// User's progress, whatever the page holds.
/// </summary>
public sealed record PrebillSectionNav(
    IReadOnlyList<PrebillNavRow> Items, IReadOnlyList<PrebillNavReviewer> Reviewers, Guid? Me, int? Next = null, PrebillNavCounts? Counts = null);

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
    decimal? Net, string? Mine, int EditedLines = 0);

public sealed record PrebillNavReviewer(Guid Id, string? Initials, string? Name);
