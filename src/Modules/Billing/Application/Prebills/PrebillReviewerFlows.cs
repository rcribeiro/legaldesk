using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Each section's ordered reviewer flow, copied at generation (docs/specs/prebill-review.md §3.2, §3.2.1; ADR-0060; LegalDesk 12
/// <c>FAT_PREFATURA_REVISORES</c> with <c>ORDEM</c>), from the first source that gives at least one active Professional with a User who
/// may review (<c>prebills.review-own</c> or <c>prebills.review-edit</c> in any of their Profiles; owner decision 2026-12-04):
/// <list type="number">
/// <item>the Matter's route: Matter Reviewer, Responsible Partner, Other Reviewers in their stored order (<see cref="MatterReviewers.PrebillFlowOrder"/>);</item>
/// <item>for a child Matter, its parent Matter's route, in the same order;</item>
/// <item>the arrangement's Pre-bill Reviewers, in their order (it replaces the route, Q2);</item>
/// <item>the Client's Responsible Partner;</item>
/// <item>the Default Pre-bill Reviewer (<see cref="PrebillReviewerSettings.DefaultReviewer"/>);</item>
/// <item>nobody: the section shows under <i>Sem revisor</i>.</item>
/// </list>
/// Within a source, people who may not review are left out and the next takes their place. The first is the Section Reviewer, and the
/// section records its <see cref="ReviewerOrigin"/>. Set-based: two queries for the Matters' routes per 500 Matters, the same for their
/// parents when there are child Matters, none for the setting (cached), one per 500 Professionals and one read of who may review for
/// the whole Pre-bill, whatever the number of sections or lines; only when some section's routes give nobody, one for the arrangement's
/// list and one for the Client, and, for people not read yet, one Professional read and one read of who may review. With the flow, the
/// names the navigator sorts by (<see cref="PrebillMatter.Name"/>, ux-v2 §11 step 8b2c), from the Matters' summaries the emission
/// already read (<see cref="UnitMatterSummaries"/>, no query more) and the Professionals read here.
/// </summary>
internal sealed class PrebillReviewerFlows(
    BillingDbContext db, IMatterDirectory matters, UnitMatterSummaries summariesRead, IClientDirectory clients, IProfessionalDirectory professionals,
    PrebillReviewerRights rights, ITenantSettings settings)
{
    /// <summary>
    /// Sets every section's flow and origin and adds the visibility rows (<see cref="PrebillReviewer"/>) to the context, unsaved.
    /// Returns how many sections were left with nobody.
    /// </summary>
    public async Task<int> AssignAsync(Guid prebillId, Guid arrangementId, Guid clientId, IReadOnlyList<PrebillMatter> sections, DateOnly on, CancellationToken ct)
    {
        if (sections.Count == 0)
        {
            return 0;
        }

        var matterIds = sections.Select(s => s.MatterId).Distinct().ToList();
        var routes = (await matters.ReviewersAsync(matterIds, ct)).ToDictionary();
        var parentIds = routes.Values.Select(r => r.ParentMatterId).OfType<Guid>().Where(p => !routes.ContainsKey(p)).Distinct().ToList();
        if (parentIds.Count > 0)
        {
            foreach (var (id, parent) in await matters.ReviewersAsync(parentIds, ct))
            {
                routes[id] = parent;
            }
        }

        var firmDefault = (await settings.GetAsync(ct)).Id(PrebillReviewerSettings.DefaultReviewer);
        var people = routes.Values.SelectMany(r => r.PrebillFlowOrder()).Concat(new[] { firmDefault }.OfType<Guid>()).Distinct().ToList();
        var named = new Dictionary<Guid, ProfessionalSummary>(); // every Professional read here, for the sections' names
        var mayReview = await WhoMayReviewAsync(people, on, named, ct);
        List<Guid> Eligible(IEnumerable<Guid> candidates) => candidates.Where(mayReview.Contains).Take(PrebillMatter.MaxFlow).ToList();

        // The arrangement's list and the Client are read only when a section's own and parent routes give nobody, so the usual
        // Pre-bill costs no extra query.
        IReadOnlyList<Guid> arrangementList = [];
        Guid? clientPartner = null;
        if (sections.Any(s => Resolve(routes.GetValueOrDefault(s.MatterId), routes, [], null, null, Eligible).Origin == ReviewerOrigin.None))
        {
            arrangementList = await db.ArrangementPrebillReviewers.AsNoTracking().Where(r => r.ArrangementId == arrangementId)
                .OrderBy(r => r.Position).ThenBy(r => r.ProfessionalId).Select(r => r.ProfessionalId).ToListAsync(ct);
            clientPartner = (await clients.GetAsync([clientId], ct)).GetValueOrDefault(clientId)?.ResponsiblePartnerId;
            var added = arrangementList.Concat(new[] { clientPartner }.OfType<Guid>()).Where(p => !people.Contains(p)).Distinct().ToList();
            if (added.Count > 0)
            {
                mayReview.UnionWith(await WhoMayReviewAsync(added, on, named, ct));
            }
        }

        var summaries = await summariesRead.GetAsync(matterIds, ct); // the names the navigator sorts by (ux-v2 §11, step 8b2c): the emission's own read
        var withoutReviewer = 0;
        foreach (var section in sections)
        {
            var (flow, origin) = Resolve(routes.GetValueOrDefault(section.MatterId), routes, arrangementList, clientPartner, firmDefault, Eligible);
            section.AssignFlow(flow, origin);
            section.Name(PrebillSectionNames.Of(summaries.GetValueOrDefault(section.MatterId), named));
            section.NameReviewer(section.ReviewerProfessionalId is { } r ? named.GetValueOrDefault(r)?.Name : null);
            db.PrebillReviewers.AddRange(flow.Select(p => PrebillReviewer.Of(prebillId, section.Position, p)));
            if (flow.Count == 0)
            {
                withoutReviewer++;
            }
        }

        return withoutReviewer;
    }

    /// <summary>Who of <paramref name="people"/> may review; every Professional read is kept in <paramref name="named"/>.</summary>
    private async Task<HashSet<Guid>> WhoMayReviewAsync(IReadOnlyCollection<Guid> people, DateOnly on, Dictionary<Guid, ProfessionalSummary> named, CancellationToken ct)
    {
        if (people.Count == 0)
        {
            return [];
        }

        var found = await professionals.GetAsync(people, on, ct);
        foreach (var (id, professional) in found)
        {
            named[id] = professional;
        }

        return (await rights.WhoMayReviewAsync(found.Values.Where(p => p.Login is not null && p.Active), ct)).ToHashSet();
    }

    /// <summary>The first source of ADR-0060 §2 that gives someone who may review (<paramref name="eligible"/> filters a source).</summary>
    internal static (List<Guid> Flow, ReviewerOrigin Origin) Resolve(
        MatterReviewers? route, IReadOnlyDictionary<Guid, MatterReviewers> routes, IReadOnlyList<Guid> arrangementList, Guid? clientPartner, Guid? firmDefault,
        Func<IEnumerable<Guid>, List<Guid>> eligible)
    {
        if (route is not null)
        {
            if (eligible(route.PrebillFlowOrder()) is { Count: > 0 } own)
            {
                return (own, ReviewerOrigin.Matter);
            }

            if (route.ParentMatterId is { } parentId && routes.GetValueOrDefault(parentId) is { } parent
                && eligible(parent.PrebillFlowOrder()) is { Count: > 0 } fromParent)
            {
                return (fromParent, ReviewerOrigin.ParentMatter);
            }
        }

        if (eligible(arrangementList) is { Count: > 0 } fromArrangement)
        {
            return (fromArrangement, ReviewerOrigin.Arrangement);
        }

        if (clientPartner is { } partner && eligible([partner]) is { Count: > 0 } fromClient)
        {
            return (fromClient, ReviewerOrigin.Client);
        }

        if (firmDefault is { } fallback && eligible([fallback]) is { Count: > 0 } fromFirm)
        {
            return (fromFirm, ReviewerOrigin.FirmDefault);
        }

        return ([], ReviewerOrigin.None);
    }
}
