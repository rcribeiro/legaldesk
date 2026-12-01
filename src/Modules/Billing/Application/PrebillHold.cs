using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// What Pre-bill generation asks before it bills an arrangement's period (plan step 8, consumed by the Pre-bill emission slice):
/// null when the Tenant doesn't hold Pre-bills or every billable entry is reviewed; otherwise the Billing Issue's code and the
/// Matters with how many entries wait for Billing Review. Callers pass every Matter the arrangement covers for the period's Fees
/// (its full Billing Coverage, ADR-0045), not only the Matters with items selected so far: the whole arrangement is held.
/// </summary>
internal sealed class PrebillHold(ITenantSettings settings, ITimeBillingReview review)
{
    public const string IssueCode = "time-not-reviewed";

    public async Task<PrebillHoldResult?> CheckAsync(IReadOnlyCollection<Guid> matterIds, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (!(await settings.GetAsync(ct)).Boolean(BillingSettings.HoldPrebillsUntilTimeReviewed))
        {
            return null;
        }

        var waiting = await review.UnreviewedAsync(matterIds, from, to, ct);
        return waiting.Count == 0 ? null : new PrebillHoldResult(IssueCode, waiting);
    }
}

/// <summary>An arrangement held until its time is reviewed: the Billing Issue's code and the Matters with entries waiting.</summary>
internal sealed record PrebillHoldResult(string Code, IReadOnlyList<UnreviewedTime> Matters);
