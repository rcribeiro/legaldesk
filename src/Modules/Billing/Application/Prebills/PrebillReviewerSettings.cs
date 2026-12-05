using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The Default Pre-bill Reviewer (glossary; ADR-0060 §2.5, §3; docs/specs/prebill-review.md §3.2.1): the Professional who reviews a
/// section when neither its Matter's route, its parent's, the arrangement's Pre-bill Reviewers nor the Client's Responsible Partner give
/// anyone who may review. Required before a Pre-bill Batch starts (<see cref="Required"/>). Saving it checks that the Professional is
/// active and has a User whose Profiles may review (<c>reviewer-not-permitted</c>); a saved one who later loses that shows as a warning
/// on the settings screen (the screen validates every key) and is skipped at generation.
/// </summary>
internal sealed class PrebillReviewerSettings(IProfessionalDirectory professionals, PrebillReviewerRights rights, BillingClock clock) : ITenantSettingsProvider
{
    public const string DefaultReviewer = "billing.defaultPrebillReviewerId";

    /// <summary>The refusal of a batch while <see cref="DefaultReviewer"/> is unset.</summary>
    public const string Required = "default-reviewer-required";

    public const string RequiredMessage =
        "Set the default pre-bill reviewer (Administration › Settings › Pre-bill review) before generating pre-bills: it reviews any matter that has nobody else who may review.";

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } = [new(DefaultReviewer, TenantSettingType.Id)];

    public async Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        if (!keys.Contains(DefaultReviewer) || values.Id(DefaultReviewer) is not { } id)
        {
            return [];
        }

        var person = (await professionals.GetAsync([id], clock.Today, ct)).GetValueOrDefault(id);
        if (person is null)
        {
            return [new($"settings.{DefaultReviewer}", "not-found", "This professional doesn't exist.")];
        }

        return person.Active && person.Login is not null && await rights.MayReviewAsync(person, ct)
            ? []
            : [new($"settings.{DefaultReviewer}", PrebillReviewerRights.NotPermitted,
                "Choose an active professional whose user may review prebills (Review my matters on prebills or Review any prebill).")];
    }
}
