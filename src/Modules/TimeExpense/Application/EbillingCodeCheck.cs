using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// The e-billing codes of a Time Entry (ADR-0037 §4–5; docs/specs/ebilling.md, "Time Entry: new fields"). The server validates
/// against the Matter's effective E-billing Profile; the screen only helps. Codes are copied as text, never linked, so a later
/// change to the Code Set never rewrites a recorded entry.
/// </summary>
internal sealed class EbillingCodeCheck(TimeExpenseDbContext db, IEbillingProfiles profiles)
{
    public const string Unknown = "ebilling-code-unknown";
    public const string Required = "ebilling-code-required";
    public const string TaskNotInPhase = "ebilling-task-not-in-phase";
    public const string ActivityWithoutTask = "ebilling-activity-without-task";
    public const string PhaseWithoutTask = "ebilling-phase-without-task";

    /// <summary>
    /// The codes to store for an entry on <paramref name="matterId"/>: null when the effective Profile is not enabled (codes
    /// sent are ignored and cleared, as LegalDesk 12 <c>LimpaEbilling.cs:40-72</c>, RN-161); otherwise the validated codes
    /// with the Code Set's key, adding every problem found to <paramref name="problems"/>.
    /// </summary>
    /// <remarks>Step 1 of the Spec (fill from the Activity Type's mapping) comes with the Mappings slice.</remarks>
    public async Task<EbillingCodes?> CheckAsync(Guid matterId, EbillingInput? sent, List<FieldProblem> problems, CancellationToken ct)
    {
        var profile = await profiles.EffectiveForMatterAsync(matterId, ct);
        if (!profile.Enabled || profile.CodeSetId is not { } setId)
        {
            return null;
        }

        var setKey = await db.EbillingCodeSets.AsNoTracking().Where(s => s.Id == setId).Select(s => s.Key).FirstOrDefaultAsync(ct) ?? "";
        var phase = Clean(sent?.Phase);
        var task = Clean(sent?.Task);
        var activity = Clean(sent?.Activity);
        var texts = new[] { phase, task, activity }.OfType<string>().Distinct().ToList();
        var codes = texts.Count == 0
            ? []
            : await db.EbillingCodes.AsNoTracking().Where(c => c.CodeSetId == setId && texts.Contains(c.Code)).ToListAsync(ct);
        EbillingCode? Find(EbillingCodeType type, string? code) => code is null ? null : codes.FirstOrDefault(c => c.Type == type && c.Code == code);

        // Each code present must exist, active, with its type, in the Profile's Code Set.
        var taskCode = Find(EbillingCodeType.Task, task);
        if (task is not null && taskCode is not { Active: true })
        {
            problems.Add(new("ebilling.task", Unknown, $"The task code {task} is not an active task of the Code Set {setKey}."));
        }

        // The phase may be omitted: it is taken from the task.
        EbillingCode? phaseCode;
        if (phase is null && taskCode?.PhaseId is { } fromTask)
        {
            phaseCode = await db.EbillingCodes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == fromTask, ct);
            phase = phaseCode?.Code;
        }
        else
        {
            phaseCode = Find(EbillingCodeType.Phase, phase);
        }

        if (phase is not null && phaseCode is not { Active: true })
        {
            problems.Add(new("ebilling.phase", Unknown, $"The phase code {phase} is not an active phase of the Code Set {setKey}."));
        }
        else if (phaseCode is not null && taskCode is { Active: true } && taskCode.PhaseId != phaseCode.Id)
        {
            problems.Add(new("ebilling.task", TaskNotInPhase, $"The task {task} is not in the phase {phase}."));
        }

        if (activity is not null && Find(EbillingCodeType.Activity, activity) is not { Active: true })
        {
            problems.Add(new("ebilling.activity", Unknown, $"The activity code {activity} is not an active activity of the Code Set {setKey}."));
        }

        // A phase alone classifies nothing: LEDES lines carry the task (and the phase follows from it).
        if (sent?.Phase is { Length: > 0 } && task is null)
        {
            problems.Add(new("ebilling.phase", PhaseWithoutTask, "A phase code needs a task code of that phase."));
        }

        // LEDES: "Activity Codes should not be used without Task Codes".
        if (activity is not null && task is null)
        {
            problems.Add(new("ebilling.activity", ActivityWithoutTask, "An activity code needs a task code."));
        }

        if (profile.RequiresTask && task is null)
        {
            problems.Add(new("ebilling.task", Required, "This Client's e-billing requires a task code."));
        }

        if (profile.RequiresActivity && activity is null)
        {
            problems.Add(new("ebilling.activity", Required, "This Client's e-billing requires an activity code."));
        }

        return new EbillingCodes(setKey, phase, task, activity);
    }

    private static string? Clean(string? code) => string.IsNullOrWhiteSpace(code) ? null : EbillingCode.Normalize(code);
}

/// <summary>The codes a User sends with a Time Entry (<c>ebilling: { phase?, task?, activity? }</c>).</summary>
public sealed record EbillingInput(string? Phase, string? Task, string? Activity)
{
    public static EbillingInput? Of(EbillingCodes? codes) => codes is null ? null : new(codes.Phase, codes.Task, codes.Activity);
}

/// <summary>Until Billing registers its Profiles, no Matter is e-billed (hosts without the Billing module).</summary>
internal sealed class NoEbillingProfiles : IEbillingProfiles
{
    public Task<EffectiveEbillingProfile> EffectiveForMatterAsync(Guid matterId, CancellationToken cancellationToken) =>
        Task.FromResult(EffectiveEbillingProfile.Disabled);
}
