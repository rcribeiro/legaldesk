using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of LegalDesk 12 vacation requests that were approved but whose entries its worker hadn't created yet
/// (<c>CAD_AGENDAMENTO_FERIAS</c> with <c>SITUACAO = 'F'</c> and <c>TIMESHEET_FINALIZADO = 'N'</c>; LDWorker
/// LancamentoTimesheetFerias.cs:93-131), and those still in approval (<c>SITUACAO = 'EA'</c>: their entries are Pending, so the
/// entries' Time Approval decides them; Data Issue <c>vacation-was-pending-approval</c>): each becomes a Scheduled Vacation and its remaining entries are created through
/// <see cref="ScheduledVacationService"/>, under every rule of a new entry, so an approved vacation never vanishes at the Cutover
/// (docs/specs/timesheet-productivity.md §6; owner, 2026-12-01). Matched by legacy key, so a rerun creates nothing twice. The
/// request's template (<c>TIMESHEET_MODEL</c>) gives the Matter, Activity Type, time per day and narrative; what it lacks comes
/// from the Tenant Settings. A day that can't be created is a Data Issue on the vacation, with the reason; a vacation that can't
/// be scheduled at all (no Vacation Matter or Activity Type in the settings) blocks the Cutover until they are set. Finished
/// requests are already Time Entries (TimeEntriesPreload); rejected and canceled ones stay archived.
/// </summary>
internal sealed class ScheduledVacationsPreload(
    TimeExpenseDbContext db, ScheduledVacationService vacations, IMatterDirectory matters, IDataIssues issues, IBusinessDays businessDays) : IPreloadStep
{
    private const string Source = "ldesk.cad_agendamento_ferias";
    private const string ProfessionalSource = "ldesk.cad_profissional";
    private const string ActivityTypeSource = "ldesk.cad_tipoatividade";
    public const string Entity = "scheduled-vacation";
    public const string DayNotCreated = "vacation-day-not-created";
    public const string TemplateUnmapped = "vacation-template-unmapped";
    public const string WasPendingApproval = "vacation-was-pending-approval";
    public const string TemplateMatterNotInternal = "vacation-template-matter-not-internal";
    public const string RequestOverlapped = "vacation-request-overlapped";

    /// <summary>The Pre-load records for the Professional, past closed periods and closed Matters, as LegalDesk 12's worker did.</summary>
    private static readonly Actor Migration = new("migration", [],
        new HashSet<string>(StringComparer.Ordinal) { Permissions.TimeEntriesRecordForOthers, Permissions.TimeEntriesClosedPeriod, Permissions.TimeEntriesClosedMatter });

    public string Name => "time-expense.scheduled-vacations";

    /// <summary>After the time entries (300), timers (320) and the settings (210).</summary>
    public int Order => 350;

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        "CAD_AGENDAMENTO_FERIAS.ID_AGENDAMENTO_FERIAS", "CAD_AGENDAMENTO_FERIAS.ID_PROFISSIONAL", "CAD_AGENDAMENTO_FERIAS.SITUACAO",
        "CAD_AGENDAMENTO_FERIAS.PERIODO_INICIAL", "CAD_AGENDAMENTO_FERIAS.PERIODO_FINAL", "CAD_AGENDAMENTO_FERIAS.TIMESHEET_MODEL",
        "CAD_AGENDAMENTO_FERIAS.TIMESHEET_FINALIZADO",
    ];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } = [];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For(Entity);
        var rows = new List<Row>();
        // The days as the firm saw them: in the Tenant's time zone (the business-day calendar holds it), not the server's.
        var zone = (await businessDays.GetAsync(ct)).TimeZone.Id;
        await foreach (var values in context.Source.QueryAsync(
            "SELECT a.id_agendamento_ferias, a.id_profissional, " +
            $"TO_CHAR(a.periodo_inicial AT TIME ZONE '{zone}', 'YYYY-MM-DD') AS inicio, " +
            $"TO_CHAR(a.periodo_final AT TIME ZONE '{zone}', 'YYYY-MM-DD') AS fim, a.timesheet_model, a.situacao " +
            $"FROM {context.Source.Schema}.cad_agendamento_ferias a " +
            "WHERE (a.situacao = 'F' AND NVL(a.timesheet_finalizado, 'N') = 'N') OR a.situacao = 'EA' ORDER BY a.id_agendamento_ferias", ct))
        {
            report.CountRead();
            rows.Add(new Row(Text(values, "ID_AGENDAMENTO_FERIAS")!, Text(values, "ID_PROFISSIONAL") ?? "",
                Day(Text(values, "INICIO")), Day(Text(values, "FIM")), Text(values, "TIMESHEET_MODEL"), Text(values, "SITUACAO") == "EA"));
        }

        if (context.DryRun || rows.Count == 0)
        {
            return;
        }

        var professionals = await db.Professionals.AsNoTracking().Where(p => p.LegacySource == ProfessionalSource)
            .Select(p => new { p.LegacyId, p.Id }).ToDictionaryAsync(p => p.LegacyId!, p => p.Id, StringComparer.Ordinal, ct);
        var types = await db.ActivityTypes.AsNoTracking().Where(a => a.LegacySource == ActivityTypeSource)
            .Select(a => new { a.LegacyId, a.Id }).ToDictionaryAsync(a => a.LegacyId!, a => a.Id, StringComparer.Ordinal, ct);
        var existing = await db.ScheduledVacations.AsNoTracking().Where(v => v.LegacySource == Source)
            .Select(v => new { v.LegacyId, v.Id }).ToDictionaryAsync(v => v.LegacyId!, v => v.Id, StringComparer.Ordinal, ct);
        var templates = rows.Select(r => (Row: r, Template: Template.Parse(r.Model))).ToList();
        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter,
            templates.Select(t => t.Template.Matter).OfType<string>().Distinct(StringComparer.Ordinal).ToList(), ct);

        var raised = new List<DataIssueInput>();
        var records = new List<Guid>();
        foreach (var (row, template) in templates)
        {
            if (existing.TryGetValue(row.Id, out var scheduled))
            {
                // Scheduled by an earlier run: the days still without their entry (refused then, or a crash mid-run) are tried again.
                report.CountUpdated();
                records.Add(scheduled);
                var again = await vacations.FillMissingDaysAsync(scheduled, Migration, ct) ?? [];
                RaiseFor(scheduled, row, template, again, unmapped: Unmapped(template, matterIds, types), fellBack: false);
                continue;
            }

            if (!professionals.TryGetValue(row.Professional, out var professionalId))
            {
                report.Problem("vacation-professional-not-migrated", row.Id); // follows the Professional's own problem
                continue;
            }

            if (row.From is not { } from || row.To is not { } to)
            {
                report.Problem("vacation-period-missing", row.Id); // NOT NULL in LegalDesk 12: a damaged copy
                continue;
            }

            Guid? matterId = template.Matter is { } m && matterIds.TryGetValue(m, out var mid) ? mid : null;
            Guid? typeId = template.ActivityType is { } t && types.TryGetValue(t, out var tid) ? tid : null;
            var input = new ScheduledVacationInput(professionalId, from, to, template.Minutes is > 0 and <= 1440 ? template.Minutes : null,
                matterId, typeId, template.Narrative, template.Note);
            var outcome = await vacations.CreateAsync(input, Migration, (Source, row.Id), ct);
            var fellBack = false;
            if (outcome.Value is null && matterId is not null && outcome.Problems.Any(p => p.Code == "vacation-matter-not-of-client"))
            {
                // The template's Matter is not the firm's internal client's (moved since): the Vacation Matter setting, and a Data Issue.
                outcome = await vacations.CreateAsync(input with { MatterId = null }, Migration, (Source, row.Id), ct);
                fellBack = true;
            }

            // Another migrated request already covers some of these days (LegalDesk 12 didn't stop two overlapping requests): the days
            // left are scheduled on their own, with a Data Issue; a request covered entirely is a Data Issue on the vacation that covers
            // it. The firm sees both; nothing blocks the Cutover.
            (Guid Vacation, DateOnly From, DateOnly To)? overlapped = null;
            for (var attempt = 0; attempt < 3 && outcome.Value is null && outcome.Problems.Any(p => p.Code == "vacation-overlap"); attempt++)
            {
                var range = (From: input.From!.Value, To: input.To!.Value);
                var other = await db.ScheduledVacations.AsNoTracking()
                    .Where(v => v.ProfessionalId == professionalId && !v.Canceled && v.From <= range.To && v.To >= range.From)
                    .OrderBy(v => v.From).Select(v => new { v.Id, v.From, v.To }).FirstAsync(ct);
                overlapped = (other.Id, other.From, other.To);
                var left = other.From > range.From ? (range.From, other.From.AddDays(-1)) : (other.To.AddDays(1), range.To);
                if (left.Item1 > left.Item2)
                {
                    break; // covered entirely
                }

                input = input with { From = left.Item1, To = left.Item2 };
                outcome = await vacations.CreateAsync(fellBack ? input with { MatterId = null } : input, Migration, (Source, row.Id), ct);
            }

            if (outcome.Value is null && overlapped is { } covering)
            {
                report.CountMerged(); // its days are the covering vacation's; the Data Issue on it names this request
                records.Add(covering.Vacation);
                raised.Add(new DataIssueInput(Entity, covering.Vacation, RequestOverlapped, row.Id, $"{from:yyyy-MM-dd}..{to:yyyy-MM-dd}"));
                continue;
            }

            if (outcome.Value is not { } result)
            {
                // Without a Vacation Matter or Activity Type (settings) or with an invalid range: the approved vacation must not
                // vanish, so the Cutover waits until it can be scheduled.
                report.Problem("vacation-not-scheduled", row.Id); // the Migration Report says to set the vacation settings and rerun
                continue;
            }

            report.CountCreated();
            records.Add(result.Vacation.Id);
            RaiseFor(result.Vacation.Id, row, template, result.Days, Unmapped(template, matterIds, types), fellBack);
            if (overlapped is not null)
            {
                raised.Add(new DataIssueInput(Entity, result.Vacation.Id, RequestOverlapped, row.Id, $"{from:yyyy-MM-dd}..{to:yyyy-MM-dd}"));
            }
        }

        // Every issue of the vacation, on the first run and on each rerun (the sync resolves those no longer raised).
        void RaiseFor(Guid vacationId, Row row, Template template, IReadOnlyList<CopyItem> days, bool unmapped, bool fellBack)
        {
            if (row.InApproval)
            {
                // Not decided in LegalDesk 12: its entries are Pending, so their Time Approval is now the decision point (owner, 2026-12-01).
                raised.Add(new DataIssueInput(Entity, vacationId, WasPendingApproval, row.Id, "EA"));
            }

            if (unmapped)
            {
                raised.Add(new DataIssueInput(Entity, vacationId, TemplateUnmapped, row.Id, $"{template.Matter}/{template.ActivityType}"));
            }

            if (fellBack)
            {
                raised.Add(new DataIssueInput(Entity, vacationId, TemplateMatterNotInternal, row.Id, template.Matter));
            }

            foreach (var day in days.Where(d => !d.Ok))
            {
                raised.Add(new DataIssueInput(Entity, vacationId, DayNotCreated, row.Id,
                    $"{day.WorkedOn:yyyy-MM-dd}: {string.Join(", ", day.Problems.Select(p => p.Code))}"));
            }
        }

        foreach (var issue in raised)
        {
            report.Issue(issue.Code, issue.LegacyId ?? "");
        }

        await issues.SyncMigrationIssuesAsync(Entity, records, raised, ct);
    }

    /// <summary>The template names a Matter or Activity Type the Pre-load didn't migrate: the settings' default was used.</summary>
    private static bool Unmapped(Template template, IReadOnlyDictionary<string, Guid> matterIds, IReadOnlyDictionary<string, Guid> types) =>
        (template.Matter is { } m && !matterIds.ContainsKey(m)) || (template.ActivityType is { } t && !types.ContainsKey(t));

    private static DateOnly? Day(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string? Text(IReadOnlyDictionary<string, object?> values, string column) =>
        values.GetValueOrDefault(column) is { } v and not DBNull && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } s ? s : null;

    private sealed record Row(string Id, string Professional, DateOnly? From, DateOnly? To, string? Model, bool InApproval);

    /// <summary>
    /// The entry template the requester filled in (<c>TIMESHEET_MODEL</c>, a Timesheet as JSON: <c>CasoId</c>, <c>TipoAtividadeId</c>,
    /// <c>HoraTrabalhada</c> in minutes, <c>Descricao</c>, <c>Observacao</c>; AgendamentoDeFeriasViewsController.cs:92-103). Read
    /// leniently: a missing or unreadable template leaves the settings' defaults.
    /// </summary>
    private sealed record Template(string? Matter, string? ActivityType, int? Minutes, string? Narrative, string? Note)
    {
        public static Template Parse(string? json)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(json) || JsonNode.Parse(json) is not JsonObject o)
                {
                    return new(null, null, null, null, null);
                }

                string? Field(string name) =>
                    o.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value is JsonValue v && v.ToString().Trim() is { Length: > 0 } s ? s : null;
                var minutes = int.TryParse(Field("HoraTrabalhada"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : (int?)null;
                return new(Field("CasoId"), Field("TipoAtividadeId"), minutes, Field("Descricao"), Field("Observacao"));
            }
            catch (JsonException)
            {
                return new(null, null, null, null, null);
            }
        }
    }
}
