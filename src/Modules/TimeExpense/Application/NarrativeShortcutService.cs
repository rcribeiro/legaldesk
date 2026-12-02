using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Narrative Shortcuts (glossary; docs/specs/timesheet-productivity.md §3.8): a Tenant Admin list (<c>configuration.manage</c>),
/// read by every User (the Narrative field expands them). An abbreviation is one word, unique among the active shortcuts
/// ignoring case and accents (LegalDesk 12 allowed one active and one inactive row per term, UNIQUE (TERMO, ATIVO)). No delete.
/// </summary>
internal sealed class NarrativeShortcutService(TimeExpenseDbContext db, TimeExpenseClock clock, LegalDesk.Platform.DataIssues.Contracts.IDataIssues dataIssues)
{
    /// <summary>A firm keeps hundreds at most; the Narrative field reads every active one once per page.</summary>
    public const int MaxActive = 2000;

    /// <summary>Rows per page of the admin list (keyset, never OFFSET; ADR-0048).</summary>
    public const int PageSize = 50;

    /// <summary>
    /// The fields the admin list may be filtered by (docs/ux/list-parity.md). It is sorted by the abbreviation only (either way), the
    /// order its keyset pages by; the full text is a long text (filtered, not sorted).
    /// </summary>
    public static readonly ListFields<NarrativeShortcut> Fields = new ListFields<NarrativeShortcut>()
        .Text("abbreviation", s => s.Abbreviation, key: s => s.AbbreviationKey)
        .LongText("expansion", s => s.Expansion)
        .Boolean("active", s => s.Active, sortable: false)
        .ThenBy(s => s.Id)
        .SortByDefault("abbreviation");

    /// <summary>Every active shortcut, for the Narrative field (at most <see cref="MaxActive"/>).</summary>
    public async Task<IReadOnlyList<NarrativeShortcut>> ActiveAsync(CancellationToken ct) =>
        await db.NarrativeShortcuts.AsNoTracking().Where(s => s.Active).OrderBy(s => s.AbbreviationKey).ThenBy(s => s.Id).Take(MaxActive).ToListAsync(ct);

    /// <summary>
    /// A page of the admin list, filtered, ordered by the abbreviation and then the id, after <paramref name="after"/> (the last row's
    /// key and id); the total is counted for the first page only.
    /// </summary>
    public async Task<NarrativeShortcutPage> ListAsync(ListCriteria<NarrativeShortcut> criteria, string? after, CancellationToken ct)
    {
        var filtered = criteria.Filter(db.NarrativeShortcuts.AsNoTracking());
        var descending = criteria.Sort.FirstOrDefault()?.Descending == true;
        var query = filtered;
        if (Cursor(after) is { } c)
        {
            query = descending
                ? query.Where(s => string.Compare(s.AbbreviationKey, c.Key) < 0 || (s.AbbreviationKey == c.Key && s.Id.CompareTo(c.Id) < 0))
                : query.Where(s => string.Compare(s.AbbreviationKey, c.Key) > 0 || (s.AbbreviationKey == c.Key && s.Id.CompareTo(c.Id) > 0));
        }

        var ordered = descending ? query.OrderByDescending(s => s.AbbreviationKey).ThenByDescending(s => s.Id) : query.OrderBy(s => s.AbbreviationKey).ThenBy(s => s.Id);
        var rows = await ordered.Take(PageSize + 1).ToListAsync(ct);
        var total = after is null ? await filtered.CountAsync(ct) : (int?)null;
        var next = rows.Count > PageSize ? $"{rows[PageSize - 1].Id:N}.{rows[PageSize - 1].AbbreviationKey}" : null;
        return new NarrativeShortcutPage(rows.Take(PageSize).ToList(), total, next);
    }

    /// <summary>The admin list as a CSV (ADR-0048), filtered and ordered as the screen shows it, streamed.</summary>
    public async Task<ListExport> ExportAsync(ListCriteria<NarrativeShortcut> criteria, CancellationToken ct)
    {
        var filtered = criteria.Filter(db.NarrativeShortcuts.AsNoTracking());
        var descending = criteria.Sort.FirstOrDefault()?.Descending == true;
        var ordered = descending ? filtered.OrderByDescending(s => s.AbbreviationKey).ThenByDescending(s => s.Id) : filtered.OrderBy(s => s.AbbreviationKey).ThenBy(s => s.Id);
        return ListExport.Of(await filtered.CountAsync(ct), () => ordered.AsAsyncEnumerable(), [
            ("abbreviation", s => s.Abbreviation), ("expansion", s => s.Expansion), ("active", s => s.Active), ("updated_at", s => s.UpdatedAt)]);
    }

    private static (Guid Id, string Key)? Cursor(string? after)
    {
        var dot = after?.IndexOf('.') ?? -1;
        return dot > 0 && Guid.TryParseExact(after![..dot], "N", out var id) ? (id, after[(dot + 1)..]) : null;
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
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (shortcut.ActiveKey is not null)
        {
            return Duplicate(); // the same abbreviation saved at the same moment (the unique key on active ones)
        }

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
        catch (DbUpdateException) when (shortcut.ActiveKey is not null)
        {
            return Duplicate();
        }

        if (shortcut.LegacyId is not null)
        {
            // A valid save settles the migration's issues about the term (its duplicate or its characters, fixed or seen).
            await dataIssues.ResolveAsync(TimeExpenseDataIssues.NarrativeShortcut, shortcut.Id, null, actor.Login, ct);
        }

        return Outcome<NarrativeShortcut>.Ok(shortcut);
    }

    private static Outcome<NarrativeShortcut> Duplicate() =>
        Outcome<NarrativeShortcut>.Invalid("abbreviation", "duplicate-abbreviation", "Another active shortcut already has this abbreviation.");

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
        else if (!NarrativeShortcut.Expandable(abbreviation))
        {
            // The Narrative field expands a word of these characters only: any other abbreviation could never be typed into one.
            problems.Add(new("abbreviation", "abbreviation-characters", "Use letters, digits, dots, dashes or underscores."));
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

/// <summary>A page of the admin list: its rows, the total (first page only) and the cursor of the next page.</summary>
public sealed record NarrativeShortcutPage(IReadOnlyList<NarrativeShortcut> Items, int? Total, string? Next);
