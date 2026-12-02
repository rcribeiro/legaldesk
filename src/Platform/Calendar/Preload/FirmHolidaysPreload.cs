using System.Globalization;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Calendar.Application;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Calendar.Domain;
using LegalDesk.Platform.Calendar.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Calendar.Preload;

/// <summary>
/// Pre-load of LegalDesk 12's holidays (<c>CAD_FERIADO</c>) as Firm Holidays, matched by legacy key so it runs again (ADR-0016,
/// ADR-0017; ADR-0054 §13). <c>ID_ESCRITORIO</c> null is a whole-firm holiday, set a one-Office holiday: every row is kept, never
/// merged across Offices nor promoted to national. <c>ANO</c> null repeats every year, as LegalDesk 12's
/// <c>DiaUtilHelper.IsDiaUtil</c> reads it; <c>DIA</c>/<c>MES</c> fall back to <c>DATA</c>'s day in its stored offset.
/// <c>QUANTIDADE_HORAS</c> becomes the hours off of a partial day, <c>CONTA_PRAZO_JURIDICO</c> "counts for deadlines",
/// <c>CODIGO</c> the code. SISJURI v11's <c>RCR.CALENDARIO</c>, synchronised into <c>CAD_FERIADO</c>, is archived only.
/// Reports carry legacy IDs only.
/// </summary>
internal sealed class FirmHolidaysPreload(
    CalendarDbContext db, TimeProvider time, FirmHolidayService holidays, IReferenceLists referenceLists, IDataIssues dataIssues) : IPreloadStep
{
    /// <summary>Where Legal's Pre-load keeps migrated Offices (ReferenceListsPreload.OfficeSource).</summary>
    private const string OfficeSource = "ldesk.cad_escritorio";

    public string Name => "calendar.firm-holidays";

    /// <summary>After Legal's Reference Lists (90): a one-Office holiday needs its Office.</summary>
    public int Order => 95;

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        "CAD_FERIADO.ID_FERIADO", "CAD_FERIADO.DATA", "CAD_FERIADO.DESCRICAO", "CAD_FERIADO.DIA", "CAD_FERIADO.MES", "CAD_FERIADO.ANO",
        "CAD_FERIADO.ID_ESCRITORIO", "CAD_FERIADO.TIPO", "CAD_FERIADO.QUANTIDADE_HORAS", "CAD_FERIADO.CONTA_PRAZO_JURIDICO", "CAD_FERIADO.CODIGO",
    ];

    public IReadOnlyCollection<string> ArchivedTables { get; } = ["CAD_FERIADO", "RCR.CALENDARIO"];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("holiday-same-day", "adr-0054"), // a second row of one scope on the same day: merged into the first, kept in the archive
        new("holiday-dated-on-yearly-day", "adr-0042"), // a dated row on a yearly row's day and month, same scope: both kept
        new("holiday-type-mismatch", "adr-0054"), // TIPO says yearly or dated but ANO says otherwise: ANO wins, as LegalDesk 12 reads it
        new("holiday-code-repeated", "adr-0054"), // CODIGO used twice: the second row keeps no code
        // Behaviour, not rows (ADR-0054 §4-§5): a Professional's day is counted on the Office of that month, not the current one;
        // without an Office, on the whole-firm and national holidays instead of refusing the entry; yearly and whole-firm rows
        // count in every business-day count (LegalDesk 12's managerial SQL read only dated rows, and its day counts only an
        // Office's own).
        new("holiday-office-of-month", "adr-0054"),
        new("holiday-no-office-tenant", "adr-0054"),
        new("holiday-yearly-counted", "adr-0054"),
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("firm-holiday");
        var rows = new List<Row>();
        await foreach (var row in context.Source.QueryAsync($"""
            SELECT f.id_feriado, TO_CHAR(f.data, 'YYYY-MM-DD') AS dia_data, f.dia, f.mes, f.ano, f.descricao, f.id_escritorio, f.tipo,
                   f.quantidade_horas, f.conta_prazo_juridico, f.codigo
            FROM {context.Source.Schema}.cad_feriado f ORDER BY f.id_feriado
            """, ct))
        {
            report.CountRead();
            string? Text(string column) => row[column] is { } v and not DBNull && Convert.ToString(v, CultureInfo.InvariantCulture) is { } t && !string.IsNullOrWhiteSpace(t) ? t.Trim() : null;
            int? Number(string column) => row[column] is { } v and not DBNull ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;
            var id = Text("ID_FERIADO")!;
            var fallback = Text("DIA_DATA") is { } d && DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : (DateOnly?)null;
            var day = Number("DIA") ?? fallback?.Day;
            var month = Number("MES") ?? fallback?.Month;
            var year = Number("ANO");
            DateOnly? date = null;
            if (day is { } dd && month is { } mm && mm is >= 1 and <= 12 && dd >= 1 && dd <= DateTime.DaysInMonth(year ?? FirmHoliday.YearlyYear, mm) && year is null or >= 1 and <= 9999)
            {
                date = new DateOnly(year ?? FirmHoliday.YearlyYear, mm, dd);
            }

            var hours = row["QUANTIDADE_HORAS"] is { } h and not DBNull ? Convert.ToDecimal(h, CultureInfo.InvariantCulture) : (decimal?)null;
            rows.Add(new(id, date, year is null, Text("DESCRICAO") ?? "", Text("ID_ESCRITORIO"), Text("TIPO"), hours,
                string.Equals(Text("CONTA_PRAZO_JURIDICO"), "S", StringComparison.OrdinalIgnoreCase), Text("CODIGO")));
        }

        var officeIds = rows.Select(r => r.Office).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var offices = officeIds.Count == 0 ? new Dictionary<string, Guid>() : await referenceLists.FindByLegacyIdsAsync(ReferenceList.Office, OfficeSource, officeIds, ct);

        var existing = await db.FirmHolidays.ToListAsync(ct);
        var byLegacy = existing.Where(h => h.LegacySource == FirmHoliday.LegacyTable).ToDictionary(h => h.LegacyId!, StringComparer.Ordinal);
        // The days taken per scope: native holidays, and legacy ones by the first legacy row of each scope and day.
        var taken = existing.Where(h => h.LegacySource is null).Select(h => (h.ScopeKey, h.Date, h.EveryYear)).ToHashSet();
        var codes = existing.Where(h => h.LegacySource != FirmHoliday.LegacyTable && h.Code is not null).Select(h => h.Code!).ToHashSet(StringComparer.Ordinal);
        var now = time.GetUtcNow();
        var issues = new List<(FirmHoliday Holiday, string Code, string LegacyId, string? Value)>();
        var kept = new List<(string Id, string Scope, DateOnly Date, bool EveryYear)>();
        foreach (var r in rows)
        {
            if (r.Date is not { } d)
            {
                report.Problem("holiday-invalid-date", r.Id); // DATA is NOT NULL and DIA/MES come from it: a damaged copy
                continue;
            }

            Guid? office = null;
            if (r.Office is { } legacyOffice)
            {
                if (!offices.TryGetValue(legacyOffice, out var officeId))
                {
                    // The legacy foreign key guarantees the Office exists: only a failed Reference Lists step leaves it out. Never
                    // widened to the whole firm (that would add a day to every other Office); rerun after the Reference Lists.
                    report.Problem("holiday-office-not-found", r.Id);
                    continue;
                }

                office = officeId;
            }

            var scope = office is null ? HolidayScope.Firm : HolidayScope.Office;
            var key = HolidayScopes.Key(scope, null, null, null, office);
            if (!taken.Add((key, FirmHoliday.Normalize(d, r.EveryYear), r.EveryYear)))
            {
                report.Warning("holiday-same-day", r.Id);
                report.CountMerged(); // one holiday per scope and day: this row is the same day as an earlier one of its scope
                continue;
            }

            if (r.Type is { } type && (type.Equals("F", StringComparison.OrdinalIgnoreCase) != r.EveryYear))
            {
                report.Warning("holiday-type-mismatch", r.Id);
            }

            // Rounded to two decimals first (the column's scale), then checked: outside (0, 24) the day is whole, with a Data Issue.
            var hoursOff = r.Hours is { } raw ? decimal.Round(raw, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
            string? hoursIssue = null;
            if (hoursOff is { } hh && (hh <= 0 || hh >= FirmHoliday.MaxHoursOff))
            {
                hoursIssue = r.Hours!.Value.ToString(CultureInfo.InvariantCulture);
                hoursOff = null;
            }
            else if (hoursOff is not null)
            {
                report.Count("kind:partial-day");
            }

            string? codeIssue = r.Code is { Length: > FirmHoliday.CodeMaxLength } ? r.Code : null;
            var code = codeIssue is null ? r.Code : null;
            if (code is not null && !codes.Add(code))
            {
                report.Warning("holiday-code-repeated", r.Id);
                code = null;
            }

            var name = r.Name.Length == 0 ? r.Id : r.Name.Length > FirmHoliday.NameMaxLength ? r.Name[..FirmHoliday.NameMaxLength] : r.Name;
            var data = new FirmHolidayData(d, r.EveryYear, name, scope, OfficeId: office, HoursOff: hoursOff, CountsForDeadlines: r.CountsForDeadlines, Code: code);
            if (byLegacy.TryGetValue(r.Id, out var holiday))
            {
                if (holiday.UpdatedBy == "migration")
                {
                    holiday.Update(data, "migration", now);
                }
                else
                {
                    report.Count("kept:changed-by-tenant"); // a Tenant Admin changed it since: its day, scope and name stay theirs
                }

                report.CountUpdated();
            }
            else
            {
                holiday = FirmHoliday.Create(data, "migration", now, HolidaySource.Preload);
                holiday.SetLegacyKey(FirmHoliday.LegacyTable, r.Id);
                db.FirmHolidays.Add(holiday);
                report.CountCreated();
            }

            if (hoursIssue is not null)
            {
                issues.Add((holiday, CalendarDataIssues.HoursInvalid, r.Id, hoursIssue));
            }

            if (codeIssue is not null)
            {
                issues.Add((holiday, CalendarDataIssues.CodeTooLong, r.Id, codeIssue));
            }

            report.Count(r.EveryYear ? "kind:every-year" : "kind:dated");
            report.Count(office is null ? "scope:firm" : "scope:office");
            kept.Add((r.Id, key, d, r.EveryYear));
        }

        // A dated row on a yearly row's day and month in the same scope is kept (the screen refuses such a pair only when one is
        // new): reported so the firm can delete the redundant dated one.
        var yearlyDays = kept.Where(k => k.EveryYear).Select(k => (k.Scope, k.Date.Month, k.Date.Day)).ToHashSet();
        foreach (var dated in kept.Where(k => !k.EveryYear && yearlyDays.Contains((k.Scope, k.Date.Month, k.Date.Day))))
        {
            report.Warning("holiday-dated-on-yearly-day", dated.Id);
        }

        if (!context.DryRun)
        {
            await db.SaveChangesAsync(ct);
            holidays.Forget();
            var migrated = await db.FirmHolidays.AsNoTracking().Where(h => h.LegacySource == FirmHoliday.LegacyTable).Select(h => h.Id).ToListAsync(ct);
            await dataIssues.SyncMigrationIssuesAsync(CalendarDataIssues.Holiday, migrated,
                issues.Select(i => new DataIssueInput(CalendarDataIssues.Holiday, i.Holiday.Id, i.Code, i.LegacyId, i.Value)).ToList(), ct);
        }
    }

    private sealed record Row(
        string Id, DateOnly? Date, bool EveryYear, string Name, string? Office, string? Type, decimal? Hours, bool CountsForDeadlines, string? Code);
}
