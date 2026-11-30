using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// The rules of the Professional and Reference List fields of Clients and Matters (docs/specs/pilot-fields.md §2), checked only
/// for values that are new or changed: a value saved before (or migrated) stays valid when its Professional leaves or stops
/// being a partner, or its entry is deactivated (ADR-0028).
/// </summary>
internal sealed class RecordReferences(LegalDbContext db, IProfessionalDirectory professionals, LegalClock clock)
{
    /// <summary>A Professional field: its API path, the value sent, the value saved, and whether it needs a partner or reviewer.</summary>
    public sealed record ProfessionalField(string Path, Guid? Value, Guid? Saved, bool Responsible);

    /// <summary>A Reference List field: its API path, list, the value sent and the value saved.</summary>
    public sealed record EntryField(string Path, ReferenceList List, Guid? Value, Guid? Saved);

    public async Task<List<FieldProblem>> CheckAsync(IReadOnlyList<ProfessionalField> people, IReadOnlyList<EntryField> entries, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var changed = people.Where(p => p.Value is { } v && v != p.Saved).ToList();
        if (changed.Count > 0)
        {
            var found = await professionals.GetAsync(changed.Select(p => p.Value!.Value).ToList(), clock.Today, ct);
            foreach (var field in changed)
            {
                if (!found.TryGetValue(field.Value!.Value, out var professional))
                {
                    problems.Add(new(field.Path, "not-found", "This Professional does not exist."));
                }
                else if (!professional.Active)
                {
                    // The Responsible Partner gets its own message: it is the one Users choose most, and it drives billing.
                    problems.Add(new(field.Path, field.Path == "responsiblePartnerId" ? "responsible-partner-inactive" : "professional-left",
                        $"{professional.Initials} does not work for the firm today; choose an active Professional."));
                }
                else if (field.Responsible && !professional.CanBeResponsible)
                {
                    problems.Add(new(field.Path, "professional-not-partner", $"{professional.Initials} is neither a partner this month nor a reviewer."));
                }
            }
        }

        foreach (var field in entries.Where(e => e.Value is { } v && v != e.Saved))
        {
            var entry = (await ReferenceListDirectory.Entries(db, field.List).Where(e => e.Id == field.Value).Select(e => new { e.Active }).ToListAsync(ct))
                .SingleOrDefault();
            if (entry is null)
            {
                problems.Add(new(field.Path, "not-found", "This entry does not exist."));
            }
            else if (!entry.Active)
            {
                problems.Add(new(field.Path, "entry-inactive", "This entry is inactive; choose an active one."));
            }
        }

        return problems;
    }

    /// <summary>A Matter's sub-area needs its Practice Area, and must belong to it.</summary>
    public async Task<FieldProblem?> CheckSubareaAsync(Guid? areaId, Guid? subareaId, CancellationToken ct)
    {
        if (subareaId is not { } sub)
        {
            return null;
        }

        if (areaId is null)
        {
            return new("practiceSubareaId", "subarea-without-area", "Choose the Practice Area before its sub-area.");
        }

        var owner = await db.PracticeSubareas.AsNoTracking().Where(s => s.Id == sub).Select(s => (Guid?)s.PracticeAreaId).FirstOrDefaultAsync(ct);
        return owner is { } o && o != areaId
            ? new("practiceSubareaId", "subarea-of-other-area", "This sub-area belongs to another Practice Area.")
            : null;
    }
}
