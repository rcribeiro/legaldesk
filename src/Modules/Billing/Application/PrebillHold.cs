using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// Billing's Tenant Settings (ADR-0044): <c>billing.holdPrebillsUntilTimeReviewed</c> (ADR-0053 §8; docs/specs/time-review-by-matter.md
/// §3.3, plan step 8), off by default. On, an arrangement whose items include a billable entry still Pending in Billing Review
/// gets no Pre-bill and a Billing Issue <c>time-not-reviewed</c> instead (the whole arrangement is held, owner 2026-12-01).
/// </summary>
internal sealed class BillingSettings : ITenantSettingsProvider
{
    public const string HoldPrebillsUntilTimeReviewed = "billing.holdPrebillsUntilTimeReviewed";

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } = [new(HoldPrebillsUntilTimeReviewed, TenantSettingType.Boolean, false)];

    public Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ConfigurationProblem>>([]);
}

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
