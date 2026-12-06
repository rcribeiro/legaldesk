using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A Billing Arrangement's Pre-bill Reviewers (ADR-0060 §2.3, §4; billing-arrangements.md §1.4): read with who may review today, and
/// replaced whole, in the order sent, under the arrangement's version. Each must be an active Professional with a User who may review
/// Pre-bills (<c>reviewer-not-permitted</c>); at most <see cref="ArrangementPrebillReviewer.Limit"/> (<c>too-many-reviewers</c>), each
/// once (<c>duplicate-reviewer</c>). A save that changes the list touches the arrangement (its version goes up) and adds a history row.
/// Three queries to read (arrangement, rows, Professionals) plus one read of who may review; a save adds one write.
/// </summary>
internal sealed class ArrangementPrebillReviewers(BillingDbContext db, IProfessionalDirectory professionals, PrebillReviewerRights rights, BillingClock clock)
{
    public async Task<ArrangementReviewersView?> GetAsync(Guid arrangementId, CancellationToken ct)
    {
        var version = await db.Arrangements.AsNoTracking().Where(a => a.Id == arrangementId).Select(a => (int?)a.Version).FirstOrDefaultAsync(ct);
        return version is null ? null : await ViewAsync(arrangementId, version.Value, ct);
    }

    public async Task<Outcome<ArrangementReviewersView>> SetAsync(Guid arrangementId, int version, IReadOnlyList<Guid> professionalIds, Actor actor, CancellationToken ct)
    {
        var arrangement = await db.Arrangements.FirstOrDefaultAsync(a => a.Id == arrangementId, ct);
        if (arrangement is null)
        {
            return Outcome<ArrangementReviewersView>.Missing();
        }

        if (arrangement.Version != version)
        {
            return Outcome<ArrangementReviewersView>.Conflict();
        }

        var problems = new List<FieldProblem>();
        if (professionalIds.Count > ArrangementPrebillReviewer.Limit)
        {
            problems.Add(new("reviewers", "too-many-reviewers", $"At most {ArrangementPrebillReviewer.Limit} pre-bill reviewers."));
        }

        var people = await professionals.GetAsync(professionalIds.Distinct().ToList(), clock.Today, ct);
        var mayReview = await rights.WhoMayReviewAsync(people.Values.Where(p => p.Active && p.Login is not null), ct);
        for (var i = 0; i < professionalIds.Count; i++)
        {
            var id = professionalIds[i];
            if (professionalIds.Take(i).Contains(id))
            {
                problems.Add(new($"reviewers[{i}]", "duplicate-reviewer", "This professional is already on the list."));
            }
            else if (!people.ContainsKey(id))
            {
                problems.Add(new($"reviewers[{i}]", "not-found", "This professional doesn't exist."));
            }
            else if (!mayReview.Contains(id))
            {
                problems.Add(new($"reviewers[{i}]", PrebillReviewerRights.NotPermitted,
                    "Choose an active professional whose user may review pre-bills (Review my matters on pre-bills or Review any pre-bill)."));
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<ArrangementReviewersView>.Invalid(problems);
        }

        var rows = await db.ArrangementPrebillReviewers.Where(r => r.ArrangementId == arrangementId).ToListAsync(ct);
        var before = rows.OrderBy(r => r.Position).ThenBy(r => r.ProfessionalId).Select(r => r.ProfessionalId).ToList();
        if (before.SequenceEqual(professionalIds))
        {
            return Outcome<ArrangementReviewersView>.Ok(await ViewAsync(arrangementId, arrangement.Version, ct));
        }

        db.ArrangementPrebillReviewers.RemoveRange(rows.Where(r => !professionalIds.Contains(r.ProfessionalId)));
        for (var i = 0; i < professionalIds.Count; i++)
        {
            if (rows.Find(r => r.ProfessionalId == professionalIds[i]) is { } kept)
            {
                kept.MoveTo(i);
            }
            else
            {
                db.ArrangementPrebillReviewers.Add(ArrangementPrebillReviewer.Of(arrangementId, professionalIds[i], i, actor.Login, clock.Now));
            }
        }

        var names = await professionals.GetAsync(before.Concat(professionalIds).Distinct().ToList(), clock.Today, ct);
        string Initials(IEnumerable<Guid> ids) => string.Join(", ", ids.Select(id => names.GetValueOrDefault(id)?.Initials ?? "?"));
        arrangement.Touch(actor.Login, clock.Now);
        db.Entry(arrangement).State = EntityState.Modified; // the version goes up even within the same clock tick
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangementId, ArrangementChangeKind.Updated, null,
            HistoryDetail.Serialize([HistoryDetail.Field("prebillReviewers", Initials(before), Initials(professionalIds))], BillingArrangement.TextMaxLength),
            actor.Login, clock.Now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Outcome<ArrangementReviewersView>.Conflict(); // a concurrent save of the same arrangement
        }

        db.ChangeTracker.Clear();
        return Outcome<ArrangementReviewersView>.Ok(await ViewAsync(arrangementId, arrangement.Version, ct));
    }

    private async Task<ArrangementReviewersView> ViewAsync(Guid arrangementId, int version, CancellationToken ct)
    {
        var ids = await db.ArrangementPrebillReviewers.AsNoTracking().Where(r => r.ArrangementId == arrangementId)
            .OrderBy(r => r.Position).ThenBy(r => r.ProfessionalId).Select(r => r.ProfessionalId).ToListAsync(ct);
        if (ids.Count == 0)
        {
            return new(version, []);
        }

        var people = await professionals.GetAsync(ids, clock.Today, ct);
        var mayReview = await rights.WhoMayReviewAsync(people.Values.Where(p => p.Active && p.Login is not null), ct);
        return new(version, ids.Select(id => people.GetValueOrDefault(id) is { } p
            ? new ArrangementReviewerView(id, p.Initials, p.Name, mayReview.Contains(id))
            : new ArrangementReviewerView(id, "?", "", false)).ToList());
    }
}

/// <summary>An arrangement's Pre-bill Reviewers in order; <c>MayReview</c> false marks one who lost the Permission or left (ADR-0060 §5).</summary>
public sealed record ArrangementReviewersView(int Version, IReadOnlyList<ArrangementReviewerView> Reviewers);

public sealed record ArrangementReviewerView(Guid ProfessionalId, string Initials, string Name, bool MayReview);
