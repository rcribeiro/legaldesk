using System.Globalization;
using LegalDesk.Platform.Calendar.Application;
using LegalDesk.Platform.Calendar.Domain;
using LegalDesk.Platform.Calendar.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Calendar.Preload;

/// <summary>
/// Pre-load of LegalDesk 12's holidays (<c>CAD_FERIADO</c>) as Firm Holidays, matched by legacy key so it runs again (ADR-0016,
/// ADR-0017). <c>ANO</c> null repeats every year, as LegalDesk 12's <c>DiaUtilHelper.IsDiaUtil</c> reads it; <c>DIA</c>/<c>MES</c>
/// fall back to <c>DATA</c>'s day in its stored offset. Until offices exist, an office's holiday applies to the whole Tenant
/// (warning). One holiday per day: a second row on the same day (another office's copy) is merged into the first and stays in
/// the Legacy Archive.
/// Reports carry legacy IDs only.
/// </summary>
internal sealed class FirmHolidaysPreload(CalendarDbContext db, TimeProvider time, FirmHolidayService holidays) : IPreloadStep
{
    public string Name => "calendar.firm-holidays";

    /// <summary>First: it needs nothing, and the Cut-off and other rules count business days with it.</summary>
    public int Order => 50;

    public IReadOnlyCollection<string> MappedColumns { get; } =
        ["CAD_FERIADO.ID_FERIADO", "CAD_FERIADO.DATA", "CAD_FERIADO.DESCRICAO", "CAD_FERIADO.DIA", "CAD_FERIADO.MES", "CAD_FERIADO.ANO", "CAD_FERIADO.ID_ESCRITORIO"];

    public IReadOnlyCollection<string> ArchivedTables { get; } = ["CAD_FERIADO"];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("office-holiday-tenant-wide", "adr-0042"), // an office's holiday applies to every Professional until offices exist
        new("holiday-same-day", "adr-0042"), // another row on the same day (usually another office's copy): merged into the first
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("firm-holiday");
        var rows = new List<(string Id, DateOnly? Date, bool EveryYear, string Name, bool Office)>();
        await foreach (var row in context.Source.QueryAsync(
            $"SELECT f.id_feriado, TO_CHAR(f.data, 'YYYY-MM-DD') AS dia_data, f.dia, f.mes, f.ano, f.descricao, f.id_escritorio FROM {context.Source.Schema}.cad_feriado f ORDER BY f.id_feriado", ct))
        {
            report.CountRead();
            var id = Convert.ToString(row["ID_FERIADO"], CultureInfo.InvariantCulture)!;
            var fallback = row["DIA_DATA"] is string d && DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : (DateOnly?)null;
            int? Number(string column) => row[column] is { } v and not DBNull ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;
            var day = Number("DIA") ?? fallback?.Day;
            var month = Number("MES") ?? fallback?.Month;
            var year = Number("ANO");
            DateOnly? date = null;
            if (day is { } dd && month is { } mm && mm is >= 1 and <= 12 && dd >= 1 && dd <= DateTime.DaysInMonth(year ?? FirmHoliday.YearlyYear, mm) && year is null or >= 1 and <= 9999)
            {
                date = new DateOnly(year ?? FirmHoliday.YearlyYear, mm, dd);
            }

            var name = (Convert.ToString(row["DESCRICAO"], CultureInfo.InvariantCulture) ?? "").Trim();
            rows.Add((id, date, year is null, name.Length > FirmHoliday.NameMaxLength ? name[..FirmHoliday.NameMaxLength] : name, row["ID_ESCRITORIO"] is { } o and not DBNull));
        }

        var existing = await db.FirmHolidays.ToListAsync(ct);
        var byLegacy = existing.Where(h => h.LegacySource == FirmHoliday.LegacyTable).ToDictionary(h => h.LegacyId!, StringComparer.Ordinal);
        // The days taken: native holidays, and legacy ones by the first legacy row of each day.
        var taken = existing.Where(h => h.LegacySource is null).Select(h => (h.Date, h.EveryYear)).ToHashSet();
        var now = time.GetUtcNow();
        foreach (var (id, date, everyYear, name, office) in rows)
        {
            if (date is not { } d)
            {
                report.Problem("holiday-invalid-date", id); // DATA is NOT NULL and DIA/MES come from it: a damaged copy
                continue;
            }

            if (!taken.Add((d, everyYear)))
            {
                report.Warning("holiday-same-day", id);
                report.CountMerged(); // one holiday per day: this row is the same day as an earlier one
                continue;
            }

            if (office)
            {
                report.Warning("office-holiday-tenant-wide", id);
            }

            var data = new FirmHolidayData(d, everyYear, name.Length == 0 ? id : name);
            if (byLegacy.TryGetValue(id, out var holiday))
            {
                if (holiday.Date != FirmHoliday.Normalize(d, everyYear) || holiday.EveryYear != everyYear || holiday.Name != data.Name)
                {
                    holiday.Update(data, "migration", now);
                }

                report.CountUpdated();
            }
            else
            {
                holiday = FirmHoliday.Create(data, "migration", now);
                holiday.SetLegacyKey(FirmHoliday.LegacyTable, id);
                db.FirmHolidays.Add(holiday);
                report.CountCreated();
            }

            report.Count(everyYear ? "kind:every-year" : "kind:dated");
        }

        if (!context.DryRun)
        {
            await db.SaveChangesAsync(ct);
            holidays.Forget();
        }
    }
}
