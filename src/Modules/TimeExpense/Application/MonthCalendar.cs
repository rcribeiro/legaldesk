using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// The Month Calendar (docs/specs/timesheet-productivity.md §3.7): for each day of a Professional's month, the Worked Time
/// recorded, the Hours Target of that day (Professional Period, Office calendar, partial holidays; <see cref="HoursTarget"/>),
/// how many entries are Pending, Approved and Rejected, and the holiday's name. One grouped query on
/// <c>(professional_id, worked_on)</c>; only the days the User may see.
/// </summary>
internal sealed class MonthCalendar(TimeExpenseDbContext db, TimeEntryService entries, IBusinessDays businessDays)
{
    public async Task<Outcome<MonthView>> GetAsync(Guid? professionalId, string? month, Actor actor, CancellationToken ct)
    {
        if (month is null || !DateOnly.TryParseExact($"{month}-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var first))
        {
            return Outcome<MonthView>.Invalid("month", "invalid-month", "The month is yyyy-MM.");
        }

        if ((professionalId ?? await entries.OwnProfessionalOfAsync(actor, ct)) is not { } pid
            || await db.Professionals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid, ct) is not { } professional)
        {
            return Outcome<MonthView>.Missing();
        }

        var last = first.AddMonths(1).AddDays(-1);
        var rows = await db.TimeEntries.AsNoTracking().Where(e => e.ProfessionalId == pid && e.WorkedOn >= first && e.WorkedOn <= last)
            .GroupBy(e => new { e.WorkedOn, e.ApprovalStatus })
            .Select(g => new { g.Key.WorkedOn, g.Key.ApprovalStatus, Minutes = g.Sum(e => e.WorkedMinutes), Count = g.Count() })
            .ToListAsync(ct);
        var calendars = await businessDays.GetAllAsync(ct);
        var expected = HoursTarget.ExpectedDays(professional, first, last, calendars).ToDictionary(d => d.Day, d => HoursTarget.WholeMinutes(d.ExpectedMinutes));
        var days = new List<MonthDay>();
        var anyVisible = false;
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            if (!await entries.SeesAsync(actor, pid, day, ct))
            {
                continue; // a Leader sees only the days they lead the Professional
            }

            anyVisible = true;
            var ofDay = rows.Where(r => r.WorkedOn == day).ToList();
            var calendar = calendars.For(professional.Periods.Count == 0 ? null : professional.PeriodFor(day).OfficeId);
            var holiday = calendar.Holidays.FirstOrDefault(h => h.EveryYear ? h.Date.Month == day.Month && h.Date.Day == day.Day : h.Date == day)?.Name;
            days.Add(new MonthDay(day, ofDay.Sum(r => r.Minutes), expected.GetValueOrDefault(day),
                ofDay.Where(r => r.ApprovalStatus == ApprovalStatus.Pending).Sum(r => r.Count),
                ofDay.Where(r => r.ApprovalStatus == ApprovalStatus.Approved).Sum(r => r.Count),
                ofDay.Where(r => r.ApprovalStatus == ApprovalStatus.Rejected).Sum(r => r.Count),
                holiday));
        }

        return anyVisible ? Outcome<MonthView>.Ok(new MonthView(first, days)) : Outcome<MonthView>.Missing();
    }
}

/// <summary>One day of the Month Calendar: minutes recorded, the Hours Target's minutes (0 on days off), entries by approval, the holiday.</summary>
public sealed record MonthDay(DateOnly Day, int Minutes, int ExpectedMinutes, int Pending, int Approved, int Rejected, string? Holiday);

public sealed record MonthView(DateOnly Month, IReadOnlyList<MonthDay> Days);
