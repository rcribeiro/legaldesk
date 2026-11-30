namespace LegalDesk.Modules.Billing.Contracts;

/// <summary>
/// E-billing Profiles (ADR-0037 §2, docs/specs/ebilling.md): Time &amp; Expense asks for a Matter's effective Profile when a
/// Time Entry is saved, to know whether codes are required and from which Code Set.
/// </summary>
public interface IEbillingProfiles
{
    /// <summary>
    /// The Matter's effective Profile: its Billing Arrangement's override field by field (when that slice exists), then its
    /// Client's Profile. <see cref="EffectiveEbillingProfile.Disabled"/> when neither enables e-billing or the Matter is unknown.
    /// </summary>
    Task<EffectiveEbillingProfile> EffectiveForMatterAsync(Guid matterId, CancellationToken cancellationToken);
}

/// <summary>
/// What a Time Entry needs from a Matter's effective E-billing Profile: whether it is on, its Code Set (Time &amp; Expense's
/// <c>ebilling_code_set</c>) and which code types are required. Phase is never required by itself: it follows from the task.
/// </summary>
public sealed record EffectiveEbillingProfile(bool Enabled, Guid? CodeSetId, bool RequiresTask, bool RequiresActivity, bool RequiresExpense)
{
    public static readonly EffectiveEbillingProfile Disabled = new(false, null, false, false, false);
}
