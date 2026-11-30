using System.Globalization;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Calendar.Domain;
using LegalDesk.Platform.Calendar.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Calendar.Application;

/// <summary>
/// The yearly reminder (ADR-0054 §11): from 1 November, when some of next year's national days by law aren't holidays in any
/// scope yet, tell the Users who keep the
/// holidays (<c>configuration.manage</c>), linking to the import for that year; with <c>calendar.autoAddNationalHolidays</c> on,
/// add the missing national holidays by law instead (never the suggestions), through the same rules, and tell them what
/// was added. Once per year (<see cref="CalendarReminder"/>), however often the worker runs it.
/// </summary>
internal sealed class HolidayReminder(
    CalendarDbContext db, FirmHolidayService holidays, ITenantSettings settings, IUserDirectory users, INotifications notifications, TimeProvider clock)
    : IPeriodicJob
{
    public const string Kind = "calendar.holidays";

    public string Name => "calendar-holiday-reminder";

    public TimeSpan Interval => TimeSpan.FromHours(6);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var today = BusinessCalendar.WeekendsOnly.DayOf(clock.GetUtcNow());
        if (today.Month < 11)
        {
            return;
        }

        var next = today.Year + 1;
        if (next > BrazilianHolidays.LastYear || await db.CalendarReminders.AnyAsync(r => r.Year == next, cancellationToken))
        {
            return;
        }

        // A national day counts as there in any scope: LegalDesk 12 firms kept them as whole-firm rows or as each Office's copy.
        var all = await db.FirmHolidays.AsNoTracking().Select(h => new { h.Date, h.EveryYear }).ToListAsync(cancellationToken);
        var missing = BrazilianHolidays.National(next)
            .Where(n => !all.Any(h => h.EveryYear ? h.Date.Month == n.Date.Month && h.Date.Day == n.Date.Day : h.Date == n.Date)).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        var added = 0;
        if ((await settings.GetAsync(cancellationToken)).Boolean(CalendarSettings.AutoAddNationalHolidays))
        {
            var saved = await holidays.CreateManyAsync(
                missing.Select(h => (h.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    new FirmHolidayInput(h.Date, false, h.Name, HolidayScope.National, HolidayScopes.DefaultCountry), HolidaySource.Law)).ToList(),
                "system", cancellationToken);
            added = saved.Count(r => r.Holiday is not null);
        }

        db.CalendarReminders.Add(new CalendarReminder(next, added, clock.GetUtcNow()));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return; // another worker reminded at the same moment
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["year"] = next.ToString(CultureInfo.InvariantCulture),
            ["added"] = added.ToString(CultureInfo.InvariantCulture),
        };
        foreach (var login in await users.HoldersOfAsync(Permissions.ConfigurationManage, cancellationToken))
        {
            await notifications.NotifyAsync(new Notice(login, Kind, values, $"/firm-holidays?year={next}"), cancellationToken);
        }
    }

    public static readonly NotificationKind Definition = new(Kind, EmailByDefault: true, Email);

    private static EmailText Email(string locale, IReadOnlyDictionary<string, string> values)
    {
        var year = values.GetValueOrDefault("year") ?? "";
        var added = int.TryParse(values.GetValueOrDefault("added"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
        return (locale, added > 0) switch
        {
            ("en", true) => new($"{year} national holidays added", $"LegalDesk added the {added} national holidays of {year} set by law. Add the state, municipal and firm holidays of {year} under Administration › Firm holidays."),
            ("en", false) => new($"Add the holidays of {year}", $"The holidays of {year} aren't in LegalDesk yet. Import them under Administration › Firm holidays, so the timesheet cut-off and the hours target count the right business days."),
            ("es", true) => new($"Se agregaron los feriados nacionales de {year}", $"LegalDesk agregó los {added} feriados nacionales de {year} fijados por ley. Agrega los feriados estatales, municipales y del estudio de {year} en Administración › Feriados del estudio."),
            ("es", false) => new($"Agrega los feriados de {year}", $"Los feriados de {year} todavía no están en LegalDesk. Impórtalos en Administración › Feriados del estudio, para que el cierre de horas y la meta de horas cuenten los días hábiles correctos."),
            (_, true) => new($"Feriados nacionais de {year} incluídos", $"O LegalDesk incluiu os {added} feriados nacionais de {year} previstos em lei. Inclua os feriados estaduais, municipais e do escritório de {year} em Administração › Feriados do escritório."),
            _ => new($"Cadastre os feriados de {year}", $"Os feriados de {year} ainda não estão no LegalDesk. Importe-os em Administração › Feriados do escritório, para que o corte de timesheet e a meta de horas contem os dias úteis certos."),
        };
    }
}
