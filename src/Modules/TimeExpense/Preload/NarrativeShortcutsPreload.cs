using System.Globalization;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of LegalDesk 12's term list, <c>CAD_TERMOS_SUBSTITUICAO</c> (<c>TERMO</c>, <c>SUBSTITUICAO</c>, <c>ATIVO</c>;
/// DDL:4868-4911), into Narrative Shortcuts (docs/specs/timesheet-productivity.md §6), matched by legacy key so it can run again.
/// Every row is kept: LegalDesk 12 allows one active and one inactive row per term, and both come over as they are. Two active
/// terms that differ only in case or accents ("PI", "pi") can't both be active here: the first (by legacy key) stays active, the
/// other comes over inactive with the Data Issue <c>narrative-shortcut-duplicate-active</c>. A term the Narrative field can't
/// expand (a space or another character inside it) comes over as it is with <c>narrative-shortcut-unexpandable</c>.
/// </summary>
internal sealed class NarrativeShortcutsPreload(TimeExpenseDbContext db, TimeExpenseClock clock, IDataIssues issues) : IPreloadStep
{
    private const string Source = "ldesk.cad_termos_substituicao";
    private const string Actor = "migration";

    public string Name => "time-expense.narrative-shortcuts";

    public int Order => 330;

    public IReadOnlyCollection<string> ArchivedTables { get; } = ["CAD_TERMOS_SUBSTITUICAO"];

    public IReadOnlyCollection<string> MappedColumns { get; } =
        ["CAD_TERMOS_SUBSTITUICAO.ID_TERMO_SUBSTITUICAO", "CAD_TERMOS_SUBSTITUICAO.TERMO", "CAD_TERMOS_SUBSTITUICAO.SUBSTITUICAO", "CAD_TERMOS_SUBSTITUICAO.ATIVO"];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } = [];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For(Entity);
        var rows = new List<(string Id, string Term, string Text, bool Active)>();
        await foreach (var values in context.Source.QueryAsync(
            $"SELECT t.id_termo_substituicao, t.termo, t.substituicao, t.ativo FROM {context.Source.Schema}.cad_termos_substituicao t ORDER BY t.id_termo_substituicao", ct))
        {
            report.CountRead();
            rows.Add((Text(values, "ID_TERMO_SUBSTITUICAO")!, Text(values, "TERMO") ?? "", Text(values, "SUBSTITUICAO") ?? "", Text(values, "ATIVO") != "N"));
        }

        if (context.DryRun || rows.Count == 0)
        {
            return;
        }

        // A firm keeps hundreds at most: read and written in one pass.
        var existing = await db.NarrativeShortcuts.Where(s => s.LegacySource == Source).ToDictionaryAsync(s => s.LegacyId!, StringComparer.Ordinal, ct);
        // The active keys taken by shortcuts made here (not this source's rows), and those this run makes active.
        var taken = (await db.NarrativeShortcuts.AsNoTracking().Where(s => s.ActiveKey != null && s.LegacySource != Source).Select(s => s.ActiveKey!).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        var raised = new List<DataIssueInput>();
        var records = new List<Guid>();
        foreach (var row in rows)
        {
            if (row.Term.Length == 0 || row.Text.Length == 0)
            {
                report.Problem("narrative-shortcut-empty", row.Id); // both are NOT NULL in LegalDesk 12: a damaged copy
                continue;
            }

            var active = row.Active && taken.Add(NarrativeShortcut.KeyOf(row.Term));
            if (existing.TryGetValue(row.Id, out var shortcut))
            {
                shortcut.Update(row.Term, row.Text, active, Actor, clock.Now);
                report.CountUpdated();
            }
            else
            {
                shortcut = NarrativeShortcut.Create(row.Term, row.Text, active, Actor, clock.Now);
                shortcut.SetLegacyKey(Source, row.Id);
                db.NarrativeShortcuts.Add(shortcut);
                report.CountCreated();
            }

            records.Add(shortcut.Id);
            if (row.Active && !active)
            {
                raised.Add(new DataIssueInput(Entity, shortcut.Id, TimeExpenseDataIssues.ShortcutDuplicateActive, row.Id, row.Term));
            }

            if (!NarrativeShortcut.Expandable(row.Term.Trim()))
            {
                raised.Add(new DataIssueInput(Entity, shortcut.Id, TimeExpenseDataIssues.ShortcutUnexpandable, row.Id, row.Term));
            }
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        foreach (var issue in raised)
        {
            report.Issue(issue.Code, issue.LegacyId ?? "");
        }

        await issues.SyncMigrationIssuesAsync(Entity, records, raised, ct);
    }

    private const string Entity = TimeExpenseDataIssues.NarrativeShortcut;

    private static string? Text(IReadOnlyDictionary<string, object?> values, string column) =>
        values.GetValueOrDefault(column) is { } v and not DBNull && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } s ? s : null;
}
