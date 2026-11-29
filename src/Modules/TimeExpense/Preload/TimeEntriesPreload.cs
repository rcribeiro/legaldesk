using System.Globalization;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of Activity Types and Time Entries from LegalDesk 12 (docs/specs/time-entries.md, "Pre-load"). Runs after the
/// Professionals step. A firm has hundreds of thousands to millions of entries, so they are streamed and written in batches:
/// each batch is matched by legacy key, saved, its Data Issues synchronised and the change tracker cleared, so memory stays
/// flat. Reports carry codes and legacy IDs only, never narratives (ADR-0025).
/// </summary>
internal sealed class TimeEntriesPreload(TimeExpenseDbContext db, TimeExpenseClock clock, IDataIssues dataIssues, IMatterDirectory matters) : IPreloadStep
{
    /// <summary>Rows per batch: at most 1,000 legacy keys per lookup, as Oracle's IN lists allow.</summary>
    internal const int BatchSize = 1000;

    private const string Actor = "migration";
    private const string ActivityTypeSource = "ldesk.cad_tipoatividade";
    private const string TimeEntrySource = "ldesk.fat_timesheet";
    private const string ProfessionalSource = "ldesk.cad_profissional";

    public string Name => "time-expense.time-entries";

    /// <summary>After the Professionals step (order 200): every entry's Professionals must exist.</summary>
    public int Order => 300;

    /// <summary>Every LegalDesk 12 column this step reads (docs/specs/time-entries.md); the rest is archived only.</summary>
    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        .. Columns("CAD_TIPOATIVIDADE", "ID_TIPOATIVIDADE", "DESCRICAO", "ATIVO"),
        .. Columns("FAT_TIMESHEET", "ID_TIMESHEET", "ID_CASO", "DATA", "ID_PROFISSIONAL_TRAB", "ID_PROFISSIONAL_REV", "ID_TIPOATIVIDADE",
            "HORA_TRABALHADA", "DESCRICAO", "OBSERVACAO", "COBRAVEL", "SITUACAO", "REVISAO_FATURAMENTO", "ID_PREFATURA", "ID_REVISAO_FIXO"),
    ];

    /// <summary>
    /// The legacy tables of time entries and Activity Types, archived with every column (ADR-0030;
    /// docs/legacy/professionals-time-mapping.md): shared entries, rejection reasons and their catalogue, day pending items,
    /// values per payor, cut-off exceptions and one-off unblocks, timers, favourite Matters, Activity Type names per language
    /// and practice areas, and the SISJURI v11 counterparts. The cut-off log stays out (a log). Pre-bill links, hours balances
    /// and per-Matter activity exceptions belong to Billing.
    /// </summary>
    public IReadOnlyCollection<string> ArchivedTables { get; } =
    [
        "FAT_TIMESHEETVINCULADO", "FAT_TIMESHEET_FLUXO_APROV", "CAD_MOTIVO_REPROVACAO", "FAT_TIMESHEET_PENDENCIA", "FAT_TIMESHEET_PAGADOR",
        "FAT_EXCECAO_CORTE_TIMESHEET", "SIS_TSMONITOR_DESBLOQUEIO", "SIS_CRONOMETRO", "FAT_CASO_FAVORITO",
        "CAD_IDIOMA_ATIVIDADE", "CAD_AREA_ATIVIDADE",
        "RCR.TIME_SHEET", "RCR.ATIVIDADE",
    ];

    private static IEnumerable<string> Columns(string table, params string[] columns) => columns.Select(c => $"{table}.{c}");

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var s = context.Source.Schema;
        var activityTypes = await LoadActivityTypesAsync(context, s, ct);
        if (!context.DryRun)
        {
            await db.SaveChangesAsync(ct);
        }

        // Professionals are few (thousands) and migrated by the previous step: one map for the whole run.
        var professionals = await db.Professionals.AsNoTracking().Where(p => p.LegacySource == ProfessionalSource)
            .Select(p => new { p.LegacyId, p.Id }).ToDictionaryAsync(p => p.LegacyId!, p => p.Id, StringComparer.Ordinal, ct);
        db.ChangeTracker.Clear();

        var report = context.Report.For("time-entry");
        var legacyMinutes = 0m;
        var batch = new List<Row>(BatchSize);
        await foreach (var values in context.Source.QueryAsync($"""
            SELECT t.id_timesheet, t.id_caso, TO_CHAR(t.data, 'YYYY-MM-DD') AS dia, t.id_profissional_trab, t.id_profissional_rev,
                   t.id_tipoatividade, t.hora_trabalhada, t.descricao, t.observacao, t.cobravel, t.situacao, t.revisao_faturamento,
                   t.id_prefatura, t.id_revisao_fixo,
                   c.id_caso AS caso_legado, pt.id_profissional AS trab_legado, pr.id_profissional AS rev_legado
            FROM {s}.fat_timesheet t
            LEFT JOIN {s}.cad_caso c ON c.id_caso = t.id_caso
            LEFT JOIN {s}.cad_profissional pt ON pt.id_profissional = t.id_profissional_trab
            LEFT JOIN {s}.cad_profissional pr ON pr.id_profissional = t.id_profissional_rev
            ORDER BY t.id_timesheet
            """, ct))
        {
            var row = new Row(values);
            legacyMinutes += row.Decimal("HORA_TRABALHADA") ?? 0m;
            batch.Add(row);
            if (batch.Count == BatchSize)
            {
                await LoadBatchAsync(context, report, batch, professionals, activityTypes, ct);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            await LoadBatchAsync(context, report, batch, professionals, activityTypes, ct);
        }

        report.Totals["legacyMinutes"] = (long)Math.Ceiling(legacyMinutes);
        if (!context.DryRun)
        {
            await TotalsAsync(report, ct);
        }
    }

    private async Task<Dictionary<string, Guid>> LoadActivityTypesAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var report = context.Report.For("activity-type");
        var existing = await db.ActivityTypes.Where(t => t.LegacySource == ActivityTypeSource).ToDictionaryAsync(t => t.LegacyId!, ct);
        var result = new Dictionary<string, Guid>(StringComparer.Ordinal);
        await foreach (var values in context.Source.QueryAsync($"SELECT a.id_tipoatividade, a.descricao, a.ativo FROM {s}.cad_tipoatividade a ORDER BY a.id_tipoatividade", ct))
        {
            var row = new Row(values);
            report.CountRead();
            var legacyId = row.Text("ID_TIPOATIVIDADE")!;
            // DESCRICAO is NOT NULL VARCHAR2(100) in LegalDesk 12, as long as the name here.
            var data = new ActivityTypeData(row.Text("DESCRICAO") ?? legacyId[..Math.Min(legacyId.Length, ActivityType.NameMaxLength)], row.Text("ATIVO") != "N");
            if (existing.TryGetValue(legacyId, out var type))
            {
                type.Update(data, Actor, clock.Now);
                report.CountUpdated();
            }
            else
            {
                type = ActivityType.Create(data, Actor, clock.Now);
                type.SetLegacyKey(ActivityTypeSource, legacyId);
                db.ActivityTypes.Add(type);
                report.CountCreated();
            }

            result[legacyId] = type.Id;
        }

        return result;
    }

    private async Task LoadBatchAsync(
        PreloadContext context, EntityReport report, List<Row> rows, Dictionary<string, Guid> professionals, Dictionary<string, Guid> activityTypes, CancellationToken ct)
    {
        var keys = rows.Select(r => r.Text("ID_TIMESHEET")!).ToList();
        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, rows.Select(r => r.Text("ID_CASO")).OfType<string>().ToList(), ct);
        var existing = new Dictionary<string, TimeEntry>(StringComparer.Ordinal);
        if (!context.DryRun)
        {
            foreach (var chunk in keys.Chunk(500))
            {
                foreach (var entry in await db.TimeEntries.Where(e => e.LegacySource == TimeEntrySource && chunk.Contains(e.LegacyId!)).ToListAsync(ct))
                {
                    existing[entry.LegacyId!] = entry;
                }
            }
        }

        var issues = new List<DataIssueInput>();
        var migrated = new List<Guid>();
        foreach (var row in rows)
        {
            report.CountRead();
            var legacyId = row.Text("ID_TIMESHEET")!;

            // Every reference is NOT NULL with a foreign key in LegalDesk 12. A missing one means the referenced Matter or
            // Professional was refused by its own step (already a blocking problem) or a damaged copy: the row can't exist here
            // (ADR-0031 consequences), and a placeholder Matter or Professional would invent billing data. In a dry run nothing
            // was written by the earlier steps, so only a reference missing in the legacy database itself counts.
            var problem = Missing(context, row, matterIds, professionals, activityTypes);
            if (problem is not null)
            {
                report.Problem(problem, legacyId);
                continue;
            }

            if (row.Date("DIA") is not { } workedOn)
            {
                report.Problem("missing-date", legacyId); // DATA is NOT NULL: a damaged copy
                continue;
            }

            if (context.DryRun)
            {
                report.CountCreated();
                foreach (var code in Findings(row, out _, out _, out _))
                {
                    report.Issue(code.Code, legacyId);
                }

                continue;
            }

            var found = Findings(row, out var minutes, out var narrative, out var status);
            var worker = professionals[row.Text("ID_PROFISSIONAL_TRAB")!];
            var data = new TimeEntryData(worker, matterIds[row.Text("ID_CASO")!], activityTypes[row.Text("ID_TIPOATIVIDADE")!], workedOn, minutes, narrative,
                row.Text("OBSERVACAO"), row.Text("COBRAVEL") != "N");
            var billedAs = professionals[row.Text("ID_PROFISSIONAL_REV")!];
            var reviewed = row.Text("REVISAO_FATURAMENTO") == "S";
            var onPreBill = row.Text("ID_PREFATURA") is not null || row.Text("ID_REVISAO_FIXO") is not null;
            if (existing.TryGetValue(legacyId, out var entry))
            {
                if (!Same(entry, data, billedAs, status, reviewed, onPreBill))
                {
                    entry.ApplyLegacy(data, billedAs, status, reviewed, onPreBill, clock.Now);
                }

                report.CountUpdated();
            }
            else
            {
                entry = TimeEntry.FromLegacy(TimeEntrySource, legacyId, clock.Now);
                entry.ApplyLegacy(data, billedAs, status, reviewed, onPreBill, clock.Now);
                db.TimeEntries.Add(entry);
                report.CountCreated();
            }

            migrated.Add(entry.Id);
            foreach (var (code, value) in found)
            {
                report.Issue(code, legacyId);
                issues.Add(new DataIssueInput(TimeExpenseDataIssues.TimeEntry, entry.Id, code, legacyId, value));
            }
        }

        if (!context.DryRun)
        {
            await db.SaveChangesAsync(ct);
            // Data Issues for the Tenant (ADR-0028), per batch: issues no longer raised for these entries were fixed in the legacy.
            await dataIssues.SyncMigrationIssuesAsync(TimeExpenseDataIssues.TimeEntry, migrated, issues, ct);
            db.ChangeTracker.Clear();
        }

        context.Progress($"time-entry: {report.Read} read");
    }

    private static string? Missing(
        PreloadContext context, Row row, IReadOnlyDictionary<string, Guid> matterIds, Dictionary<string, Guid> professionals, Dictionary<string, Guid> activityTypes)
    {
        bool Known(string column, string legacyColumn, IReadOnlyDictionary<string, Guid> map) =>
            context.DryRun ? row.Text(legacyColumn) is not null : row.Text(column) is { } id && map.ContainsKey(id);

        if (!Known("ID_CASO", "CASO_LEGADO", matterIds))
        {
            return "matter-not-migrated";
        }

        if (!Known("ID_PROFISSIONAL_TRAB", "TRAB_LEGADO", professionals))
        {
            return "professional-not-migrated";
        }

        if (!Known("ID_PROFISSIONAL_REV", "REV_LEGADO", professionals))
        {
            return "billed-as-professional-not-migrated";
        }

        return row.Text("ID_TIPOATIVIDADE") is { } type && activityTypes.ContainsKey(type) ? null : "activity-type-not-migrated";
    }

    /// <summary>
    /// The values as this platform keeps them, and the Data Issues for the ones that had to be repaired. Legacy minutes are
    /// kept as they are (not rounded to the billing increment), only made whole and kept within one day.
    /// </summary>
    private static List<(string Code, string? Value)> Findings(Row row, out int minutes, out string narrative, out BillingStatus status)
    {
        var found = new List<(string Code, string? Value)>();
        var legacy = row.Decimal("HORA_TRABALHADA") ?? 0m;
        var text = legacy.ToString(CultureInfo.InvariantCulture);
        var whole = Math.Ceiling(legacy); // the legacy rounds time up, never down (RN-200)
        if (whole != legacy)
        {
            found.Add((TimeExpenseDataIssues.FractionalMinutes, text));
        }

        if (whole <= 0)
        {
            found.Add((TimeExpenseDataIssues.ZeroDuration, text));
            whole = 0;
        }
        else if (whole > TimeEntryRules.MinutesPerDay)
        {
            found.Add((TimeExpenseDataIssues.DurationOver24h, text));
            whole = TimeEntryRules.MinutesPerDay;
        }

        minutes = (int)whole;
        narrative = row.Text("DESCRICAO") ?? "";
        if (narrative.Length == 0)
        {
            found.Add((TimeExpenseDataIssues.NarrativeMissing, null));
        }
        else if (narrative.Length > TimeEntry.NarrativeMaxLength)
        {
            found.Add((TimeExpenseDataIssues.NarrativeTooLong, null)); // the text itself is the Tenant's; never copied into the issue
            narrative = narrative[..TimeEntry.NarrativeMaxLength];
        }

        switch (row.Text("SITUACAO"))
        {
            case "P":
                status = BillingStatus.Unbilled;
                break;
            case "F":
                status = BillingStatus.Billed;
                break;
            case "W":
                status = BillingStatus.WrittenOff;
                break;
            default:
                found.Add((TimeExpenseDataIssues.UnknownBillingStatus, row.Text("SITUACAO")));
                status = BillingStatus.Billed; // locked: never edit an entry whose billing state is unknown
                break;
        }

        return found;
    }

    private static bool Same(TimeEntry e, TimeEntryData d, Guid billedAs, BillingStatus status, bool reviewed, bool onPreBill) =>
        e.ProfessionalId == d.ProfessionalId && e.MatterId == d.MatterId && e.ActivityTypeId == d.ActivityTypeId && e.WorkedOn == d.WorkedOn
        && e.Minutes == d.Minutes && e.Narrative == (string.IsNullOrWhiteSpace(d.Narrative) ? null : d.Narrative.Trim()) && e.Note == (string.IsNullOrWhiteSpace(d.Note) ? null : d.Note.Trim())
        && e.Billable == d.Billable && e.BilledAsProfessionalId == billedAs && e.BillingStatus == status && e.Reviewed == reviewed && e.OnPreBill == onPreBill;

    /// <summary>Reconciliation totals in the new database, counted there (never by loading the entries).</summary>
    private async Task TotalsAsync(EntityReport report, CancellationToken ct)
    {
        var migrated = db.TimeEntries.Where(e => e.LegacySource == TimeEntrySource);
        foreach (var g in await migrated.GroupBy(e => e.BillingStatus).Select(g => new { g.Key, Count = g.LongCount(), Minutes = g.Sum(e => (long)e.Minutes) }).ToListAsync(ct))
        {
            report.Totals[$"status:{g.Key}"] = g.Count;
            report.Totals[$"minutes:{g.Key}"] = g.Minutes;
        }

        report.Totals["minutes"] = await migrated.SumAsync(e => (long)e.Minutes, ct);
    }

    /// <summary>A legacy row with typed accessors; blank strings read as null.</summary>
    private sealed record Row(IReadOnlyDictionary<string, object?> Values)
    {
        public string? Text(string column) =>
            Values.GetValueOrDefault(column) is { } v and not DBNull && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } s ? s : null;

        public decimal? Decimal(string column) =>
            Values.GetValueOrDefault(column) is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;

        public DateOnly? Date(string column) =>
            Text(column) is { } s && DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }
}
