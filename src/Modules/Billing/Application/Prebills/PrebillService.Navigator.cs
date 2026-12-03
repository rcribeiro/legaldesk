using LegalDesk.Modules.Billing.Domain;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The review workspace's navigator (docs/specs/prebill-review-ux-v2.md §2.1, §11): every section of a Pre-bill at once, in a compact
/// projection, so the screen counts its segments (Meus, A revisar, Concluídos, Todos), the User's progress, and sorts and searches
/// without asking again. A Pre-bill holds at most 500 sections (prebill-review §4), so no paging: one range of the
/// (prebill_id, position) index, then the User's Professional, the Matters' names and the reviewers' names, one call each, whatever
/// the number of sections. ≈ 120 bytes a section; no cache, since every review act changes it.
/// </summary>
internal sealed partial class PrebillService
{
    public async Task<PrebillSectionNav?> NavigatorAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var rows = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id).OrderBy(s => s.Position)
            .Select(s => new NavData(s.MatterId, s.Position, s.State, s.ReviewerProfessionalId, s.ReviewerFlow, s.ReviewerStep, s.Lines, s.Minutes, s.FeesNet))
            .ToListAsync(ct);
        if (rows.Count == 0 && !await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return null;
        }

        var me = await professionals.OfLoginAsync(actor.Login, ct);
        var info = rows.Count == 0 ? new Dictionary<Guid, Legal.Contracts.MatterSummary>() : await matters.GetAsync(rows.Select(r => r.MatterId).ToList(), ct);
        var reviewers = await ReviewerNamesAsync(rows.Select(r => r.ReviewerId), ct);
        var amounts = actor.Can(ViewAmounts);
        var items = rows.Select(r =>
        {
            var m = info.GetValueOrDefault(r.MatterId);
            return new PrebillNavRow(r.MatterId, m?.Code ?? "", m?.Title ?? "", m?.ClientCode ?? "", r.Position, r.State, r.ReviewerId,
                r.Lines, r.Minutes, amounts ? r.Net : null, me is { } who ? PartOf(who, r) : null);
        }).ToList();
        return new PrebillSectionNav(items,
            reviewers.Select(p => new PrebillNavReviewer(p.Key, p.Value.Initials, p.Value.Name)).OrderBy(p => p.Name, StringComparer.Ordinal).ToList(), me);
    }

    /// <summary>
    /// The User's part in a section (§2.1 "my progress"): <c>current</c> when it is theirs to review now; <c>done</c> when they were an
    /// earlier step of its flow, or its step when it was concluded; <c>later</c> when they come after the current step of an open one.
    /// Null when they have no part in it.
    /// </summary>
    internal static string? PartOf(Guid me, NavData r)
    {
        var open = r.State is PrebillSectionState.Pending or PrebillSectionState.InReview or PrebillSectionState.Returned;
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
        Guid MatterId, int Position, PrebillSectionState State, Guid? ReviewerId, string? ReviewerFlow, int ReviewerStep, int Lines, int Minutes, decimal Net);
}

/// <summary>
/// The navigator's list (prebill-review-ux-v2 §2.1): every section in position order, the reviewers named once, and the User's own
/// Professional (null: none), which the screen compares with each <see cref="PrebillNavRow.ReviewerId"/>.
/// </summary>
public sealed record PrebillSectionNav(IReadOnlyList<PrebillNavRow> Items, IReadOnlyList<PrebillNavReviewer> Reviewers, Guid? Me);

/// <summary>
/// One section in the navigator. <paramref name="Net"/> only with <c>billing.view-amounts</c>. <paramref name="Mine"/> is the User's
/// part: <c>current</c>, <c>done</c>, <c>later</c> or null (<see cref="PrebillService.PartOf"/>).
/// </summary>
public sealed record PrebillNavRow(
    Guid MatterId, string Code, string Title, string ClientCode, int Position, PrebillSectionState State, Guid? ReviewerId, int Lines, int Minutes,
    decimal? Net, string? Mine);

public sealed record PrebillNavReviewer(Guid Id, string? Initials, string? Name);
