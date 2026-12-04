using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Who may review on Pre-bills (docs/specs/prebill-review.md §3.2, §3.13; owner decision 2026-12-04, §7 O11): a User whose Profiles grant
/// <c>prebills.review-own</c> or <c>prebills.review-edit</c>. Entering a flow, receiving a delegation or a second review reads every Profile
/// the User holds (they may switch to the reviewing one); acting as the Section Reviewer reads the Active Profile, at the time of the act.
/// </summary>
internal sealed class PrebillReviewerRights(IUserDirectory users)
{
    /// <summary>The Permissions that let a User review a section.</summary>
    public static readonly string[] Reviewing = [Permissions.PrebillsReviewOwn, Permissions.PrebillsReviewEdit];

    /// <summary>The refusal code when the Professional chosen to review may not (§3.2).</summary>
    public const string NotPermitted = "reviewer-not-permitted";

    /// <summary>
    /// Why the Section Reviewer may not act: their Active Profile lacks the Permission. They may hold it in another Profile (flows and
    /// delegations read all of them), so the message says to switch first (owner decision 2026-12-04, prebill-review §3.2).
    /// </summary>
    public const string NoReviewRightMessage =
        "Your active profile doesn't allow reviewing prebills. Switch to a profile with \"Review my matters on prebills\" (profile menu, top right) or ask a Tenant Admin for one.";

    /// <summary>The actor's Active Profile lets them act on the sections they are the Section Reviewer of.</summary>
    public static bool ActsAsReviewer(Actor actor) => actor.Can(Permissions.PrebillsReviewOwn) || actor.Can(Permissions.PrebillsReviewEdit);

    /// <summary>Which of <paramref name="people"/> may review: one read of their Users and the Tenant's Profiles, whatever their number.</summary>
    public async Task<IReadOnlySet<Guid>> WhoMayReviewAsync(IEnumerable<ProfessionalSummary> people, CancellationToken ct)
    {
        var withLogin = people.Where(p => p.Login is not null).ToList();
        if (withLogin.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var may = await users.MayEverAsync(withLogin.Select(p => p.Login!).Distinct().ToList(), Reviewing, ct);
        return withLogin.Where(p => may.Contains(p.Login!.Trim().ToLowerInvariant())).Select(p => p.Id).ToHashSet();
    }

    /// <summary>Whether one Professional may review (delegation, <i>Assumir</i>, second review, next/previous step).</summary>
    public async Task<bool> MayReviewAsync(ProfessionalSummary person, CancellationToken ct) =>
        (await WhoMayReviewAsync([person], ct)).Contains(person.Id);
}
