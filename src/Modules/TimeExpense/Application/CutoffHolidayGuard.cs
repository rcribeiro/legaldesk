using System.Globalization;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Keeps closed periods closed when Firm Holidays change or an Office moves (ADR-0042, consequences; ADR-0054 §6): a holiday
/// counts in tolerances and the rolling close, so in every calendar the change touches (each Office's and the Tenant's), a
/// holiday on or before the last moment anything closed there, or a change that would reopen a closed day there (a yearly
/// holiday, a move), is refused with <c>holiday-in-closed-period</c>, naming the Office. Holidays after it change freely.
/// </summary>
internal sealed class CutoffHolidayGuard(ITenantSettings settings, TimeExpenseClock clock) : IFirmHolidayGuard
{
    public async Task<FirmHolidayRefusal?> CheckAsync(FirmHolidayChange change, CancellationToken ct)
    {
        var rules = await CutoffPolicy.ReadAsync(settings, ct);
        if (rules.Count == 0)
        {
            return null;
        }

        var now = clock.Now;
        foreach (var calendar in change.Calendars)
        {
            // The day of the latest close on this calendar: every holiday up to it may have counted in some period's close.
            var closes = rules.Select(r => CutoffRules.LastClosedPeriod([r], now, calendar.Before)).OfType<CutoffPeriod>().ToList();
            if (closes.Count == 0)
            {
                continue;
            }

            var lastClose = closes.Max(p => calendar.Before.DayOf(p.ClosesAt));
            var reopens = CutoffRules.ClosedThrough(rules, now, calendar.After) < CutoffRules.ClosedThrough(rules, now, calendar.Before);
            var mine = change.Touched.Where(h => calendar.Before.Holidays.Contains(h) || calendar.After.Holidays.Contains(h));
            if (reopens || mine.Any(h => !h.EveryYear && h.Date <= lastClose)
                || (change.Touched.Count == 0 && calendar.Before.Holidays.Concat(calendar.After.Holidays)
                    .Except(calendar.Before.Holidays.Intersect(calendar.After.Holidays)).Any(h => !h.EveryYear && h.Date <= lastClose)))
            {
                return new("holiday-in-closed-period",
                    $"The timesheet cut-off has closed days up to {lastClose:yyyy-MM-dd}{(calendar.OfficeName is { } n ? $" in {n}" : "")}: holidays on or before it can't change, nor ones that would reopen closed days.",
                    new Dictionary<string, string>
                    {
                        ["date"] = lastClose.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["office"] = calendar.OfficeName ?? "",
                    });
            }
        }

        return null;
    }
}
