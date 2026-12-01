using LegalDesk.Modules.Legal.Contracts;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// One row of the Matter review route read model (ADR-0053 §3; docs/specs/time-review-by-matter.md §3.1): a Professional on a
/// Matter's route (Responsible Partner, Matter Reviewer or Other Reviewer) with the Matter's code and Client, so "the Matters
/// I review" is one index range among millions without joining Legal's tables (ADR-0007). Kept by Legal's Matter saves through
/// <see cref="IMatterReviewRouteHandler"/> and repaired nightly. Never a source of truth: authorization re-reads the Matter.
/// </summary>
public sealed class MatterReviewRoute
{
    private MatterReviewRoute()
    {
        MatterCode = "";
    }

    public Guid ProfessionalId { get; private set; }
    public Guid MatterId { get; private set; }
    public MatterReviewRole Role { get; private set; }

    /// <summary>The Matter Code (ADR-0049), the Revisão por caso list's order.</summary>
    public string MatterCode { get; private set; }

    public Guid ClientId { get; private set; }

    /// <summary>The rows of a Matter's route as Legal has it now (a Professional once, with the strongest role).</summary>
    public static IEnumerable<MatterReviewRoute> Of(MatterReviewers matter) => matter.Route().Select(r => new MatterReviewRoute
    {
        ProfessionalId = r.ProfessionalId,
        MatterId = matter.MatterId,
        Role = r.Role,
        MatterCode = matter.Code,
        ClientId = matter.ClientId,
    });

    /// <summary>Whether this row says the same as <paramref name="other"/> (the reconciliation's comparison).</summary>
    public bool SameAs(MatterReviewRoute other) =>
        (ProfessionalId, MatterId, Role, MatterCode, ClientId) == (other.ProfessionalId, other.MatterId, other.Role, other.MatterCode, other.ClientId);
}
