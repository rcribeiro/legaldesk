using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Each section's ordered reviewer flow, copied at generation (docs/specs/prebill-review.md §3.2; LegalDesk 12
/// <c>FAT_PREFATURA_REVISORES</c> with <c>ORDEM</c>): the Matter's Matter Reviewer, then its Responsible Partner, then its Other
/// Reviewers in their stored order (owner decision 2026-12-05, Q1, reversing 2026-12-02; <see cref="MatterReviewers.PrebillFlowOrder"/>),
/// each once, only active Professionals with a User who may review (<c>prebills.review-own</c> or <c>prebills.review-edit</c> in any
/// of their Profiles; owner decision 2026-12-04): the others are left out and the next in the route takes their place. The first is
/// the Section Reviewer; a section whose flow is empty has none and shows under <i>Sem revisor</i>. Two queries for the Matters' routes (per 500 Matters), one per 500 Professionals, and one read of who may
/// review (the Tenant's Profiles and those Users) for the whole Pre-bill, whatever the number of sections or lines.
/// </summary>
internal sealed class PrebillReviewerFlows(BillingDbContext db, IMatterDirectory matters, IProfessionalDirectory professionals, PrebillReviewerRights rights)
{
    /// <summary>Sets every section's flow and adds the visibility rows (<see cref="PrebillReviewer"/>) to the context, unsaved.</summary>
    public async Task AssignAsync(Guid prebillId, IReadOnlyList<PrebillMatter> sections, DateOnly on, CancellationToken ct)
    {
        if (sections.Count == 0)
        {
            return;
        }

        var routes = await matters.ReviewersAsync(sections.Select(s => s.MatterId).Distinct().ToList(), ct);
        var people = routes.Values.SelectMany(r => r.PrebillFlowOrder()).Distinct().ToList();
        var withUser = people.Count == 0 ? new HashSet<Guid>()
            : await rights.WhoMayReviewAsync((await professionals.GetAsync(people, on, ct)).Values.Where(p => p.Login is not null && p.Active), ct);
        foreach (var section in sections)
        {
            var flow = routes.TryGetValue(section.MatterId, out var route)
                ? route.PrebillFlowOrder().Where(withUser.Contains).Take(PrebillMatter.MaxFlow).ToList()
                : [];
            section.AssignFlow(flow);
            db.PrebillReviewers.AddRange(flow.Select(p => PrebillReviewer.Of(prebillId, section.Position, p)));
        }
    }
}
