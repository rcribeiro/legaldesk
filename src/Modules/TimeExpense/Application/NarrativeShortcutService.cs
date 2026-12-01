using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Narrative Shortcuts (glossary; docs/specs/timesheet-productivity.md §3.8): a Tenant Admin list (<c>configuration.manage</c>),
/// read by every User (the Narrative field expands them). An abbreviation is one word, unique among the active shortcuts
/// ignoring case and accents (LegalDesk 12 allowed one active and one inactive row per term, UNIQUE (TERMO, ATIVO)). No delete.
/// </summary>
internal sealed class NarrativeShortcutService(TimeExpenseDbContext db, TimeExpenseClock clock)
{
    /// <summary>A firm keeps hundreds at most; the Narrative field reads every active one once per page.</summary>
    public const int MaxListed = 2000;

    public async Task<IReadOnlyList<NarrativeShortcut>> ListAsync(bool? active, CancellationToken ct)
    {
        var query = db.NarrativeShortcuts.AsNoTracking();
        if (active is { } a)
        {
            query = query.Where(s => s.Active == a);
        }

        return await query.OrderBy(s => s.AbbreviationKey).ThenBy(s => s.Id).Take(MaxListed).ToListAsync(ct);
    }

    public Task<NarrativeShortcut?> GetAsync(Guid id, CancellationToken ct) => db.NarrativeShortcuts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<Outcome<NarrativeShortcut>> CreateAsync(NarrativeShortcutInput input, Actor actor, CancellationToken ct)
    {
        var problems = await ValidateAsync(input, null, ct);
        if (problems.Count > 0)
        {
            return Outcome<NarrativeShortcut>.Invalid(problems);
        }

        var shortcut = NarrativeShortcut.Create(input.Abbreviation!, input.Expansion!, input.Active ?? true, actor.Login, clock.Now);
        db.NarrativeShortcuts.Add(shortcut);
        await db.SaveChangesAsync(ct);
        return Outcome<NarrativeShortcut>.Ok(shortcut);
    }

    public async Task<Outcome<NarrativeShortcut>> UpdateAsync(Guid id, int version, NarrativeShortcutInput input, Actor actor, CancellationToken ct)
    {
        var shortcut = await db.NarrativeShortcuts.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (shortcut is null)
        {
            return Outcome<NarrativeShortcut>.Missing();
        }

        if (shortcut.Version != version)
        {
            return Outcome<NarrativeShortcut>.Conflict();
        }

        var problems = await ValidateAsync(input, shortcut, ct);
        if (problems.Count > 0)
        {
            return Outcome<NarrativeShortcut>.Invalid(problems);
        }

        shortcut.Update(input.Abbreviation!, input.Expansion!, input.Active ?? shortcut.Active, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<NarrativeShortcut>.Conflict();
        }

        return Outcome<NarrativeShortcut>.Ok(shortcut);
    }

    private async Task<List<FieldProblem>> ValidateAsync(NarrativeShortcutInput input, NarrativeShortcut? current, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var abbreviation = input.Abbreviation?.Trim() ?? "";
        var expansion = input.Expansion?.Trim() ?? "";
        if (abbreviation.Length == 0)
        {
            problems.Add(new("abbreviation", "required", "The abbreviation is required."));
        }
        else if (abbreviation.Length > NarrativeShortcut.AbbreviationMaxLength)
        {
            problems.Add(new("abbreviation", "too-long", $"At most {NarrativeShortcut.AbbreviationMaxLength} characters."));
        }
        else if (abbreviation.Any(char.IsWhiteSpace))
        {
            problems.Add(new("abbreviation", "abbreviation-one-word", "An abbreviation is one word, without spaces."));
        }
        else if (input.Active ?? current?.Active ?? true)
        {
            var key = NarrativeShortcut.KeyOf(abbreviation);
            var exceptId = current?.Id ?? Guid.Empty;
            if (await db.NarrativeShortcuts.AnyAsync(s => s.Id != exceptId && s.Active && s.AbbreviationKey == key, ct))
            {
                problems.Add(new("abbreviation", "duplicate-abbreviation", "Another active shortcut already has this abbreviation."));
            }
        }

        if (expansion.Length == 0)
        {
            problems.Add(new("expansion", "required", "The full text is required."));
        }
        else if (expansion.Length > NarrativeShortcut.ExpansionMaxLength)
        {
            problems.Add(new("expansion", "too-long", $"At most {NarrativeShortcut.ExpansionMaxLength} characters."));
        }

        return problems;
    }
}

public sealed record NarrativeShortcutInput(string? Abbreviation, string? Expansion, bool? Active);
