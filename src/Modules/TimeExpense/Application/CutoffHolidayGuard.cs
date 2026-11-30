using System.Globalization;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Keeps closed periods closed when Firm Holidays change (ADR-0042, consequences): a holiday counts in tolerances and the
/// rolling close, so a holiday on or before the last moment anything closed, or one whose change would reopen a closed day (a
/// yearly holiday), is refused with <c>holiday-in-closed-period</c>. Holidays after it change freely.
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
        // The day of the latest close: every holiday up to it may have counted in some period's close.
        var closes = rules.Select(r => CutoffRules.LastClosedPeriod([r], now, change.Before)).OfType<CutoffPeriod>().ToList();
        if (closes.Count == 0)
        {
            return null;
        }

        var lastClose = closes.Max(p => change.Before.DayOf(p.ClosesAt));
        var reopens = CutoffRules.ClosedThrough(rules, now, change.After) < CutoffRules.ClosedThrough(rules, now, change.Before);
        if (reopens || change.Touched.Any(h => !h.EveryYear && h.Date <= lastClose))
        {
            return new("holiday-in-closed-period",
                $"The timesheet cut-off has closed days up to {lastClose:yyyy-MM-dd}: holidays on or before it can't change, nor ones that would reopen closed days.",
                new Dictionary<string, string> { ["date"] = lastClose.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
        }

        return null;
    }
}
