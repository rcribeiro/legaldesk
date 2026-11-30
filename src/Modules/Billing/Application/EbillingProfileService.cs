using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// Clients' E-billing Profiles (ADR-0037 §2; docs/specs/ebilling.md). Any User reads them; changing one needs
/// <c>ebilling.manage</c>. Changing a Profile never rewrites recorded entries: they keep the codes they were saved with.
/// </summary>
internal sealed class EbillingProfileService(BillingDbContext db, IClientDirectory clients, IEbillingCodeSets codeSets, BillingClock clock)
{
    public async Task<EbillingProfileView?> GetAsync(Guid clientId, CancellationToken ct)
    {
        if ((await clients.GetAsync([clientId], ct)).Count == 0)
        {
            return null;
        }

        var profile = await db.EbillingProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.ClientId == clientId, ct);
        return await ViewAsync(clientId, profile, ct);
    }

    /// <summary>
    /// Creates or changes the Client's Profile. <paramref name="version"/> is the one read (0 while the Client has none). When
    /// enabled, the Code Set and the LEDES Format are required, and a newly chosen set must be active.
    /// </summary>
    public async Task<Outcome<EbillingProfileView>> SaveAsync(Guid clientId, int version, EbillingProfileInput input, Actor actor, CancellationToken ct)
    {
        if ((await clients.GetAsync([clientId], ct)).Count == 0)
        {
            return Outcome<EbillingProfileView>.Missing();
        }

        var profile = await db.EbillingProfiles.FirstOrDefaultAsync(p => p.ClientId == clientId, ct);
        if ((profile?.Version ?? 0) != version)
        {
            return Outcome<EbillingProfileView>.Conflict();
        }

        var problems = new List<FieldProblem>();
        var enabled = input.Enabled ?? false;
        if (input.CodeSetId is { } setId)
        {
            var set = (await codeSets.GetAsync([setId], ct)).GetValueOrDefault(setId);
            if (set is null)
            {
                problems.Add(new("codeSetId", "code-set-not-found", "This Code Set doesn't exist."));
            }
            else if (!set.Active && profile?.CodeSetId != setId)
            {
                problems.Add(new("codeSetId", "code-set-inactive", "This Code Set is inactive and can't be chosen."));
            }
        }
        else if (enabled)
        {
            problems.Add(new("codeSetId", "required", "Choose the Code Set the Client's codes come from."));
        }

        if (enabled && input.Format is null)
        {
            problems.Add(new("format", "required", "Choose the LEDES format the Client receives."));
        }

        if (problems.Count > 0)
        {
            return Outcome<EbillingProfileView>.Invalid(problems);
        }

        var data = new EbillingProfileData(enabled, input.CodeSetId, input.RequiresTask ?? true, input.RequiresActivity ?? true, input.RequiresExpense ?? true, input.Format);
        if (profile is null)
        {
            profile = EbillingProfile.Create(clientId, data, actor.Login, clock.Now);
            db.EbillingProfiles.Add(profile);
        }
        else
        {
            profile.Update(data, actor.Login, clock.Now);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<EbillingProfileView>.Conflict(); // another User changed it since it was read
        }
        catch (DbUpdateException) when (version == 0)
        {
            return Outcome<EbillingProfileView>.Conflict(); // another User created it at the same time
        }

        return Outcome<EbillingProfileView>.Ok((await ViewAsync(clientId, profile, ct))!);
    }

    private async Task<EbillingProfileView> ViewAsync(Guid clientId, EbillingProfile? profile, CancellationToken ct)
    {
        if (profile is null)
        {
            // No Profile yet: off, with the Spec's defaults for when it is switched on.
            return new EbillingProfileView(clientId, 0, false, null, true, true, true, null);
        }

        var set = profile.CodeSetId is { } id ? (await codeSets.GetAsync([id], ct)).GetValueOrDefault(id) : null;
        return new EbillingProfileView(clientId, profile.Version, profile.Enabled, set, profile.RequiresTask, profile.RequiresActivity, profile.RequiresExpense, profile.Format);
    }
}

/// <summary>The effective Profile of a Matter: until Billing Arrangements override it (row 3b), its Client's.</summary>
internal sealed class EbillingProfiles(BillingDbContext db, IMatterDirectory matters) : IEbillingProfiles
{
    public async Task<EffectiveEbillingProfile> EffectiveForMatterAsync(Guid matterId, CancellationToken cancellationToken)
    {
        if ((await matters.GetAsync([matterId], cancellationToken)).GetValueOrDefault(matterId) is not { } matter)
        {
            return EffectiveEbillingProfile.Disabled;
        }

        var profile = await db.EbillingProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.ClientId == matter.ClientId, cancellationToken);
        return profile is { Enabled: true, CodeSetId: { } setId }
            ? new EffectiveEbillingProfile(true, setId, profile.RequiresTask, profile.RequiresActivity, profile.RequiresExpense)
            : EffectiveEbillingProfile.Disabled;
    }
}

public sealed record EbillingProfileInput(bool? Enabled, Guid? CodeSetId, bool? RequiresTask, bool? RequiresActivity, bool? RequiresExpense, LedesFormat? Format);

public sealed record EbillingProfileView(
    Guid ClientId, int Version, bool Enabled, CodeSetRef? CodeSet, bool RequiresTask, bool RequiresActivity, bool RequiresExpense, LedesFormat? Format);
