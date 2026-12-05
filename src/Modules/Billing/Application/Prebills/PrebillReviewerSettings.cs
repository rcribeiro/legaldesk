using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The Default Pre-bill Reviewer (glossary; ADR-0060 §2.5, §3; docs/specs/prebill-review.md §3.2.1): the Professional who reviews a
/// section when neither its Matter's route, its parent's, the arrangement's Pre-bill Reviewers nor the Client's Responsible Partner give
/// anyone who may review. Required before a Pre-bill Batch starts (<see cref="Required"/>). Saving it checks that the Professional is
/// active and has a User whose Profiles may review (<c>reviewer-not-permitted</c>); a saved one who later loses that shows as a warning
/// on the settings screen (the screen validates every key) and is skipped at generation.
/// </summary>
internal sealed class PrebillReviewerSettings(
    IProfessionalDirectory professionals, PrebillReviewerRights rights, BillingClock clock, IServiceProvider services) : ITenantSettingsProvider
{
    public const string DefaultReviewer = "billing.defaultPrebillReviewerId";

    /// <summary>The refusal of a batch while <see cref="DefaultReviewer"/> is unset.</summary>
    public const string Required = "default-reviewer-required";

    public const string RequiredMessage =
        "Set the default pre-bill reviewer (Administration › Settings › Pre-bill review) before generating pre-bills: it reviews any matter that has nobody else who may review.";

    /// <summary>The refusal of a batch while the saved default is inactive, has no User, or may not review (ADR-0060 §3).</summary>
    public const string Ineligible = "default-reviewer-ineligible";

    public const string IneligibleMessage =
        "The default pre-bill reviewer can no longer review (inactive, without a user, or without the permission to review pre-bills): choose another in Administration › Settings › Pre-bill review before generating pre-bills.";

    /// <summary>A change that clears a saved <see cref="DefaultReviewer"/>: it can be replaced, never removed (ADR-0060 §3).</summary>
    public const string NotRemovable = "default-reviewer-not-removable";

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } = [new(DefaultReviewer, TenantSettingType.Id)];

    public async Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        if (!keys.Contains(DefaultReviewer))
        {
            return [];
        }

        // Required before the first batch and never cleared after (review of #343). Unset and never set: the "required" warning the
        // settings screen shows. A change clearing the published one: refused as not removable. The published values come from the
        // configuration service that is validating (resolved here, not injected, since it depends on the providers).
        if (values.Id(DefaultReviewer) is not { } id)
        {
            var published = await services.GetRequiredService<ITenantSettings>().GetAsync(ct);
            return published.Id(DefaultReviewer) is null
                ? [new($"settings.{DefaultReviewer}", Required, "Choose the default pre-bill reviewer before the first pre-bill batch.")]
                : [new($"settings.{DefaultReviewer}", NotRemovable, "The default pre-bill reviewer can be replaced, not removed.")];
        }

        return await EligibilityAsync(id, ct) switch
        {
            null => [],
            "not-found" => [new($"settings.{DefaultReviewer}", "not-found", "This professional doesn't exist.")],
            var code => [new($"settings.{DefaultReviewer}", code,
                "Choose an active professional whose user may review pre-bills (Review my matters on prebills or Review any prebill).")],
        };
    }

    /// <summary>
    /// Why a batch may not start now (ADR-0060 §3), or null: <see cref="Required"/> while no default is saved, <see cref="Ineligible"/>
    /// when the saved one is inactive, has no User or may not review. Two reads (the Professional, who may review); the setting is cached.
    /// </summary>
    public async Task<(string Code, string Message)?> BatchRefusalAsync(TenantSettingValues values, CancellationToken ct) =>
        values.Id(DefaultReviewer) is not { } id ? (Required, RequiredMessage)
            : await EligibilityAsync(id, ct) is null ? null
            : (Ineligible, IneligibleMessage);

    /// <summary>null when <paramref name="id"/> is an active Professional with a User who may review; else "not-found" or <see cref="PrebillReviewerRights.NotPermitted"/>.</summary>
    private async Task<string?> EligibilityAsync(Guid id, CancellationToken ct)
    {
        var person = (await professionals.GetAsync([id], clock.Today, ct)).GetValueOrDefault(id);
        if (person is null)
        {
            return "not-found";
        }

        return person.Active && person.Login is not null && await rights.MayReviewAsync(person, ct) ? null : PrebillReviewerRights.NotPermitted;
    }
}
